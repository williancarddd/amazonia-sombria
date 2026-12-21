namespace AmazoniaSombria.Core.World;

/// <summary>
/// Mutable per-cell state of the ground, laid over the static terrain height and base-material field.
/// Gameplay writes into it (footsteps, rain, spills, burns) and the <c>ITerrainQuery</c> implementation
/// reads it back in <c>GetSurfaceAt</c>, which is what lets the floor remember what happened on it:
/// mud tracked out of a creek onto dry litter, a trail worn in where the player actually walks,
/// ground still damp after a downpour.
/// </summary>
/// <remarks>
/// <para><b>Layout.</b> A square grid centred on <see cref="CentreX"/>, <see cref="CentreZ"/> (the world
/// origin by default; the Tiled world passes its own centre), covering ±<see cref="HalfSizeMetres"/> on X and Z, with
/// <see cref="SurfaceState.ChannelCount"/> bytes per cell stored cell-major so one cell is one
/// contiguous read. At the default 0.5 m cell a 224 x 224 m region costs about 1 MB.</para>
///
/// <para><b>Cost.</b> Only cells that have been written are tracked, in <see cref="ActiveCellCount"/>.
/// <see cref="Update"/> walks that list alone and compacts it in place, so a cold world costs nothing
/// and a well-travelled one costs a few thousand byte subtractions per frame. Decay is linear and
/// uniform, which lets a single per-channel step be subtracted from every active cell; the fractional
/// remainder is carried in a debt accumulator so even a very slow rate never rounds away to zero.</para>
///
/// <para><b>Determinism.</b> No randomness and no floating-point accumulation per cell, so a replayed
/// input sequence produces an identical grid.</para>
/// </remarks>
public sealed class SurfaceState
{
    /// <summary>Bytes stored per cell: one per <see cref="SurfaceChannel"/>.</summary>
    public const int ChannelCount = 4;

    /// <summary>
    /// Default cell edge in metres. Half a metre keeps a single footprint inside one or two cells
    /// while staying far cheaper than a per-texel grid; it is a memory/precision trade-off rather
    /// than a balancing number, so it lives here and not in <c>balance_constants</c>.
    /// </summary>
    public const float DefaultCellSizeMetres = 0.5f;

    private const float ByteScale = 255f;

    private readonly byte[] _cells;
    private readonly bool[] _isActive;
    private readonly List<int> _active;
    private readonly float[] _decayDebt = new float[ChannelCount];
    private readonly byte[] _decayStep = new byte[ChannelCount];
    private readonly SurfaceDecayProfile _decay;

    /// <summary>Half the edge of the covered square, in metres.</summary>
    public float HalfSizeMetres { get; }

    /// <summary>World X of the grid centre.</summary>
    public float CentreX { get; }

    /// <summary>World Z of the grid centre.</summary>
    public float CentreZ { get; }

    /// <summary>Cell edge in metres.</summary>
    public float CellSizeMetres { get; }

    /// <summary>Number of cells along one axis.</summary>
    public int Resolution { get; }

    /// <summary>Cells currently holding a non-zero channel. Diagnostic for the debug overlay.</summary>
    public int ActiveCellCount => _active.Count;

    public SurfaceState(float halfSizeMetres, SurfaceDecayProfile decay, float cellSizeMetres = DefaultCellSizeMetres,
        float centreX = 0f, float centreZ = 0f)
    {
        ArgumentNullException.ThrowIfNull(decay);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(halfSizeMetres, 0f);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(cellSizeMetres, 0f);

        HalfSizeMetres = halfSizeMetres;
        CentreX = centreX;
        CentreZ = centreZ;
        CellSizeMetres = cellSizeMetres;
        Resolution = Math.Max(1, (int)MathF.Ceiling(halfSizeMetres * 2f / cellSizeMetres));
        _decay = decay;
        _cells = new byte[Resolution * Resolution * ChannelCount];
        _isActive = new bool[Resolution * Resolution];
        _active = new List<int>(4096);
    }

    /// <summary>
    /// Adds <paramref name="amount"/> (normalised, saturating at 1) to a channel over a disc of
    /// <paramref name="radiusMetres"/>, falling off linearly to zero at the rim. A non-positive
    /// radius writes the single cell containing the point.
    /// </summary>
    /// <remarks>
    /// A disc smaller than the distance between cell centres can sit entirely between them and cover no
    /// centre at all, so a radius under about 0.36 m at the default cell would silently write nothing.
    /// When that happens the whole amount goes to the cell containing the point instead: a footprint-sized
    /// stamp always lands somewhere rather than vanishing depending on where in a cell the foot fell.
    /// </remarks>
    public void Deposit(SurfaceChannel channel, float x, float z, float amount, float radiusMetres)
    {
        if (amount <= 0f)
            return;

        if (radiusMetres <= 0f)
        {
            DepositPoint(channel, x, z, amount);
            return;
        }

        int minX = GridIndex(x - radiusMetres, CentreX);
        int maxX = GridIndex(x + radiusMetres, CentreX);
        int minZ = GridIndex(z - radiusMetres, CentreZ);
        int maxZ = GridIndex(z + radiusMetres, CentreZ);
        float invRadius = 1f / radiusMetres;
        int channelIndex = (int)channel;
        bool wroteAnything = false;

        for (int gz = Math.Max(minZ, 0); gz <= Math.Min(maxZ, Resolution - 1); gz++)
        {
            float dz = CellCentre(gz, CentreZ) - z;
            for (int gx = Math.Max(minX, 0); gx <= Math.Min(maxX, Resolution - 1); gx++)
            {
                float dx = CellCentre(gx, CentreX) - x;
                float t = MathF.Sqrt(dx * dx + dz * dz) * invRadius;
                if (t >= 1f)
                    continue;

                AddToCell(gz * Resolution + gx, channelIndex, amount * (1f - t));
                wroteAnything = true;
            }
        }

        if (!wroteAnything)
            DepositPoint(channel, x, z, amount);
    }

    /// <summary>Adds to the single cell containing the point, with no falloff.</summary>
    public void DepositPoint(SurfaceChannel channel, float x, float z, float amount)
    {
        if (amount <= 0f)
            return;

        int gx = GridIndex(x, CentreX);
        int gz = GridIndex(z, CentreZ);
        if ((uint)gx >= (uint)Resolution || (uint)gz >= (uint)Resolution)
            return;

        AddToCell(gz * Resolution + gx, (int)channel, amount);
    }

    /// <summary>
    /// Bilinearly samples a channel in [0, 1]. Points outside the grid read as zero, so the live
    /// layer fades out at the world edge instead of smearing the border value outwards.
    /// </summary>
    public float Sample(SurfaceChannel channel, float x, float z)
    {
        float fx = (x - CentreX + HalfSizeMetres) / CellSizeMetres - 0.5f;
        float fz = (z - CentreZ + HalfSizeMetres) / CellSizeMetres - 0.5f;
        int gx = (int)MathF.Floor(fx);
        int gz = (int)MathF.Floor(fz);
        float tx = fx - gx;
        float tz = fz - gz;
        int channelIndex = (int)channel;

        float top = Lerp(RawAt(gx, gz, channelIndex), RawAt(gx + 1, gz, channelIndex), tx);
        float bottom = Lerp(RawAt(gx, gz + 1, channelIndex), RawAt(gx + 1, gz + 1, channelIndex), tx);
        return Lerp(top, bottom, tz) * (1f / ByteScale);
    }

    /// <summary>Nearest-cell sample in [0, 1], for callers that want the raw stored value.</summary>
    public float SampleCell(SurfaceChannel channel, float x, float z)
    {
        int gx = GridIndex(x, CentreX);
        int gz = GridIndex(z, CentreZ);
        return RawAt(gx, gz, (int)channel) * (1f / ByteScale);
    }

    /// <summary>
    /// Advances linear decay over the active cells only. Channels whose accumulated debt has not yet
    /// reached a whole byte are left untouched this frame, so calling this every frame is cheap.
    /// </summary>
    public void Update(float deltaSeconds)
    {
        if (deltaSeconds <= 0f || _active.Count == 0)
            return;

        bool anyStep = false;
        for (int c = 0; c < ChannelCount; c++)
        {
            float rate = _decay.PerSecond((SurfaceChannel)c);
            if (rate > 0f)
                _decayDebt[c] += rate * ByteScale * deltaSeconds;

            int whole = (int)_decayDebt[c];
            if (whole > 0)
            {
                byte step = (byte)Math.Min(whole, 255);
                _decayStep[c] = step;
                _decayDebt[c] -= step;
                anyStep = true;
            }
            else
            {
                _decayStep[c] = 0;
            }
        }

        if (!anyStep)
            return;

        int write = 0;
        for (int read = 0; read < _active.Count; read++)
        {
            int cell = _active[read];
            int offset = cell * ChannelCount;
            bool stillActive = false;

            for (int c = 0; c < ChannelCount; c++)
            {
                byte value = _cells[offset + c];
                if (value == 0)
                    continue;

                byte step = _decayStep[c];
                byte next = value > step ? (byte)(value - step) : (byte)0;
                _cells[offset + c] = next;
                if (next != 0)
                    stillActive = true;
            }

            if (stillActive)
                _active[write++] = cell;
            else
                _isActive[cell] = false;
        }

        if (write < _active.Count)
            _active.RemoveRange(write, _active.Count - write);
    }

    /// <summary>Resets every channel of every cell. Used when a save is loaded or a region reset.</summary>
    public void Clear()
    {
        for (int i = 0; i < _active.Count; i++)
        {
            int cell = _active[i];
            Array.Clear(_cells, cell * ChannelCount, ChannelCount);
            _isActive[cell] = false;
        }

        _active.Clear();
        Array.Clear(_decayDebt);
        Array.Clear(_decayStep);
    }

    private void AddToCell(int cell, int channelIndex, float amount)
    {
        int offset = cell * ChannelCount + channelIndex;
        int added = (int)MathF.Round(amount * ByteScale);
        if (added <= 0)
            return;

        int next = _cells[offset] + added;
        _cells[offset] = (byte)Math.Min(next, 255);

        if (!_isActive[cell])
        {
            _isActive[cell] = true;
            _active.Add(cell);
        }
    }

    private byte RawAt(int gx, int gz, int channelIndex) =>
        (uint)gx < (uint)Resolution && (uint)gz < (uint)Resolution
            ? _cells[(gz * Resolution + gx) * ChannelCount + channelIndex]
            : (byte)0;

    private int GridIndex(float worldCoordinate, float centre) =>
        (int)MathF.Floor((worldCoordinate - centre + HalfSizeMetres) / CellSizeMetres);

    private float CellCentre(int gridIndex, float centre) =>
        (gridIndex + 0.5f) * CellSizeMetres - HalfSizeMetres + centre;

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
