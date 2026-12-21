using System.Diagnostics;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Water;

/// <summary>
/// Real-time GPU dynamic water &amp; fluid simulation centered on a sliding world window around the player:
/// <list type="bullet">
///   <item><b>Heightfield shallow-water waves</b> (256x256 ping-pong, adapted from evanw/webgl-water, MIT): propagating
///   ripples, V-wakes, shoreline reflection and wave curvature for caustics.</item>
///   <item><b>2D Navier-Stokes Eulerian solver</b> (128x128 velocity/pressure + 256x256 foam/sediment dye, adapted from
///   PavelDoGreat/WebGL-Fluid-Simulation, MIT): incompressible flow, vorticity confinement swirls and organic foam/mud spreading.</item>
/// </list>
/// All GPU buffers are preallocated (zero per-frame heap allocations, NFR-3) and window scrolling snaps to exact
/// integer coarse texels to prevent interpolation blur.
/// </summary>
/// <remarks>
/// <para><b>Time (R7-05).</b> The wave, damping and foam constants of the shaders are per step, so the simulation runs in
/// whole steps of <see cref="StepSeconds"/>: <see cref="AdvanceTime"/> adds the frame's update time and
/// <see cref="StepGpu"/> runs the steps owed (at most <see cref="MaxStepsPerFrame"/>), whatever the frame rate.</para>
/// <para><b>Missing shaders (R7-08).</b> If any simulation shader fails to load the simulation stays at rest (flat,
/// cleared targets) and the water still draws; every GPU resource is owned by one <see cref="AssetScope"/>.</para>
/// </remarks>
public sealed class WaterFluidSimulation : IDisposable
{
    public const float WindowSizeMeters = 36f;
    public const int HeightResolution = 256;
    public const int VelocityResolution = 128;
    public const int DyeResolution = 256;
    private const int PressureIterations = 8;
    private const int MaxDisturbersPerFrame = 32;
    private const float MaskDepthScaleMeters = 2.6f;

    /// <summary>One simulation step, in seconds: the step the per-step shader constants were tuned at.</summary>
    public const float StepSeconds = 1f / 60f;

    /// <summary>Most steps one drawn frame may run (a stall drops the backlog instead of bursting).</summary>
    public const int MaxStepsPerFrame = 4;

    private readonly GraphicsDevice _device;
    private readonly TerrainField _terrain;
    private readonly WorldLayout _layout;
    private readonly ILog? _log;

    // River flow per 1 m cell, built once: the mask samples it per texel instead of scanning every river segment.
    private readonly RiverFlowGrid _riverFlow;

    // Every GPU resource below is tracked here and released together (I-10), also when construction fails midway.
    private readonly AssetScope _resources = new("WaterFluidSimulation");
    private readonly FixedStepAccumulator _clock = new(StepSeconds, MaxStepsPerFrame);

    // Compiled MGFX shaders; all non-null when IsAvailable.
    private readonly Effect _splatEffect = null!;
    private readonly Effect _advectEffect = null!;
    private readonly Effect _curlEffect = null!;
    private readonly Effect _vorticityEffect = null!;
    private readonly Effect _divergenceEffect = null!;
    private readonly Effect _pressureEffect = null!;
    private readonly Effect _gradSubEffect = null!;
    private readonly Effect _heightStepEffect = null!;

    // Fullscreen NDC quad for simulation passes
    private readonly VertexBuffer _quadVb;
    private readonly IndexBuffer _quadIb;

    // Ping-pong floating-point render targets (HalfVector4 = RGBA16F)
    private RenderTarget2D _heightRead;
    private RenderTarget2D _heightWrite;
    private RenderTarget2D _velRead;
    private RenderTarget2D _velWrite;
    private RenderTarget2D _curlTarget;
    private RenderTarget2D _divTarget;
    private RenderTarget2D _pressRead;
    private RenderTarget2D _pressWrite;
    private RenderTarget2D _dyeRead;
    private RenderTarget2D _dyeWrite;

    // Shoreline, depth and river-flow mask (R=waterMask, G=depth01, BA=riverFlowDir). Built on the CPU into _maskPixels
    // and drawn into _maskTex as one point per texel (UploadMask): Texture2D.SetData on DesktopGL blocks until the GPU
    // has drained every queued frame (~50 ms), and the mask changes many times a second while the window scrolls.
    private readonly RenderTarget2D _maskTex;
    private readonly DynamicVertexBuffer _maskPointVb;
    private readonly BasicEffect _maskEffect;
    private readonly VertexPositionColor[] _maskPoints = new VertexPositionColor[HeightResolution * HeightResolution];
    private readonly Color[] _maskPixels = new Color[HeightResolution * HeightResolution];
    private readonly Color[] _maskScratch = new Color[HeightResolution * HeightResolution];

    // Queued disturbers for the next GPU step (fixed-capacity list, zero per-frame allocation)
    private readonly List<WaterDisturber> _disturbers = new(MaxDisturbersPerFrame);
    private readonly Vector4[] _batchPos = new Vector4[4];
    private readonly Vector4[] _batchVal = new Vector4[4];
    private readonly Stopwatch _stepWatch = new();
    private readonly Random _rainRng = new(4049);

    private int _originCoarseX;
    private int _originCoarseZ;
    private bool _initialized;
    private float _lastMaskSeasonOffset = float.NaN;
    private float _rainDropAccum;
    private bool _needsClear = true;

    // Seasonal mask refresh spread over frames (a full rebuild is ~60-90 ms in Debug): next row to resample, or -1.
    // A step of a couple of centimetres in the water level can lag half a second without anyone seeing it.
    private const int SeasonRefreshRowsPerFrame = 8;
    private int _seasonRefreshRow = -1;

    public WaterFluidSimulation(GraphicsDevice device, string contentRoot, TerrainField terrain, WorldLayout layout, ILog? log = null)
    {
        _device = device;
        _terrain = terrain;
        _layout = layout;
        _log = log;
        _riverFlow = RiverFlowGrid.Build((int)layout.Width, (int)layout.Depth, layout.Rivers);

        try
        {
            var splat = LoadEffect(contentRoot, "water_fluid_splat");
            var advect = LoadEffect(contentRoot, "water_fluid_advect");
            var curl = LoadEffect(contentRoot, "water_fluid_curl");
            var vorticity = LoadEffect(contentRoot, "water_fluid_vorticity");
            var divergence = LoadEffect(contentRoot, "water_fluid_divergence");
            var pressure = LoadEffect(contentRoot, "water_fluid_pressure");
            var gradSub = LoadEffect(contentRoot, "water_fluid_gradsub");
            var heightStep = LoadEffect(contentRoot, "water_height_step");
            if (splat is not null && advect is not null && curl is not null && vorticity is not null
                && divergence is not null && pressure is not null && gradSub is not null && heightStep is not null)
            {
                (_splatEffect, _advectEffect, _curlEffect, _vorticityEffect) = (splat, advect, curl, vorticity);
                (_divergenceEffect, _pressureEffect, _gradSubEffect, _heightStepEffect) = (divergence, pressure, gradSub, heightStep);
                IsAvailable = true;
            }
            else
            {
                _log?.Warn("Water", "Water simulation shaders unavailable; water surfaces stay calm.");
            }

        var quadVerts = new VertexPositionTexture[]
        {
            new(new Vector3(-1f,  1f, 0f), new Vector2(0f, 0f)),
            new(new Vector3( 1f,  1f, 0f), new Vector2(1f, 0f)),
            new(new Vector3(-1f, -1f, 0f), new Vector2(0f, 1f)),
            new(new Vector3( 1f, -1f, 0f), new Vector2(1f, 1f)),
        };
        short[] quadIdx = [0, 1, 2, 1, 3, 2];
            _quadVb = _resources.Track(new VertexBuffer(device, typeof(VertexPositionTexture), 4, BufferUsage.WriteOnly));
            _quadVb.SetData(quadVerts);
            _quadIb = _resources.Track(new IndexBuffer(device, IndexElementSize.SixteenBits, 6, BufferUsage.WriteOnly));
            _quadIb.SetData(quadIdx);

            const SurfaceFormat simFmt = SurfaceFormat.HalfVector4;
            _heightRead = CreateSimTarget(HeightResolution, simFmt);
            _heightWrite = CreateSimTarget(HeightResolution, simFmt);
            _velRead = CreateSimTarget(VelocityResolution, simFmt);
            _velWrite = CreateSimTarget(VelocityResolution, simFmt);
            _curlTarget = CreateSimTarget(VelocityResolution, simFmt);
            _divTarget = CreateSimTarget(VelocityResolution, simFmt);
            _pressRead = CreateSimTarget(VelocityResolution, simFmt);
            _pressWrite = CreateSimTarget(VelocityResolution, simFmt);
            _dyeRead = CreateSimTarget(DyeResolution, simFmt);
            _dyeWrite = CreateSimTarget(DyeResolution, simFmt);

            _maskTex = _resources.Track(new RenderTarget2D(device, HeightResolution, HeightResolution, mipMap: false,
                SurfaceFormat.Color, DepthFormat.None, preferredMultiSampleCount: 0, RenderTargetUsage.PreserveContents));
            _maskPointVb = _resources.Track(new DynamicVertexBuffer(device, typeof(VertexPositionColor), _maskPoints.Length, BufferUsage.WriteOnly));
            _maskEffect = _resources.Track(new BasicEffect(device) { VertexColorEnabled = true, LightingEnabled = false, TextureEnabled = false });
            for (int z = 0; z < HeightResolution; z++)
            for (int x = 0; x < HeightResolution; x++)
            {
                // Texel centres in clip space; row 0 is the top of the target (v = 0), as with Texture2D.SetData.
                float cx = (x + 0.5f) / HeightResolution * 2f - 1f;
                float cy = 1f - (z + 0.5f) / HeightResolution * 2f;
                _maskPoints[z * HeightResolution + x].Position = new Vector3(cx, cy, 0f);
            }
        }
        catch
        {
            _resources.Dispose();
            throw;
        }
        _log?.Info("Water", $"Initialized GPU water simulation ({HeightResolution}px height/dye + {VelocityResolution}px Navier-Stokes, {WindowSizeMeters:F0}m window).");
    }

    /// <summary>False when a simulation shader is missing: the water then stays flat and calm.</summary>
    public bool IsAvailable { get; }

    /// <summary>Toggles the 2D Navier-Stokes velocity/vorticity/pressure solver for runtime profiling.</summary>
    public bool NavierStokesEnabled { get; set; } = true;

    public Vector2 WindowOrigin { get; private set; }
    public float InvWindowSize => 1f / WindowSizeMeters;
    public float HeightTexelSize => 1f / HeightResolution;

    public Texture2D HeightTexture => _heightRead;
    public Texture2D DyeTexture => _dyeRead;
    public Texture2D MaskTexture => _maskTex;

    /// <summary>CPU submission time of the last simulation tick in milliseconds (for DebugOverlay).</summary>
    public float LastStepCpuMs { get; private set; }

    /// <summary>Number of dynamic water disturbers processed in the last step (for DebugOverlay).</summary>
    public int LastDisturberCount { get; private set; }

    public void EnqueueDisturber(in WaterDisturber disturber)
    {
        if (_disturbers.Count < MaxDisturbersPerFrame)
            _disturbers.Add(disturber);
    }

    /// <summary>Injects natural raindrops into the heightfield when raining during Tormenta/Cheia.</summary>
    public void EnqueueRainfall(float dt, float rainIntensity)
    {
        if (rainIntensity <= 0.04f || !_initialized)
            return;

        _rainDropAccum += dt * rainIntensity * 28f;
        int drops = Math.Min((int)_rainDropAccum, 6);
        _rainDropAccum -= drops;

        float half = WindowSizeMeters * 0.44f;
        for (int i = 0; i < drops; i++)
        {
            float wx = WindowOrigin.X + ((float)_rainRng.NextDouble() * 2f - 1f) * half;
            float wz = WindowOrigin.Y + ((float)_rainRng.NextDouble() * 2f - 1f) * half;
            if (_terrain.GetWaterDepth(wx, wz) > 0.04f)
            {
                EnqueueDisturber(new WaterDisturber(
                    wx, wz, 0f, 0f,
                    RadiusMeters: 0.24f,
                    WaveStrength: -0.32f * rainIntensity,
                    FoamStrength: 0.08f * rainIntensity,
                    SedimentStrength: 0f));
            }
        }
    }

    /// <summary>Clears all waves, velocities and dye (e.g., on teleport or save reload).</summary>
    public void Reset()
    {
        _needsClear = true;
        _initialized = false;
        _seasonRefreshRow = -1; // the next step rebuilds the whole mask anyway
        _disturbers.Clear();
        _clock.Reset();
    }

    /// <summary>Adds simulated time from <c>Update</c>; the next <see cref="StepGpu"/> runs the whole steps it owes.</summary>
    public void AdvanceTime(float deltaSeconds) => _clock.Add(deltaSeconds);

    /// <summary>
    /// Advances the sliding window mask and runs the whole fixed steps owed since the last call (Navier-Stokes +
    /// Heightfield), at most <see cref="MaxStepsPerFrame"/>. Must be called before the main scene pass begins so render
    /// targets are not interrupted mid-scene.
    /// </summary>
    public void StepGpu(Vector3 focusWorldPos, float seasonWaterOffset)
    {
        int steps = _clock.ConsumeSteps();
        if ((steps == 0 || !IsAvailable) && _initialized && !_needsClear)
            return;

        _stepWatch.Restart();
        const float stepDt = StepSeconds;

        // Snap window center to exact coarse velocity texels so scrolling shifts every RT by integer texels.
        float coarseTexelMeters = WindowSizeMeters / VelocityResolution;
        int targetCoarseX = (int)MathF.Round(focusWorldPos.X / coarseTexelMeters);
        int targetCoarseZ = (int)MathF.Round(focusWorldPos.Z / coarseTexelMeters);

        Vector2 shiftUv = Vector2.Zero;
        bool seasonChanged = float.IsNaN(_lastMaskSeasonOffset) || MathF.Abs(seasonWaterOffset - _lastMaskSeasonOffset) >= 0.02f;

        if (!_initialized)
        {
            _originCoarseX = targetCoarseX;
            _originCoarseZ = targetCoarseZ;
            WindowOrigin = new Vector2(_originCoarseX * coarseTexelMeters, _originCoarseZ * coarseTexelMeters);
            RebuildFullMask();
            _lastMaskSeasonOffset = seasonWaterOffset;
            _initialized = true;
            _needsClear = true;
        }
        else
        {
            int dCoarseX = targetCoarseX - _originCoarseX;
            int dCoarseZ = targetCoarseZ - _originCoarseZ;
            if (dCoarseX != 0 || dCoarseZ != 0)
            {
                _originCoarseX = targetCoarseX;
                _originCoarseZ = targetCoarseZ;
                WindowOrigin = new Vector2(_originCoarseX * coarseTexelMeters, _originCoarseZ * coarseTexelMeters);
                shiftUv = new Vector2(dCoarseX / (float)VelocityResolution, dCoarseZ / (float)VelocityResolution);

                int fineScale = HeightResolution / VelocityResolution;
                int dFineX = dCoarseX * fineScale;
                int dFineZ = dCoarseZ * fineScale;
                if (Math.Abs(dFineX) >= HeightResolution / 2 || Math.Abs(dFineZ) >= HeightResolution / 2)
                {
                    // A jump of half the window or more (teleport): rebuild at once, the frame is a cut anyway.
                    RebuildFullMask();
                    _seasonRefreshRow = -1;
                    _lastMaskSeasonOffset = seasonWaterOffset;
                    if (Math.Abs(dFineX) >= HeightResolution || Math.Abs(dFineZ) >= HeightResolution)
                        _needsClear = true;
                }
                else
                {
                    ScrollAndFillMask(dFineX, dFineZ);
                }
            }

            // The season moved the water a couple of centimetres: resample the mask a few rows per frame instead of
            // all at once. Rows already shifted by a scroll keep going; at worst a row lags one season step.
            if (seasonChanged && _seasonRefreshRow < 0)
            {
                _seasonRefreshRow = 0;
                _lastMaskSeasonOffset = seasonWaterOffset;
            }
            ContinueSeasonRefresh();
        }

        // Save device states affected by fullscreen simulation passes
        var prevBlend = _device.BlendState;
        var prevDepth = _device.DepthStencilState;
        var prevRaster = _device.RasterizerState;

        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SetVertexBuffer(_quadVb);
        _device.Indices = _quadIb;

        if (_needsClear)
        {
            ClearTarget(_heightRead);
            ClearTarget(_heightWrite);
            ClearTarget(_velRead);
            ClearTarget(_velWrite);
            ClearTarget(_pressRead);
            ClearTarget(_pressWrite);
            ClearTarget(_dyeRead);
            ClearTarget(_dyeWrite);
            _needsClear = false;
        }

        LastDisturberCount = _disturbers.Count;

        // Only the first step scrolls the window and stamps the disturbers queued since the last frame.
        for (int step = 0; IsAvailable && step < steps; step++)
        {
            Vector2 stepShift = step == 0 ? shiftUv : Vector2.Zero;
            if (NavierStokesEnabled)
            {
                RunNavierStokesPasses(stepDt, stepShift);
            }
            else
            {
                // Lightweight fallback when Navier-Stokes is toggled off: shift & fade dye + splat directly
                RunAdvectPass(_velRead, _dyeRead, _dyeWrite, stepDt, dissipation: 0.95f,
                    texelSize: 1f / DyeResolution, isVelocity: false, stepShift, riverFlowStrength: 0.75f, foamSpread: 0.10f);
                Swap(ref _dyeRead, ref _dyeWrite);
                ApplySplatBatches(mode: 2, ref _dyeRead, ref _dyeWrite);
            }

            // Heightfield shallow-water wave equation (evanw/webgl-water, MIT)
            RunHeightfieldPass(stepDt, stepShift);
            ApplySplatBatches(mode: 0, ref _heightRead, ref _heightWrite);
            _disturbers.Clear();
        }

        _disturbers.Clear();

        // Unbind render target cleanly before returning to caller
        _device.SetRenderTarget(null);
        _device.BlendState = prevBlend;
        _device.DepthStencilState = prevDepth;
        _device.RasterizerState = prevRaster;

        _stepWatch.Stop();
        LastStepCpuMs = (float)_stepWatch.Elapsed.TotalMilliseconds;
    }

    private void RunNavierStokesPasses(float dt, Vector2 shiftUv)
    {
        float velTexel = 1f / VelocityResolution;
        var velTexelVec = new Vector4(velTexel, velTexel, 0f, 0f);

        // 1. Advect velocity (also handles integer-texel window scroll & ambient river current relaxation)
        RunAdvectPass(_velRead, _velRead, _velWrite, dt, dissipation: 0.65f,
            texelSize: velTexel, isVelocity: true, shiftUv, riverFlowStrength: 1.15f, foamSpread: 0f);
        Swap(ref _velRead, ref _velWrite);

        // 2. Splat character/enemy/dodge velocity impulses
        ApplySplatBatches(mode: 1, ref _velRead, ref _velWrite);

        // 3. Curl (vorticity field)
        _device.SetRenderTarget(_curlTarget);
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _curlEffect.Parameters["TexelParams"].SetValue(velTexelVec);
        _curlEffect.Parameters["VelocityTex"].SetValue(_velRead);
        DrawFullscreen(_curlEffect);

        // 4. Vorticity confinement (swirling eddies behind wading actors & riverbanks)
        _device.SetRenderTarget(_velWrite);
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _device.SamplerStates[1] = SamplerState.LinearClamp;
        _device.SamplerStates[2] = SamplerState.LinearClamp;
        _vorticityEffect.Parameters["VorticityParams"].SetValue(new Vector4(velTexel, velTexel, 18f, dt));
        _vorticityEffect.Parameters["VelocityTex"].SetValue(_velRead);
        _vorticityEffect.Parameters["CurlTex"].SetValue(_curlTarget);
        _vorticityEffect.Parameters["MaskTex"].SetValue(_maskTex);
        DrawFullscreen(_vorticityEffect);
        Swap(ref _velRead, ref _velWrite);

        // 5. Divergence (with shoreline bounce boundary condition)
        _device.SetRenderTarget(_divTarget);
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _device.SamplerStates[1] = SamplerState.PointClamp;
        _divergenceEffect.Parameters["TexelParams"].SetValue(velTexelVec);
        _divergenceEffect.Parameters["VelocityTex"].SetValue(_velRead);
        _divergenceEffect.Parameters["MaskTex"].SetValue(_maskTex);
        DrawFullscreen(_divergenceEffect);

        // 6. Jacobi pressure iterations
        _device.SamplerStates[0] = SamplerState.PointClamp;
        _device.SamplerStates[1] = SamplerState.PointClamp;
        _device.SamplerStates[2] = SamplerState.PointClamp;
        _pressureEffect.Parameters["TexelParams"].SetValue(velTexelVec);
        _pressureEffect.Parameters["DivergenceTex"].SetValue(_divTarget);
        _pressureEffect.Parameters["MaskTex"].SetValue(_maskTex);
        for (int i = 0; i < PressureIterations; i++)
        {
            _device.SetRenderTarget(_pressWrite);
            _pressureEffect.Parameters["PressureTex"].SetValue(_pressRead);
            DrawFullscreen(_pressureEffect);
            Swap(ref _pressRead, ref _pressWrite);
        }

        // 7. Gradient subtract (divergence-free incompressible velocity field)
        _device.SetRenderTarget(_velWrite);
        _device.SamplerStates[0] = SamplerState.PointClamp;
        _device.SamplerStates[1] = SamplerState.LinearClamp;
        _device.SamplerStates[2] = SamplerState.PointClamp;
        _gradSubEffect.Parameters["TexelParams"].SetValue(velTexelVec);
        _gradSubEffect.Parameters["PressureTex"].SetValue(_pressRead);
        _gradSubEffect.Parameters["VelocityTex"].SetValue(_velRead);
        _gradSubEffect.Parameters["MaskTex"].SetValue(_maskTex);
        DrawFullscreen(_gradSubEffect);
        Swap(ref _velRead, ref _velWrite);

        // 8. Advect foam & stirred mud/sediment dye through the divergence-free velocity field
        RunAdvectPass(_velRead, _dyeRead, _dyeWrite, dt, dissipation: 0.72f,
            texelSize: 1f / DyeResolution, isVelocity: false, shiftUv, riverFlowStrength: 1.05f, foamSpread: 0.14f);
        Swap(ref _dyeRead, ref _dyeWrite);

        // 9. Splat new foam & stirred riverbed mud from moving actors
        ApplySplatBatches(mode: 2, ref _dyeRead, ref _dyeWrite);
    }

    private void RunAdvectPass(RenderTarget2D velocity, RenderTarget2D source, RenderTarget2D dest,
        float dt, float dissipation, float texelSize, bool isVelocity, Vector2 shiftUv,
        float riverFlowStrength, float foamSpread)
    {
        _device.SetRenderTarget(dest);
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _device.SamplerStates[1] = SamplerState.LinearClamp;
        _device.SamplerStates[2] = SamplerState.LinearClamp;
        _advectEffect.Parameters["AdvectParams"].SetValue(new Vector4(dt, dissipation, texelSize, isVelocity ? 1f : 0f));
        _advectEffect.Parameters["ShiftParams"].SetValue(new Vector4(shiftUv.X, shiftUv.Y, riverFlowStrength, foamSpread));
        _advectEffect.Parameters["VelocityTex"].SetValue(velocity);
        _advectEffect.Parameters["SourceTex"].SetValue(source);
        _advectEffect.Parameters["MaskTex"].SetValue(_maskTex);
        DrawFullscreen(_advectEffect);
    }

    private void RunHeightfieldPass(float dt, Vector2 shiftUv)
    {
        _device.SetRenderTarget(_heightWrite);
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _device.SamplerStates[1] = SamplerState.LinearClamp;
        _device.SamplerStates[2] = SamplerState.LinearClamp;
        _heightStepEffect.Parameters["WaveParams"].SetValue(new Vector4(1f / HeightResolution, 0.95f, 0.984f, dt));
        _heightStepEffect.Parameters["ShiftParams"].SetValue(new Vector4(shiftUv.X, shiftUv.Y, 0.75f, 0f));
        _heightStepEffect.Parameters["HeightTex"].SetValue(_heightRead);
        _heightStepEffect.Parameters["MaskTex"].SetValue(_maskTex);
        _heightStepEffect.Parameters["VelocityTex"].SetValue(_velRead);
        DrawFullscreen(_heightStepEffect);
        Swap(ref _heightRead, ref _heightWrite);
    }

    private void ApplySplatBatches(int mode, ref RenderTarget2D readRt, ref RenderTarget2D writeRt)
    {
        if (_disturbers.Count == 0)
            return;

        float invWin = 1f / WindowSizeMeters;
        int index = 0;
        while (index < _disturbers.Count)
        {
            int count = 0;
            while (count < 4 && index < _disturbers.Count)
            {
                var d = _disturbers[index++];
                float u = (d.WorldX - WindowOrigin.X) * invWin + 0.5f;
                float v = (d.WorldZ - WindowOrigin.Y) * invWin + 0.5f;
                if (u < -0.05f || u > 1.05f || v < -0.05f || v > 1.05f)
                    continue;

                float radUv = Math.Clamp(d.RadiusMeters * invWin, 0.004f, 0.14f);
                if (mode == 0)
                {
                    if (MathF.Abs(d.WaveStrength) < 1e-4f)
                        continue;
                    _batchPos[count] = new Vector4(u, v, radUv, d.WaveStrength);
                    _batchVal[count] = new Vector4(0.32f, 0.68f, 0f, d.FoamStrength * 0.6f);
                }
                else if (mode == 1)
                {
                    float speedSq = d.VelX * d.VelX + d.VelZ * d.VelZ;
                    if (speedSq < 0.01f)
                        continue;
                    _batchPos[count] = new Vector4(u, v, radUv * 1.25f, 0.55f);
                    _batchVal[count] = new Vector4(d.VelX, d.VelZ, 0f, 0f);
                }
                else
                {
                    if (d.FoamStrength + d.SedimentStrength + d.AccentStrength < 1e-4f)
                        continue;
                    _batchPos[count] = new Vector4(u, v, radUv * 1.15f, 1f);
                    _batchVal[count] = new Vector4(d.FoamStrength, d.SedimentStrength, d.AccentStrength, 0f);
                }
                count++;
            }

            if (count == 0)
                continue;

            for (int k = count; k < 4; k++)
            {
                _batchPos[k] = Vector4.Zero;
                _batchVal[k] = Vector4.Zero;
            }

            _device.SetRenderTarget(writeRt);
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _device.SamplerStates[1] = SamplerState.PointClamp;
            _splatEffect.Parameters["SimInfo"].SetValue(new Vector4(mode, count, 0f, 0f));
            _splatEffect.Parameters["SplatPos0"].SetValue(_batchPos[0]);
            _splatEffect.Parameters["SplatVal0"].SetValue(_batchVal[0]);
            _splatEffect.Parameters["SplatPos1"].SetValue(_batchPos[1]);
            _splatEffect.Parameters["SplatVal1"].SetValue(_batchVal[1]);
            _splatEffect.Parameters["SplatPos2"].SetValue(_batchPos[2]);
            _splatEffect.Parameters["SplatVal2"].SetValue(_batchVal[2]);
            _splatEffect.Parameters["SplatPos3"].SetValue(_batchPos[3]);
            _splatEffect.Parameters["SplatVal3"].SetValue(_batchVal[3]);
            _splatEffect.Parameters["ExtraParams"].SetValue(Vector4.Zero);
            _splatEffect.Parameters["TargetTex"].SetValue(readRt);
            _splatEffect.Parameters["MaskTex"].SetValue(_maskTex);
            DrawFullscreen(_splatEffect);
            Swap(ref readRt, ref writeRt);
        }
    }

    private void DrawFullscreen(Effect effect)
    {
        foreach (var pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, 2);
        }
    }

    private void ClearTarget(RenderTarget2D rt)
    {
        _device.SetRenderTarget(rt);
        _device.Clear(Color.Transparent);
    }

    /// <summary>Resamples the next few mask rows for a seasonal refresh; uploads once the last row is done.</summary>
    private void ContinueSeasonRefresh()
    {
        if (_seasonRefreshRow < 0)
            return;
        int end = Math.Min(HeightResolution, _seasonRefreshRow + SeasonRefreshRowsPerFrame);
        for (int z = _seasonRefreshRow; z < end; z++)
        for (int x = 0; x < HeightResolution; x++)
            _maskPixels[z * HeightResolution + x] = SampleMaskTexel(x, z);
        _seasonRefreshRow = end;
        if (_seasonRefreshRow < HeightResolution)
            return;
        _seasonRefreshRow = -1;
        UploadMask();
    }

    private void RebuildFullMask()
    {
        for (int z = 0; z < HeightResolution; z++)
        for (int x = 0; x < HeightResolution; x++)
            _maskPixels[z * HeightResolution + x] = SampleMaskTexel(x, z);
        UploadMask();
    }

    /// <summary>
    /// Shifts existing mask texels in-place and samples only the newly exposed border strips so walking
    /// across water never causes a CPU spike.
    /// </summary>
    private void ScrollAndFillMask(int deltaX, int deltaZ)
    {
        const int n = HeightResolution;
        Array.Copy(_maskPixels, _maskScratch, _maskPixels.Length);

        for (int z = 0; z < n; z++)
        {
            int srcZ = z + deltaZ;
            bool zValid = srcZ >= 0 && srcZ < n;
            int dstRow = z * n;

            if (!zValid)
            {
                for (int x = 0; x < n; x++)
                    _maskPixels[dstRow + x] = SampleMaskTexel(x, z);
                continue;
            }

            int srcRow = srcZ * n;
            int copyStart = Math.Max(0, -deltaX);
            int copyEnd = Math.Min(n, n - deltaX);
            if (copyEnd > copyStart)
                Array.Copy(_maskScratch, srcRow + copyStart + deltaX, _maskPixels, dstRow + copyStart, copyEnd - copyStart);

            for (int x = 0; x < copyStart; x++)
                _maskPixels[dstRow + x] = SampleMaskTexel(x, z);
            for (int x = copyEnd; x < n; x++)
                _maskPixels[dstRow + x] = SampleMaskTexel(x, z);
        }

        UploadMask();
    }

    /// <summary>
    /// Copies <see cref="_maskPixels"/> into the mask target by drawing one point per texel from a dynamic vertex
    /// buffer, which (unlike Texture2D.SetData on DesktopGL) does not stall the CPU on the GPU queue. Leaves the mask
    /// bound as render target; the caller's device states are restored.
    /// </summary>
    private void UploadMask()
    {
        for (int i = 0; i < _maskPixels.Length; i++)
            _maskPoints[i].Color = _maskPixels[i];
        _maskPointVb.SetData(_maskPoints, 0, _maskPoints.Length, SetDataOptions.Discard);

        var prevBlend = _device.BlendState;
        var prevDepth = _device.DepthStencilState;
        var prevRaster = _device.RasterizerState;
        _device.SetRenderTarget(_maskTex);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SetVertexBuffer(_maskPointVb);
        _maskEffect.CurrentTechnique.Passes[0].Apply();
        _device.DrawPrimitives(PrimitiveType.PointList, 0, _maskPoints.Length);
        _device.BlendState = prevBlend;
        _device.DepthStencilState = prevDepth;
        _device.RasterizerState = prevRaster;
    }

    private Color SampleMaskTexel(int tx, int tz)
    {
        float u = (tx + 0.5f) / HeightResolution;
        float v = (tz + 0.5f) / HeightResolution;
        float wx = WindowOrigin.X + (u - 0.5f) * WindowSizeMeters;
        float wz = WindowOrigin.Y + (v - 0.5f) * WindowSizeMeters;

        // Continuous cell-centered bilinear sampling across the 1 m depth grid (zero integer stair-stepping)
        float cx = wx - 0.5f;
        float cz = wz - 0.5f;
        int x0 = (int)MathF.Floor(cx);
        int z0 = (int)MathF.Floor(cz);
        float fx = cx - x0;
        float fz = cz - z0;

        float d00 = _terrain.GetWaterDepth(x0 + 0.5f, z0 + 0.5f);
        float d10 = _terrain.GetWaterDepth(x0 + 1.5f, z0 + 0.5f);
        float d01 = _terrain.GetWaterDepth(x0 + 0.5f, z0 + 1.5f);
        float d11 = _terrain.GetWaterDepth(x0 + 1.5f, z0 + 1.5f);
        float depth = MathHelper.Lerp(MathHelper.Lerp(d00, d10, fx), MathHelper.Lerp(d01, d11, fx), fz);

        if (depth <= 0.01f)
            return new Color(0, 0, 128, 128);

        byte waterMask = (byte)Math.Clamp((int)(Math.Clamp(depth / 0.14f, 0f, 1f) * 255f), 0, 255);
        byte depthByte = (byte)Math.Clamp((int)(Math.Clamp(depth / MaskDepthScaleMeters, 0f, 1f) * 255f), 0, 255);

        Vector2 flow = SampleRiverFlow(wx, wz);
        byte flowX = (byte)Math.Clamp((int)((flow.X * 0.5f + 0.5f) * 255f), 0, 255);
        byte flowZ = (byte)Math.Clamp((int)((flow.Y * 0.5f + 0.5f) * 255f), 0, 255);
        return new Color(waterMask, depthByte, flowX, flowZ);
    }

    // One array read per texel (RiverFlowGrid): the former scan over all ~450 river segments made a full mask
    // rebuild cost 1-2.6 s next to water, which was the stutter on every seasonal water-level step.
    private Vector2 SampleRiverFlow(float wx, float wz) => _riverFlow.FlowAt(wx, wz);

    private RenderTarget2D CreateSimTarget(int size, SurfaceFormat format) =>
        _resources.Track(new RenderTarget2D(_device, size, size, mipMap: false, format, DepthFormat.None,
            preferredMultiSampleCount: 0, RenderTargetUsage.DiscardContents));

    private Effect? LoadEffect(string contentRoot, string shaderName) =>
        ShaderLoader.TryLoad(_device, contentRoot, shaderName, _log) is { } effect ? _resources.Track(effect) : null;

    private static void Swap(ref RenderTarget2D a, ref RenderTarget2D b) => (a, b) = (b, a);

    public void Dispose() => _resources.Dispose();
}
