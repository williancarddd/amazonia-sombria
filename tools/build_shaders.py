#!/usr/bin/env python3
"""
Compila shaders GLSL customizados para o formato binário MGFX v11 (OpenGL)
usado pelo MonoGame 3.8.6.1 DesktopGL, sem depender de MGCB/Wine.

Gera:
  - Content/Shaders/water_fluid_splat.mgfx      (injeção de impulsos, ondas e espuma/sedimento — MIT)
  - Content/Shaders/water_fluid_advect.mgfx     (advecção semi-Lagrangiana Navier-Stokes — MIT)
  - Content/Shaders/water_fluid_curl.mgfx       (vorticidade/curl 2D Navier-Stokes — MIT)
  - Content/Shaders/water_fluid_vorticity.mgfx  (confinamento de vorticidade — MIT)
  - Content/Shaders/water_fluid_divergence.mgfx (divergência com contorno de margem — MIT)
  - Content/Shaders/water_fluid_pressure.mgfx   (solver de pressão Jacobi — MIT)
  - Content/Shaders/water_fluid_gradsub.mgfx    (projeção livre de divergência — MIT)
  - Content/Shaders/water_height_step.mgfx      (equação de onda 2D heightfield — MIT)
  - Content/Shaders/water_surface.mgfx          (superfície óptica: refração, Beer-Lambert, SSS, Fresnel, cáusticas e espuma — MIT)
  - Content/Shaders/vegetation_wind.mgfx        (vento por vértice nas copas, D42)
  - Content/Shaders/terrain_surface.mgfx        (solo anti-tiling, D45)
  - Content/Shaders/skill_vfx_surface.mgfx      (superfície dos efeitos de habilidade)

Fog convention (R7-N2): every shader fogs by view depth (clip.w), the same linear depth fog BasicEffect and
AlphaTestEffect use, so terrain, foliage, water, rocks and sprites fade together.
Light convention (R7-01): LightDir is the direction TOWARDS the sun/moon, so the Lambert term is dot(N, LightDir).
"""
import struct
import zlib
from pathlib import Path

MGFX_VERSION = 11
PROFILE_OPENGL = 0

# EffectParameterClass
CLASS_SCALAR = 0
CLASS_VECTOR = 1
CLASS_MATRIX = 2
CLASS_OBJECT = 3

# EffectParameterType
TYPE_SINGLE = 3
TYPE_TEXTURE2D = 7

# VertexElementUsage
USAGE_POSITION = 0
USAGE_COLOR = 1
USAGE_TEXCOORD = 2


def write_7bit_str(buf: bytearray, s: str) -> None:
    b = s.encode("utf-8")
    n = len(b)
    while n >= 0x80:
        buf.append((n & 0x7F) | 0x80)
        n >>= 7
    buf.append(n)
    buf.extend(b)


def pack_mgfx(
    name: str,
    cbuffers: list[dict],
    shaders: list[dict],
    parameters: list[dict],
    technique_name: str,
    vs_index: int,
    ps_index: int,
) -> bytes:
    body = bytearray()

    # 1. Constant buffers
    body.extend(struct.pack("<i", len(cbuffers)))
    for cb in cbuffers:
        write_7bit_str(body, cb["name"])
        body.extend(struct.pack("<H", cb["size"]))
        body.extend(struct.pack("<i", len(cb["params"])))
        for p_idx, offset in cb["params"]:
            body.extend(struct.pack("<iH", p_idx, offset))

    # 2. Shaders
    body.extend(struct.pack("<i", len(shaders)))
    for sh in shaders:
        body.append(sh["stage"])  # 0 = Pixel, 1 = Vertex
        write_7bit_str(body, sh["file"])
        write_7bit_str(body, sh["entry"])
        code = sh["code"].encode("utf-8")
        body.extend(struct.pack("<i", len(code)))
        body.extend(code)

        # Samplers
        samplers = sh.get("samplers", [])
        body.append(len(samplers))
        for smp in samplers:
            body.append(0)  # SamplerType.Sampler2D
            body.append(smp["tex_slot"])
            body.append(smp["smp_slot"])
            body.append(0)  # hasSamplerState = false
            write_7bit_str(body, smp["name"])
            body.append(smp["param_index"])

        # Constant buffer indices used by this shader
        cb_ids = sh.get("cbuffers", [])
        body.append(len(cb_ids))
        for cid in cb_ids:
            body.append(cid)

        # Vertex attributes (for VS)
        attrs = sh.get("attrs", [])
        body.append(len(attrs))
        for attr in attrs:
            write_7bit_str(body, attr["name"])
            body.append(attr["usage"])
            body.append(attr["index"])
            body.extend(struct.pack("<h", attr["location"]))

    # 3. Parameters
    body.extend(struct.pack("<i", len(parameters)))
    for prm in parameters:
        body.append(prm["class"])
        body.append(prm["type"])
        write_7bit_str(body, prm["name"])
        write_7bit_str(body, "")  # semantic
        body.extend(struct.pack("<i", 0))  # annotations
        rows = prm.get("rows", 0)
        cols = prm.get("cols", 0)
        body.append(rows)
        body.append(cols)
        body.extend(struct.pack("<i", 0))  # elements
        body.extend(struct.pack("<i", 0))  # struct members
        if prm["class"] in (CLASS_SCALAR, CLASS_VECTOR, CLASS_MATRIX):
            body.extend(b"\x00" * (rows * cols * 4))

    # 4. Techniques (1 technique, 1 pass)
    body.extend(struct.pack("<i", 1))
    write_7bit_str(body, technique_name)
    body.extend(struct.pack("<i", 0))  # annotations
    body.extend(struct.pack("<i", 1))  # pass count
    write_7bit_str(body, "Pass0")
    body.extend(struct.pack("<i", 0))  # annotations
    body.extend(struct.pack("<ii", vs_index, ps_index))
    body.extend(bytes([0, 0, 0]))  # no custom blend/depth/rasterizer state

    key = zlib.crc32(body) & 0x7FFFFFFF
    header = b"MGFX" + struct.pack("<BBi", MGFX_VERSION, PROFILE_OPENGL, key)
    # MonoGame 3.8.6.1 (MGFX v11) termina o stream com a assinatura "MGFX" (4 bytes)
    return header + bytes(body) + b"MGFX"


def build_all() -> None:
    out_dir = Path("Content/Shaders")
    out_dir.mkdir(parents=True, exist_ok=True)

    water_outputs = build_water_shaders(out_dir)
    veg_name, veg_size = build_vegetation_shader(out_dir)
    ter_name, ter_size = build_terrain_shader(out_dir)
    vfx_outputs = build_skill_vfx_shaders(out_dir)
    summary = ", ".join(f"{n} ({sz}B)" for n, sz in [*water_outputs, *vfx_outputs])
    print(f"Gerados: {summary}, {veg_name} ({veg_size}B), {ter_name} ({ter_size}B)")


# =====================================================================
# WATER & DYNAMIC FLUID SHADERS (MIT open-source algorithms)
#   - Heightfield wave solver adapted from evanw/webgl-water (MIT)
#   - 2D Navier-Stokes solver adapted from PavelDoGreat/WebGL-Fluid-Simulation (MIT)
#   - Optical surface (Beer-Lambert, SSS, refraction, Fresnel, caustics, foam)
#     adapted from tuxalin/water-shader & Aureliengmz/clearwater (MIT)
# =====================================================================

SIM_QUAD_VS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform vec4 posFixup;

attribute vec4 vs_v0; // NDC Position (-1..1)
attribute vec2 vs_v1; // TexCoord (0..1)

varying vec2 vUv;

void main()
{
    gl_Position = vec4(vs_v0.xy, 0.0, 1.0);
    gl_Position.y = gl_Position.y * posFixup.y;
    gl_Position.xy += posFixup.zw * gl_Position.ww;
    vUv = vs_v1;
}
"""

# --- Water 1: Splat shader (injects ripples, velocity wakes, foam & sediment) ---
WATER_SPLAT_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform sampler2D ps_s0; // TargetTex (current state)
uniform sampler2D ps_s1; // MaskTex (r=waterMask, g=depth01, ba=flowDir)
uniform vec4 ps_uniforms_vec4[10];
// [0] = SimInfo:   (mode: 0=height, 1=velocity, 2=dye, count, unused, unused)
// [1] = SplatPos0: (u, v, radiusUv, strength)
// [2] = SplatVal0: (valR, valG, valB, valA)
// [3] = SplatPos1
// [4] = SplatVal1
// [5] = SplatPos2
// [6] = SplatVal2
// [7] = SplatPos3
// [8] = SplatVal3
// [9] = ExtraParams: (shiftU, shiftV, unused, unused)

varying vec2 vUv;

vec4 applyOneSplat(vec2 uv, vec4 posRad, vec4 val, float mode, float waterMask)
{
    if (posRad.z <= 0.00001) return vec4(0.0);
    vec2 d = uv - posRad.xy;
    float r2 = posRad.z * posRad.z;
    float dist2 = dot(d, d);
    if (dist2 > r2 * 9.0) return vec4(0.0);

    float g = exp(-dist2 / max(r2, 1e-6));
    if (mode < 0.5)
    {
        // Heightfield: bow wave in front + trough/ripple ring
        float dist = sqrt(dist2);
        float ring = cos(clamp(dist / max(posRad.z, 1e-4), 0.0, 1.0) * 3.14159265) * 0.5 + 0.5;
        float h = (g * 0.65 + ring * 0.35 * step(dist, posRad.z * 1.4)) * posRad.w;
        return vec4(val.r * h, val.g * h, 0.0, val.a * g) * waterMask;
    }
    else if (mode < 1.5)
    {
        // Navier-Stokes velocity impulse
        return vec4(val.rg * g * posRad.w, 0.0, 0.0) * waterMask;
    }
    else
    {
        // Dye: R=white foam, G=stirred sediment/mud, B=energy
        return vec4(val.rgb * g * posRad.w, 0.0) * waterMask;
    }
}

void main()
{
    vec2 srcUv = vUv + ps_uniforms_vec4[9].xy;
    float inside = step(0.001, srcUv.x) * step(srcUv.x, 0.999) * step(0.001, srcUv.y) * step(srcUv.y, 0.999);
    vec4 base = texture2D(ps_s0, clamp(srcUv, vec2(0.001), vec2(0.999))) * inside;
    float waterMask = texture2D(ps_s1, vUv).r;
    float mode = ps_uniforms_vec4[0].x;
    float count = ps_uniforms_vec4[0].y;

    vec4 delta = vec4(0.0);
    if (count > 0.5) delta += applyOneSplat(vUv, ps_uniforms_vec4[1], ps_uniforms_vec4[2], mode, waterMask);
    if (count > 1.5) delta += applyOneSplat(vUv, ps_uniforms_vec4[3], ps_uniforms_vec4[4], mode, waterMask);
    if (count > 2.5) delta += applyOneSplat(vUv, ps_uniforms_vec4[5], ps_uniforms_vec4[6], mode, waterMask);
    if (count > 3.5) delta += applyOneSplat(vUv, ps_uniforms_vec4[7], ps_uniforms_vec4[8], mode, waterMask);

    vec4 res = base + delta;
    if (mode < 0.5)
    {
        res.r = clamp(res.r, -1.2, 1.2);
        res.g = clamp(res.g, -1.2, 1.2);
        res.a = clamp(res.a, 0.0, 1.5);
    }
    else if (mode < 1.5)
    {
        res.rg = clamp(res.rg, vec2(-8.0), vec2(8.0));
    }
    else
    {
        res.rgb = clamp(res.rgb, vec3(0.0), vec3(2.0));
    }
    gl_FragColor = res;
}
"""

# --- Water 2: Semi-Lagrangian Advection (Velocity & Dye/Foam/Sediment) ---
WATER_ADVECT_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform sampler2D ps_s0; // VelocityTex
uniform sampler2D ps_s1; // SourceTex (Velocity or Dye)
uniform sampler2D ps_s2; // MaskTex (r=waterMask, g=depth01, ba=riverFlow)
uniform vec4 ps_uniforms_vec4[2];
// [0] = AdvectParams: (dt, dissipation, texelSize, isVelocity)
// [1] = ShiftParams:  (shiftU, shiftV, riverFlowStrength, foamSpread)

varying vec2 vUv;

void main()
{
    float dt = ps_uniforms_vec4[0].x;
    float dissipation = ps_uniforms_vec4[0].y;
    float texel = ps_uniforms_vec4[0].z;
    float isVelocity = ps_uniforms_vec4[0].w;
    vec2 shift = ps_uniforms_vec4[1].xy;
    float riverStrength = ps_uniforms_vec4[1].z;

    vec4 mask = texture2D(ps_s2, vUv);
    float waterMask = mask.r;
    float softMask = smoothstep(0.01, 0.18, waterMask);
    if (softMask < 0.002)
    {
        gl_FragColor = vec4(0.0);
        return;
    }

    vec2 riverFlow = (mask.ba * 2.0 - 1.0) * riverStrength;
    vec2 vel = texture2D(ps_s0, vUv).rg;
    vec2 totalVel = vel + riverFlow * (1.0 - isVelocity * 0.55);

    vec2 coord = vUv + shift - dt * totalVel * texel * 18.0;
    float inside = step(0.002, coord.x) * step(coord.x, 0.998) * step(0.002, coord.y) * step(coord.y, 0.998);
    vec4 advected = texture2D(ps_s1, clamp(coord, vec2(0.002), vec2(0.998))) * inside;

    if (isVelocity > 0.5)
    {
        // Relax gently toward natural river flow + apply viscous dissipation
        vec2 vOut = advected.rg / (1.0 + dissipation * dt);
        vOut = mix(vOut, riverFlow, clamp(dt * 1.4 * length(riverFlow), 0.0, 0.25));
        gl_FragColor = vec4(vOut * softMask, 0.0, 1.0);
    }
    else
    {
        // Slight isotropic diffusion so foam & stirred mud spread organically
        vec4 nL = texture2D(ps_s1, clamp(coord - vec2(texel, 0.0), vec2(0.002), vec2(0.998)));
        vec4 nR = texture2D(ps_s1, clamp(coord + vec2(texel, 0.0), vec2(0.002), vec2(0.998)));
        vec4 nD = texture2D(ps_s1, clamp(coord - vec2(0.0, texel), vec2(0.002), vec2(0.998)));
        vec4 nU = texture2D(ps_s1, clamp(coord + vec2(0.0, texel), vec2(0.002), vec2(0.998)));
        vec4 diffused = mix(advected, (nL + nR + nD + nU) * 0.25, ps_uniforms_vec4[1].w);

        // Foam (R) fades gracefully so wakes dissolve naturally in ~0.8s without milky buildup
        vec3 decay = vec3(1.0 + dissipation * 3.8 * dt, 1.0 + dissipation * 0.55 * dt, 1.0 + dissipation * 1.8 * dt);
        vec3 dOut = (diffused.rgb / decay) * softMask;
        gl_FragColor = vec4(dOut, 1.0);
    }
}
"""

# --- Water 3: Navier-Stokes Curl ---
WATER_CURL_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform sampler2D ps_s0; // VelocityTex
uniform vec4 ps_uniforms_vec4[1]; // (texelX, texelY, 0, 0)

varying vec2 vUv;

void main()
{
    vec2 t = ps_uniforms_vec4[0].xy;
    float L = texture2D(ps_s0, vUv - vec2(t.x, 0.0)).g;
    float R = texture2D(ps_s0, vUv + vec2(t.x, 0.0)).g;
    float T = texture2D(ps_s0, vUv + vec2(0.0, t.y)).r;
    float B = texture2D(ps_s0, vUv - vec2(0.0, t.y)).r;
    float vorticity = 0.5 * ((R - L) - (T - B));
    gl_FragColor = vec4(vorticity, 0.0, 0.0, 1.0);
}
"""

# --- Water 4: Navier-Stokes Vorticity Confinement ---
WATER_VORTICITY_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform sampler2D ps_s0; // VelocityTex
uniform sampler2D ps_s1; // CurlTex
uniform sampler2D ps_s2; // MaskTex
uniform vec4 ps_uniforms_vec4[1]; // (texelX, texelY, curlStrength, dt)

varying vec2 vUv;

void main()
{
    vec2 t = ps_uniforms_vec4[0].xy;
    float curlStrength = ps_uniforms_vec4[0].z;
    float dt = ps_uniforms_vec4[0].w;

    float waterMask = texture2D(ps_s2, vUv).r;
    if (waterMask < 0.05)
    {
        gl_FragColor = vec4(0.0);
        return;
    }

    float L = abs(texture2D(ps_s1, vUv - vec2(t.x, 0.0)).r);
    float R = abs(texture2D(ps_s1, vUv + vec2(t.x, 0.0)).r);
    float T = abs(texture2D(ps_s1, vUv + vec2(0.0, t.y)).r);
    float B = abs(texture2D(ps_s1, vUv - vec2(0.0, t.y)).r);
    float C = texture2D(ps_s1, vUv).r;

    vec2 force = 0.5 * vec2(T - B, L - R);
    force /= (length(force) + 0.0001);
    force *= curlStrength * C;
    force.y *= -1.0;

    vec2 vel = texture2D(ps_s0, vUv).rg;
    vel += force * dt;
    vel = clamp(vel, vec2(-8.0), vec2(8.0)) * waterMask;
    gl_FragColor = vec4(vel, 0.0, 1.0);
}
"""

# --- Water 5: Navier-Stokes Divergence ---
WATER_DIVERGENCE_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform sampler2D ps_s0; // VelocityTex
uniform sampler2D ps_s1; // MaskTex
uniform vec4 ps_uniforms_vec4[1]; // (texelX, texelY, 0, 0)

varying vec2 vUv;

void main()
{
    vec2 t = ps_uniforms_vec4[0].xy;
    vec2 C = texture2D(ps_s0, vUv).rg;

    vec2 uvL = vUv - vec2(t.x, 0.0);
    vec2 uvR = vUv + vec2(t.x, 0.0);
    vec2 uvT = vUv + vec2(0.0, t.y);
    vec2 uvB = vUv - vec2(0.0, t.y);

    float L = texture2D(ps_s1, uvL).r < 0.1 ? -C.x : texture2D(ps_s0, uvL).r;
    float R = texture2D(ps_s1, uvR).r < 0.1 ? -C.x : texture2D(ps_s0, uvR).r;
    float T = texture2D(ps_s1, uvT).r < 0.1 ? -C.y : texture2D(ps_s0, uvT).g;
    float B = texture2D(ps_s1, uvB).r < 0.1 ? -C.y : texture2D(ps_s0, uvB).g;

    float div = 0.5 * (R - L + T - B);
    gl_FragColor = vec4(div, 0.0, 0.0, 1.0);
}
"""

# --- Water 6: Navier-Stokes Pressure Jacobi Iteration ---
WATER_PRESSURE_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform sampler2D ps_s0; // PressureTex
uniform sampler2D ps_s1; // DivergenceTex
uniform sampler2D ps_s2; // MaskTex
uniform vec4 ps_uniforms_vec4[1]; // (texelX, texelY, 0, 0)

varying vec2 vUv;

void main()
{
    vec2 t = ps_uniforms_vec4[0].xy;
    float pC = texture2D(ps_s0, vUv).r;
    vec2 uvL = vUv - vec2(t.x, 0.0);
    vec2 uvR = vUv + vec2(t.x, 0.0);
    vec2 uvT = vUv + vec2(0.0, t.y);
    vec2 uvB = vUv - vec2(0.0, t.y);

    // Pure Neumann boundary condition on shoreline walls
    float L = texture2D(ps_s2, uvL).r < 0.1 ? pC : texture2D(ps_s0, uvL).r;
    float R = texture2D(ps_s2, uvR).r < 0.1 ? pC : texture2D(ps_s0, uvR).r;
    float T = texture2D(ps_s2, uvT).r < 0.1 ? pC : texture2D(ps_s0, uvT).r;
    float B = texture2D(ps_s2, uvB).r < 0.1 ? pC : texture2D(ps_s0, uvB).r;

    float div = texture2D(ps_s1, vUv).r;
    float pressure = (L + R + B + T - div) * 0.25;
    gl_FragColor = vec4(pressure, 0.0, 0.0, 1.0);
}
"""

# --- Water 7: Navier-Stokes Gradient Subtract ---
WATER_GRADSUB_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform sampler2D ps_s0; // PressureTex
uniform sampler2D ps_s1; // VelocityTex
uniform sampler2D ps_s2; // MaskTex
uniform vec4 ps_uniforms_vec4[1]; // (texelX, texelY, 0, 0)

varying vec2 vUv;

void main()
{
    float waterMask = texture2D(ps_s2, vUv).r;
    if (waterMask < 0.05)
    {
        gl_FragColor = vec4(0.0);
        return;
    }

    vec2 t = ps_uniforms_vec4[0].xy;
    float pC = texture2D(ps_s0, vUv).r;
    vec2 uvL = vUv - vec2(t.x, 0.0);
    vec2 uvR = vUv + vec2(t.x, 0.0);
    vec2 uvT = vUv + vec2(0.0, t.y);
    vec2 uvB = vUv - vec2(0.0, t.y);

    float L = texture2D(ps_s2, uvL).r < 0.1 ? pC : texture2D(ps_s0, uvL).r;
    float R = texture2D(ps_s2, uvR).r < 0.1 ? pC : texture2D(ps_s0, uvR).r;
    float T = texture2D(ps_s2, uvT).r < 0.1 ? pC : texture2D(ps_s0, uvT).r;
    float B = texture2D(ps_s2, uvB).r < 0.1 ? pC : texture2D(ps_s0, uvB).r;

    vec2 vel = texture2D(ps_s1, vUv).rg;
    vel -= 0.5 * vec2(R - L, T - B);
    gl_FragColor = vec4(vel * waterMask, 0.0, 1.0);
}
"""

# --- Water 8: Heightfield Wave Equation Step (evanw/webgl-water, MIT) ---
WATER_HEIGHT_STEP_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform sampler2D ps_s0; // HeightTex (r=height, g=velocity, b=curvature, a=crestFoam)
uniform sampler2D ps_s1; // MaskTex   (r=waterMask, g=depth01, ba=riverFlow)
uniform sampler2D ps_s2; // VelocityTex (Navier-Stokes velocity)
uniform vec4 ps_uniforms_vec4[2];
// [0] = WaveParams:  (texelSize, waveSpeed, damping, dt)
// [1] = ShiftParams: (shiftU, shiftV, riverAdvect, unused)

varying vec2 vUv;

vec4 sampleHeight(vec2 uv, float centerH)
{
    float inBounds = step(0.002, uv.x) * step(uv.x, 0.998) * step(0.002, uv.y) * step(uv.y, 0.998);
    float m = texture2D(ps_s1, clamp(uv, vec2(0.002), vec2(0.998))).r;
    vec4 s = texture2D(ps_s0, clamp(uv, vec2(0.002), vec2(0.998))) * inBounds;
    // Reflect waves cleanly off shoreline banks (Neumann reflection)
    s.r = mix(centerH * 0.86, s.r, smoothstep(0.05, 0.25, m));
    return s;
}

void main()
{
    float t = ps_uniforms_vec4[0].x;
    float waveSpeed = ps_uniforms_vec4[0].y;
    float damping = ps_uniforms_vec4[0].z;
    float dt = ps_uniforms_vec4[0].w;
    vec2 shift = ps_uniforms_vec4[1].xy;

    vec4 mask = texture2D(ps_s1, vUv);
    float waterMask = mask.r;
    float softMask = smoothstep(0.01, 0.16, waterMask);
    if (softMask < 0.002)
    {
        gl_FragColor = vec4(0.0);
        return;
    }

    // Gentle advection along Navier-Stokes + river flow so ripples drift downstream
    vec2 fluidVel = texture2D(ps_s2, vUv).rg;
    vec2 riverFlow = (mask.ba * 2.0 - 1.0);
    vec2 advectUv = vUv + shift - (fluidVel * 0.45 + riverFlow * ps_uniforms_vec4[1].z) * t * dt * 6.0;
    float inside = step(0.004, advectUv.x) * step(advectUv.x, 0.996) * step(0.004, advectUv.y) * step(advectUv.y, 0.996);

    vec4 info = texture2D(ps_s0, clamp(advectUv, vec2(0.002), vec2(0.998))) * inside;
    float hC = info.r;
    float vC = info.g;

    float hL = sampleHeight(advectUv - vec2(t, 0.0), hC).r;
    float hR = sampleHeight(advectUv + vec2(t, 0.0), hC).r;
    float hD = sampleHeight(advectUv - vec2(0.0, t), hC).r;
    float hU = sampleHeight(advectUv + vec2(0.0, t), hC).r;

    float avg = (hL + hR + hD + hU) * 0.25;
    float laplacian = avg - hC;

    // Discrete 2D shallow water wave equation (evanw/webgl-water)
    vC += laplacian * waveSpeed;
    // Soft damping near window border to avoid artificial edge echo
    vec2 edgeDist = min(vUv, 1.0 - vUv);
    float borderFade = smoothstep(0.0, 0.08, min(edgeDist.x, edgeDist.y));
    vC *= mix(0.85, damping, borderFade);
    hC += vC;
    hC *= mix(0.88, 0.997, borderFade);
    hC = clamp(hC, -1.5, 1.5);
    vC = clamp(vC, -1.5, 1.5);

    // Dynamic crest foam decays over time and builds up on sharp wave peaks
    float crestFoam = max(info.a * 0.94, smoothstep(0.14, 0.42, abs(laplacian) * 4.0) * 0.7);

    gl_FragColor = vec4(hC, vC, clamp(-laplacian * 7.5, -1.2, 1.2), crestFoam) * waterMask;
}
"""

# --- Water 9: Realistic Optical 3D Water Surface (tuxalin/water-shader + clearwater, MIT) ---
WATER_SURFACE_VS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform vec4 vs_uniforms_vec4[6];
// [0..3] = ViewProj matrix
// [4]    = WaterAnim: (time, seasonWaterOffset, waveAmp, unused)
// [5]    = CameraPos: (cx, cy, cz, unused)
uniform vec4 posFixup;

attribute vec4 vs_v0; // Position (worldX, baseSurfaceY, worldZ, 1)
attribute vec4 vs_v1; // TexCoord0: (flowX, flowZ, shoreT, waterfall)
attribute vec4 vs_v2; // TexCoord1: (groundY, isFloodBand, isRiver, unused)

varying vec3 vWorldPos;
varying vec4 vClipPos;
varying vec4 vFlowShore;
varying vec4 vBedBand;

void main()
{
    float time = vs_uniforms_vec4[4].x;
    float seasonOffset = vs_uniforms_vec4[4].y;
    float waveAmp = vs_uniforms_vec4[4].z;

    // World-space swell (independent of per-mesh shoreT so river/pool junctions share exact height)
    float depthApprox = max(0.0, vs_v0.y + seasonOffset - vs_v2.x);
    float damp = smoothstep(0.0, 0.45, depthApprox);
    float swell = (sin(time * 2.0 + vs_v0.x * 0.48 + vs_v0.z * 0.36)
                 + cos(time * 1.55 - vs_v0.x * 0.32 + vs_v0.z * 0.58)) * waveAmp * damp;

    vec4 worldPos = vec4(vs_v0.x, vs_v0.y + seasonOffset + swell, vs_v0.z, 1.0);

    vec4 clip;
    clip.x = dot(worldPos, vs_uniforms_vec4[0]);
    clip.y = dot(worldPos, vs_uniforms_vec4[1]);
    clip.z = dot(worldPos, vs_uniforms_vec4[2]);
    clip.w = dot(worldPos, vs_uniforms_vec4[3]);

    vWorldPos = worldPos.xyz;
    vClipPos = clip;
    vFlowShore = vs_v1;
    vBedBand = vs_v2;

    gl_Position = clip;
    gl_Position.y = gl_Position.y * posFixup.y;
    gl_Position.xy += posFixup.zw * gl_Position.ww;
    gl_Position.z = gl_Position.z * 2.0 - gl_Position.w;
}
"""

WATER_SURFACE_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform sampler2D ps_s0; // SceneRefractionTex
uniform sampler2D ps_s1; // HeightTex (r=height, g=vel, b=curvature, a=crestFoam)
uniform sampler2D ps_s2; // DyeTex    (r=whiteFoam, g=sedimentMud, b=accentGlow)
uniform sampler2D ps_s3; // MaskTex   (r=waterMask, g=depth01, ba=riverFlow)

uniform vec4 ps_uniforms_vec4[9];
// [0] = SimWindow:   (originX, originZ, invWindowSize, heightTexel)
// [1] = TimeParams:  (time, refractionStrength, seasonFlood01, rainIntensity)
// [2] = CameraPos:   (cx, cy, cz, unused)
// [3] = LightDir:    (lx, ly, lz, nightFactor)
// [4] = SunColor:    (r, g, b, specularStrength)
// [5] = AmbientCol:  (r, g, b, unused)
// [6] = SkyHorizon:  (r, g, b, unused)
// [7] = SkyZenith:   (r, g, b, unused)
// [8] = FogParams:   (fogR, fogG, fogB, fogStart) -> wait, we need fogEnd too! Pack fogEnd into [5].w

varying vec3 vWorldPos;
varying vec4 vClipPos;
varying vec4 vFlowShore; // (flowX, flowZ, shoreT, waterfall)
varying vec4 vBedBand;   // (groundY, isFloodBand, isRiver, unused)

float hash21(vec2 p)
{
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p + 34.345);
    return fract(p.x * p.y);
}

float vnoise(vec2 p)
{
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm2(vec2 p)
{
    float v = 0.0;
    float a = 0.55;
    mat2 rot = mat2(0.80, -0.60, 0.60, 0.80);
    for (int i = 0; i < 3; i++)
    {
        v += a * vnoise(p);
        p = rot * p * 2.03 + vec2(11.3, 5.7);
        a *= 0.48;
    }
    return v;
}

// Smooth multi-directional capillary & wind waves (organic liquid sheen, zero axis-aligned grid artifacts)
vec2 smoothWaveGrad(vec2 p, vec2 flow, float time)
{
    vec2 q = p - flow * time * 1.05;
    vec2 g = vec2(0.0);

    vec2 d1 = vec2( 0.86,  0.51);
    vec2 d2 = vec2(-0.42,  0.91);
    vec2 d3 = vec2( 0.71, -0.70);
    vec2 d4 = vec2(-0.92, -0.39);
    vec2 d5 = vec2( 0.28,  0.96);
    vec2 d6 = vec2(-0.81,  0.59);

    g += d1 * (cos(dot(q, d1) * 1.55 + time * 1.55) * 0.22);
    g += d2 * (cos(dot(q, d2) * 2.45 - time * 1.85) * 0.16);
    g += d3 * (cos(dot(q, d3) * 3.90 + time * 2.45) * 0.11);
    g += d4 * (cos(dot(q, d4) * 5.80 - time * 2.95) * 0.075);
    g += d5 * (cos(dot(q, d5) * 8.40 + time * 3.50) * 0.055);
    g += d6 * (cos(dot(q, d6) * 11.5 - time * 4.10) * 0.040);

    float n1 = vnoise(q * 0.85 + vec2(time * 0.14, -time * 0.11));
    float n2 = vnoise(q * 1.75 - vec2(time * 0.21,  time * 0.16));
    g += vec2(n1 - 0.5, n2 - 0.5) * 0.22;
    return g;
}

// Smooth, natural optical caustics (gentle wave refraction patterns on the riverbed, zero wireframe ridges)
float softWaterCaustics(vec2 p, vec2 flow, float time)
{
    vec2 q = p * 0.65 - flow * time * 0.40;
    float w1 = sin(q.x * 1.75 + sin(q.y * 1.45 + time * 1.15) * 1.1) * 0.5 + 0.5;
    float w2 = sin(q.y * 1.95 + sin(q.x * 1.60 - time * 0.95) * 1.0) * 0.5 + 0.5;
    float w3 = sin((q.x * 0.85 + q.y * 1.25) * 1.65 + time * 1.35) * 0.5 + 0.5;
    float cell = w1 * w2;
    float c = mix(cell, w3, 0.32);
    return smoothstep(0.24, 0.82, c);
}

void main()
{
    vec2 simOrigin = ps_uniforms_vec4[0].xy;
    float invWin = ps_uniforms_vec4[0].z;
    float hTexel = ps_uniforms_vec4[0].w;

    float time = ps_uniforms_vec4[1].x;
    float refractStrength = ps_uniforms_vec4[1].y;
    float seasonFlood = ps_uniforms_vec4[1].z;
    float rainIntensity = ps_uniforms_vec4[1].w;

    vec3 camPos = ps_uniforms_vec4[2].xyz;
    vec3 lightDir = normalize(ps_uniforms_vec4[3].xyz);
    float nightFactor = ps_uniforms_vec4[3].w;
    vec3 sunCol = ps_uniforms_vec4[4].rgb;
    float specStrength = ps_uniforms_vec4[4].w;
    vec3 ambientCol = ps_uniforms_vec4[5].rgb;
    float fogEnd = ps_uniforms_vec4[5].w;
    vec3 skyHorizon = ps_uniforms_vec4[6].rgb;
    vec3 skyZenith = ps_uniforms_vec4[7].rgb;
    vec3 fogCol = ps_uniforms_vec4[8].rgb;
    float fogStart = ps_uniforms_vec4[8].w;

    vec2 meshFlowDir = vFlowShore.xy;
    float shoreT = vFlowShore.z;
    float waterfall = vFlowShore.w;
    float vertexGroundY = vBedBand.x;
    float isFloodBand = vBedBand.y;

    // 1. Sample sliding GPU fluid simulation window around player
    vec2 simUv = (vWorldPos.xz - simOrigin) * invWin + vec2(0.5);
    vec2 simEdge = min(simUv, 1.0 - simUv);
    float simBlend = smoothstep(0.0, 0.09, min(simEdge.x, simEdge.y));

    vec4 hSample = vec4(0.0);
    vec4 dyeSample = vec4(0.0);
    vec4 maskSample = vec4(1.0, 0.5, 0.5, 0.5);
    vec2 simGrad = vec2(0.0);

    if (simBlend > 0.001)
    {
        vec2 cUv = clamp(simUv, vec2(0.002), vec2(0.998));
        hSample = texture2D(ps_s1, cUv) * simBlend;
        dyeSample = texture2D(ps_s2, cUv) * simBlend;
        maskSample = texture2D(ps_s3, cUv);

        // Central difference heightfield normal gradient (evanw/webgl-water)
        float hL = texture2D(ps_s1, clamp(cUv - vec2(hTexel, 0.0), vec2(0.002), vec2(0.998))).r;
        float hR = texture2D(ps_s1, clamp(cUv + vec2(hTexel, 0.0), vec2(0.002), vec2(0.998))).r;
        float hD = texture2D(ps_s1, clamp(cUv - vec2(0.0, hTexel), vec2(0.002), vec2(0.998))).r;
        float hU = texture2D(ps_s1, clamp(cUv + vec2(0.0, hTexel), vec2(0.002), vec2(0.998))).r;
        simGrad = vec2(hR - hL, hU - hD) * simBlend;
    }

    // Use continuous world-space river flow from MaskTex inside the window blended smoothly with mesh flow
    vec2 maskFlow = maskSample.ba * 2.0 - 1.0;
    vec2 flowDir = mix(meshFlowDir, maskFlow, simBlend * 0.65);

    // 2. Millimeter-exact geometric depth above the 3D terrain triangle directly beneath this pixel,
    //    perturbed by multi-scale organic shoreline wobble so banks never read as straight grid lines.
    float geoDepth = vWorldPos.y - vertexGroundY;
    float macroShore = fbm2(vWorldPos.xz * 0.42 - flowDir * time * 0.22) - 0.5;
    float microShore = fbm2(vWorldPos.xz * 1.65 - flowDir * time * 0.55) - 0.5;
    float shoreTaper = smoothstep(0.55, 0.0, geoDepth);
    float shoreNoise = (macroShore * 0.22 + microShore * 0.085) * shoreTaper;
    float depth = geoDepth + shoreNoise;
    if (depth <= 0.0) discard;

    // Silky soft-edge shoreline contact with organic edge dissolution on dilated mesh boundaries.
    float edgeWobble = (fbm2(vWorldPos.xz * 0.55 + vec2(3.1, 7.4)) - 0.5) * 0.48
                     + (fbm2(vWorldPos.xz * 1.90 - flowDir * time * 0.25) - 0.5) * 0.22;
    float meshEdgeFade = smoothstep(0.05, 0.85, vBedBand.w + edgeWobble);
    float shoreAlpha = smoothstep(0.0, 0.20, depth) * meshEdgeFade;
    if (shoreAlpha < 0.005) discard;
    float calmNearShore = smoothstep(0.02, 0.38, geoDepth);

    // 3. Dynamic normal: smooth analytical capillary waves + GPU heightfield ripples/wakes (calmed near bank)
    vec2 samplePos = vWorldPos.xz + simGrad * 1.25;
    vec2 waveGrad = smoothWaveGrad(samplePos, flowDir, time);
    float waveAmp = (0.22 + rainIntensity * 0.09) * (0.16 + 0.84 * calmNearShore);
    vec2 totalGrad = waveGrad * waveAmp + simGrad * (2.05 * (0.25 + 0.75 * calmNearShore));
    vec3 normal = normalize(vec3(-totalGrad.x, 1.0, -totalGrad.y));

    vec3 viewVec = camPos - vWorldPos;
    float viewDist = length(viewVec);
    vec3 viewDir = viewVec / max(viewDist, 0.001);

    // 4. Screen-space refraction: zero distortion at the shoreline so dry banks/flowers/trunks NEVER bleed into water!
    vec2 ndc = vClipPos.xy / max(vClipPos.w, 0.0001);
    vec2 screenUv = vec2(ndc.x * 0.5 + 0.5, 0.5 - ndc.y * 0.5);
    float refractDepthMask = smoothstep(0.02, 0.45, geoDepth);
    vec2 refractOffset = normal.xz * (0.022 + length(simGrad) * 0.038) * refractDepthMask * refractStrength;
    vec2 refractedUv = clamp(screenUv + refractOffset, vec2(0.002), vec2(0.998));

    vec3 refractedScene = texture2D(ps_s0, refractedUv).rgb;

    // 5. Beer-Lambert Depth Absorption (Translucent crystal water with subtle emerald depth tint)
    vec3 shallowTint = mix(vec3(0.22, 0.58, 0.52), vec3(0.26, 0.48, 0.32), seasonFlood * 0.50);
    vec3 deepColor   = mix(vec3(0.10, 0.26, 0.24), vec3(0.12, 0.22, 0.14), seasonFlood * 0.50);
    vec3 absorption  = mix(vec3(0.45, 0.22, 0.18), vec3(0.55, 0.30, 0.28), seasonFlood * 0.45);

    vec3 transmittance = exp(-depth * absorption * 0.85);
    vec3 litDeep = deepColor * mix(ambientCol, sunCol, 0.42);

    // Parallax-projected caustics (WebGL Water optical lens style: soft sunlit focus dancing on the bed)
    vec2 bedWorldXZ = vWorldPos.xz - viewDir.xz * (clamp(geoDepth, 0.0, 1.6) / max(viewDir.y, 0.28));
    vec2 causticPos = bedWorldXZ + normal.xz * (0.22 * clamp(geoDepth, 0.0, 1.0));
    float causticAmbient = softWaterCaustics(causticPos, flowDir, time);
    // Dynamic interactive wave curvature from fluid sim (player ripples/splashes)
    float dynamicCaustic = clamp(hSample.b * 1.25, 0.0, 1.0);
    float causticMask = exp(-depth * 0.75) * smoothstep(0.04, 0.22, depth) * (1.0 - nightFactor * 0.75);
    // Subtle, warm sun-dappled concentration on the riverbed
    vec3 caustics = (sunCol * 0.40 + vec3(0.08, 0.12, 0.08)) * (causticAmbient * 0.45 + dynamicCaustic * 0.85) * causticMask;

    // Underwater color: refracted real riverbed + bed-projected caustics attenuated by Beer-Lambert transmittance
    vec3 underwater;
    if (refractStrength > 0.01)
    {
        vec3 tintedBed = refractedScene * mix(vec3(1.0), shallowTint * 1.35, smoothstep(0.04, 0.65, depth)) + caustics;
        underwater = mix(litDeep, tintedBed, transmittance);
    }
    else
    {
        underwater = mix(litDeep, shallowTint * mix(ambientCol, sunCol, 0.35) + caustics, transmittance);
    }

    // 6. Stirred Mud / Sediment Spreading (Navier-Stokes DyeTex.g)
    float sediment = clamp(dyeSample.g * 1.25, 0.0, 0.85) * smoothstep(0.04, 0.25, depth);
    vec3 mudPlumeCol = vec3(0.28, 0.21, 0.13) * mix(ambientCol, sunCol, 0.38);
    underwater = mix(underwater, mudPlumeCol, sediment * 0.70);

    // 7. Subsurface Scattering (SSS) through sunlit wave crests
    vec3 backLight = normalize(lightDir + normal * 0.50);
    float sssDot = pow(clamp(dot(viewDir, -backLight), 0.0, 1.0), 3.2);
    float crestHeight = clamp(hSample.r * 1.5 + length(waveGrad) * 0.35, 0.0, 1.0);
    vec3 sssCol = vec3(0.14, 0.46, 0.35) * sunCol * (sssDot * 0.34 + crestHeight * 0.13) * (1.0 - nightFactor * 0.75);
    underwater += sssCol * smoothstep(0.14, 0.80, depth);

    // 8. Schlick Fresnel Reflection + Crisp Sun/Moon Specular Glints (softened right at the waterline)
    float ndv = clamp(dot(normal, viewDir), 0.0, 1.0);
    float fresnel = (0.03 + 0.97 * pow(1.0 - ndv, 4.4)) * smoothstep(0.02, 0.26, depth);
    vec3 reflDir = reflect(-viewDir, normal);
    vec3 skyRefl = mix(skyHorizon, skyZenith, clamp(reflDir.y * 1.4, 0.0, 1.0));
    vec3 canopyTint = mix(vec3(0.08, 0.17, 0.10), vec3(0.03, 0.06, 0.05), nightFactor);
    vec3 envRefl = mix(canopyTint, skyRefl, 0.44 + 0.32 * clamp(reflDir.y, 0.0, 1.0));

    vec3 halfVec = normalize(lightDir + viewDir);
    float ndh = clamp(dot(normal, halfVec), 0.0, 1.0);
    float specTight = pow(ndh, 320.0) * 1.35;
    float specBroad = pow(ndh, 48.0) * 0.095;
    vec3 specular = (sunCol * 1.25) * (specTight + specBroad) * specStrength * smoothstep(0.02, 0.20, depth);

    vec3 col = mix(underwater, envRefl, clamp(fresnel * 0.66, 0.0, 0.74)) + specular;

    // 9. Delicate organic shoreline lapping foam + Navier-Stokes wake foam + rapids/waterfalls
    float foamNoise = fbm2(vWorldPos.xz * 2.35 - flowDir * time * 1.25);
    float lapWave = sin(time * 2.1 - depth * 22.0 + foamNoise * 4.2) * 0.5 + 0.5;
    float shoreBand = (1.0 - smoothstep(0.02, 0.20, depth)) * smoothstep(0.005, 0.045, depth);
    float shoreFoam = shoreBand * smoothstep(0.42, 0.78, foamNoise * 0.75 + lapWave * 0.35) * 0.38;
    float wakeFoam  = clamp(dyeSample.r * (0.36 + 0.32 * foamNoise) + hSample.a * 0.22, 0.0, 0.48) * shoreAlpha;
    vec2 fallsDir = length(flowDir) > 0.05 ? normalize(flowDir) : vec2(0.0, 1.0);
    vec2 fallsPerp = vec2(-fallsDir.y, fallsDir.x);
    vec2 fallsCoord = vec2(dot(vWorldPos.xz, fallsPerp) * 2.2, dot(vWorldPos.xz, fallsDir) * 0.95 - time * 3.4);
    vec2 fallsCoordFine = vec2(dot(vWorldPos.xz, fallsPerp) * 3.8, dot(vWorldPos.xz, fallsDir) * 1.45 - time * 5.2);
    float fallsPattern = 0.60 * fbm2(fallsCoord) + 0.40 * fbm2(fallsCoordFine);
    float fallsFoam = smoothstep(0.20, 0.85, waterfall) * (0.36 + 0.64 * fallsPattern);
    float totalFoam = clamp(shoreFoam + wakeFoam + fallsFoam, 0.0, 0.92);

    vec3 foamColor = vec3(0.84, 0.90, 0.86) * mix(ambientCol, sunCol, 0.50);
    col = mix(col, foamColor, totalFoam);

    // Subtle spirit/ripple glow channel (DyeTex.b)
    col += vec3(0.32, 0.78, 0.72) * clamp(dyeSample.b * 0.30, 0.0, 0.40) * shoreAlpha;

    // 10. View-depth fog (clip.w), the same linear fog BasicEffect uses on every other surface (R7-N2)
    float fogFactor = clamp((vClipPos.w - fogStart) / max(fogEnd - fogStart, 0.01), 0.0, 1.0);
    col = mix(col, fogCol, fogFactor);

    // Premultiplied alpha output for BlendState.AlphaBlend
    float finalAlpha;
    if (refractStrength > 0.01)
    {
        finalAlpha = clamp(shoreAlpha + shoreFoam * 0.5, 0.0, 1.0);
    }
    else
    {
        float opticalAlpha = clamp(1.0 - transmittance.r * 0.65 + fresnel * 0.42 + totalFoam * 0.60, 0.20, 0.96);
        finalAlpha = clamp(shoreAlpha * opticalAlpha + shoreFoam * 0.45, 0.0, 1.0);
    }

    gl_FragColor = vec4(col * finalAlpha, finalAlpha);
}
"""


def _pack_sim_shader(
    name: str,
    ps_code: str,
    vec4_names: list[str],
    tex_names: list[str],
) -> bytes:
    params: list[dict] = []
    cb_params: list[tuple[int, int]] = []
    for idx, pname in enumerate(vec4_names):
        params.append({"name": pname, "class": CLASS_VECTOR, "type": TYPE_SINGLE, "rows": 1, "cols": 4})
        cb_params.append((idx, idx * 16))
    samplers: list[dict] = []
    for slot, tname in enumerate(tex_names):
        p_idx = len(params)
        params.append({"name": tname, "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0})
        samplers.append({"name": f"ps_s{slot}", "tex_slot": slot, "smp_slot": slot, "param_index": p_idx})

    cbuffers = []
    ps_cb_ids = []
    if cb_params:
        cbuffers.append({"name": "ps_uniforms_vec4", "size": len(cb_params) * 16, "params": cb_params})
        ps_cb_ids = [0]

    shaders = [
        {
            "stage": 0, "file": f"{name}.fx", "entry": "MainPS", "code": ps_code,
            "samplers": samplers,
            "cbuffers": ps_cb_ids,
        },
        {
            "stage": 1, "file": f"{name}.fx", "entry": "SimQuadVS", "code": SIM_QUAD_VS,
            "cbuffers": [],
            "attrs": [
                {"name": "vs_v0", "usage": USAGE_POSITION, "index": 0, "location": 0},
                {"name": "vs_v1", "usage": USAGE_TEXCOORD, "index": 0, "location": 1},
            ],
        },
    ]
    return pack_mgfx(name, cbuffers, shaders, params, name, vs_index=1, ps_index=0)


def build_water_shaders(out_dir: Path) -> list[tuple[str, int]]:
    outputs: list[tuple[str, int]] = []

    sim_specs = [
        (
            "water_fluid_splat.mgfx", "WaterFluidSplat", WATER_SPLAT_PS,
            ["SimInfo", "SplatPos0", "SplatVal0", "SplatPos1", "SplatVal1",
             "SplatPos2", "SplatVal2", "SplatPos3", "SplatVal3", "ExtraParams"],
            ["TargetTex", "MaskTex"],
        ),
        (
            "water_fluid_advect.mgfx", "WaterFluidAdvect", WATER_ADVECT_PS,
            ["AdvectParams", "ShiftParams"],
            ["VelocityTex", "SourceTex", "MaskTex"],
        ),
        (
            "water_fluid_curl.mgfx", "WaterFluidCurl", WATER_CURL_PS,
            ["TexelParams"],
            ["VelocityTex"],
        ),
        (
            "water_fluid_vorticity.mgfx", "WaterFluidVorticity", WATER_VORTICITY_PS,
            ["VorticityParams"],
            ["VelocityTex", "CurlTex", "MaskTex"],
        ),
        (
            "water_fluid_divergence.mgfx", "WaterFluidDivergence", WATER_DIVERGENCE_PS,
            ["TexelParams"],
            ["VelocityTex", "MaskTex"],
        ),
        (
            "water_fluid_pressure.mgfx", "WaterFluidPressure", WATER_PRESSURE_PS,
            ["TexelParams"],
            ["PressureTex", "DivergenceTex", "MaskTex"],
        ),
        (
            "water_fluid_gradsub.mgfx", "WaterFluidGradSub", WATER_GRADSUB_PS,
            ["TexelParams"],
            ["PressureTex", "VelocityTex", "MaskTex"],
        ),
        (
            "water_height_step.mgfx", "WaterHeightStep", WATER_HEIGHT_STEP_PS,
            ["WaveParams", "ShiftParams"],
            ["HeightTex", "MaskTex", "VelocityTex"],
        ),
    ]

    for filename, tech, ps_code, vec_names, tex_names in sim_specs:
        blob = _pack_sim_shader(tech, ps_code, vec_names, tex_names)
        (out_dir / filename).write_bytes(blob)
        outputs.append((filename, len(blob)))

    # --- water_surface.mgfx ---
    surf_params = [
        {"name": "ViewProj",    "class": CLASS_MATRIX, "type": TYPE_SINGLE,    "rows": 4, "cols": 4}, # 0 (VS 0..63)
        {"name": "WaterAnim",   "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 1 (VS 64..79)
        {"name": "VsCameraPos", "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 2 (VS 80..95)
        {"name": "SimWindow",   "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 3 (PS 0)
        {"name": "TimeParams",  "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 4 (PS 16)
        {"name": "CameraPos",   "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 5 (PS 32)
        {"name": "LightDir",    "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 6 (PS 48)
        {"name": "SunColor",    "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 7 (PS 64)
        {"name": "AmbientCol",  "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 8 (PS 80)
        {"name": "SkyHorizon",  "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 9 (PS 96)
        {"name": "SkyZenith",   "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 10 (PS 112)
        {"name": "FogParams",   "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 11 (PS 128)
        {"name": "SceneRefractionTex", "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0}, # 12
        {"name": "HeightTex",          "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0}, # 13
        {"name": "DyeTex",             "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0}, # 14
        {"name": "MaskTex",            "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0}, # 15
    ]
    surf_cbuffers = [
        {"name": "vs_uniforms_vec4", "size": 96,  "params": [(0, 0), (1, 64), (2, 80)]},
        {"name": "ps_uniforms_vec4", "size": 144, "params": [(3, 0), (4, 16), (5, 32), (6, 48), (7, 64), (8, 80), (9, 96), (10, 112), (11, 128)]},
    ]
    surf_shaders = [
        {
            "stage": 0, "file": "WaterSurface.fx", "entry": "WaterPS", "code": WATER_SURFACE_PS,
            "samplers": [
                {"name": "ps_s0", "tex_slot": 0, "smp_slot": 0, "param_index": 12},
                {"name": "ps_s1", "tex_slot": 1, "smp_slot": 1, "param_index": 13},
                {"name": "ps_s2", "tex_slot": 2, "smp_slot": 2, "param_index": 14},
                {"name": "ps_s3", "tex_slot": 3, "smp_slot": 3, "param_index": 15},
            ],
            "cbuffers": [1],
        },
        {
            "stage": 1, "file": "WaterSurface.fx", "entry": "WaterVS", "code": WATER_SURFACE_VS,
            "cbuffers": [0],
            "attrs": [
                {"name": "vs_v0", "usage": USAGE_POSITION, "index": 0, "location": 0},
                {"name": "vs_v1", "usage": USAGE_TEXCOORD, "index": 0, "location": 1},
                {"name": "vs_v2", "usage": USAGE_TEXCOORD, "index": 1, "location": 2},
            ],
        },
    ]
    surf_bytes = pack_mgfx("WaterSurface", surf_cbuffers, surf_shaders, surf_params, "WaterSurface", vs_index=1, ps_index=0)
    (out_dir / "water_surface.mgfx").write_bytes(surf_bytes)
    outputs.append(("water_surface.mgfx", len(surf_bytes)))
    return outputs


# =====================================================================
# VEGETATION WIND (D42): per-vertex wind for tree bark and foliage.
#
# Replaces BasicEffect/AlphaTestEffect for canopy trees only, so the trunk
# stays planted while branches and leaves bend. The displacement is weighted
# by height above the fork and by distance from the trunk axis, which is what
# a whole-instance rotation cannot express.
# =====================================================================

USAGE_NORMAL = 3

VEG_WIND_VS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform vec4 vs_uniforms_vec4[12];
// [0..3]  = World matrix (columns; .w of 0/1/2 is the instance translation)
// [4..7]  = ViewProj matrix
// [8]     = Wind:      (dirX, dirZ, strength, time)
// [9]     = Sway:      (pivotY, crownHeight, crownRadius, lean)
// [10]    = Shape:     (flutter, swaySpeed, phasePerMetreX, phasePerMetreZ)  -- all from WindField (R7-11)
// [11]    = FogParams: (fogStart, fogEnd, unused, unused)
uniform vec4 posFixup;

attribute vec4 vs_v0; // Position
attribute vec4 vs_v1; // Normal (bark only; foliage vertices have none)
attribute vec4 vs_v2; // TexCoord0
attribute vec4 vs_v3; // Color (foliage only: the crown shading baked by ObjModelLoader)

varying vec3 vNormal;
varying vec2 vUv;
varying float vFog;
varying float vTranslucency;
varying vec3 vColor;

void main()
{
    vec4 wind  = vs_uniforms_vec4[8];
    vec4 sway  = vs_uniforms_vec4[9];
    vec4 shape = vs_uniforms_vec4[10];

    float pivotY = sway.x;
    float crownH = max(sway.y, 0.001);
    float crownR = max(sway.z, 0.001);
    float lean   = sway.w;

    float ox = vs_uniforms_vec4[0].w;
    float oz = vs_uniforms_vec4[2].w;

    vec3 p = vs_v0.xyz;

    // Organic progressive curvature: smoothstep gives elastic limb bend
    float h = clamp((p.y - pivotY) / crownH, 0.0, 1.0);
    float r = clamp(length(p.xz) / crownR, 0.0, 1.0);
    float branchWeight = smoothstep(0.0, 1.0, h) * (0.35 + 0.65 * r);

    // Multi-harmonic wind phase with spatial delay (elastic whip effect)
    float time = wind.w * shape.y;
    float treePhase = time + ox * shape.z + oz * shape.w;
    // Follow-through delay: tip reacts smoothly after the base
    float limbDelay = p.y * 0.20 + r * 0.35;
    float swayOsc = sin(treePhase - limbDelay) * 0.86 + sin(treePhase * 1.6 + 0.8) * 0.14;
    float bend = swayOsc * lean * wind.z;

    vec3 dir  = vec3(wind.x, 0.0, wind.y);
    vec3 side = vec3(-wind.y, 0.0, wind.x);

    // Primary branch curvature (arcs downward as it bends forward)
    vec3 branchOff = dir * (bend * branchWeight * crownH);
    branchOff.y -= abs(bend) * branchWeight * crownH * 0.14;

    // Fluid organic leaf ripple: smooth, gentle flutter with spatial frequency
    // Vertices at leaf tips flutter with independent local phase
    float leafPhase = time * 2.5 + p.x * 2.4 + p.y * 1.6 + p.z * 2.0;
    float flutterAmt = shape.x * wind.z * branchWeight;
    
    vec3 flutter = side * (sin(leafPhase) * flutterAmt * 0.75);
    flutter += dir * (cos(leafPhase * 1.2 + 0.6) * flutterAmt * 0.55);
    flutter.y += sin(leafPhase * 1.5 + p.x * 1.5) * flutterAmt * 0.35;

    // Cross-curl: soft twist around local normal
    vec3 leafCurl = cross(vs_v1.xyz, dir) * (sin(leafPhase * 1.8) * flutterAmt * 0.25);

    vec3 totalOff = branchOff + flutter + leafCurl;
    vec4 local = vec4(p + totalOff, 1.0);

    vec4 worldPos;
    worldPos.x = dot(local, vs_uniforms_vec4[0]);
    worldPos.y = dot(local, vs_uniforms_vec4[1]);
    worldPos.z = dot(local, vs_uniforms_vec4[2]);
    worldPos.w = dot(local, vs_uniforms_vec4[3]);

    vec4 n = vec4(vs_v1.xyz, 0.0);
    vNormal = vec3(dot(n, vs_uniforms_vec4[0]),
                   dot(n, vs_uniforms_vec4[1]),
                   dot(n, vs_uniforms_vec4[2]));
    vUv = vs_v2.xy;
    vColor = vs_v3.rgb;

    // Subsurface translucency factor based on leaf height and flutter
    vTranslucency = 0.25 + 0.45 * branchWeight;

    vec4 clip;
    clip.x = dot(worldPos, vs_uniforms_vec4[4]);
    clip.y = dot(worldPos, vs_uniforms_vec4[5]);
    clip.z = dot(worldPos, vs_uniforms_vec4[6]);
    clip.w = dot(worldPos, vs_uniforms_vec4[7]);

    // View-depth fog (clip.w), as BasicEffect/AlphaTestEffect fog everything else (R7-N2).
    vec4 fogParams = vs_uniforms_vec4[11];
    vFog = clamp((clip.w - fogParams.x) / max(fogParams.y - fogParams.x, 0.001), 0.0, 1.0);

    gl_Position = clip;
    gl_Position.y = gl_Position.y * posFixup.y;
    gl_Position.xy += posFixup.zw * gl_Position.ww;
    gl_Position.z = gl_Position.z * 2.0 - gl_Position.w;
}
"""

VEG_WIND_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform vec4 ps_uniforms_vec4[5];
// [0] = Diffuse: (r, g, b, alphaRef)
// [1] = Ambient: (r, g, b, lightingEnabled)
// [2] = Sun:     (r, g, b, unused)
// [3] = LightDir (x, y, z, unused) -- towards the light: Lambert = dot(N, LightDir)
// [4] = FogColor (r, g, b, unused)
uniform sampler2D ps_s0;
uniform sampler2D ps_s1;

varying vec3 vNormal;
varying vec2 vUv;
varying float vFog;
varying float vTranslucency;
varying vec3 vColor;

void main()
{
    vec4 tex = texture2D(ps_s0, vUv);

    // Alpha test discard for cutout foliage
    if (tex.a < ps_uniforms_vec4[0].w) discard;

    vec3 norm = normalize(vNormal);
    vec3 lightDir = normalize(ps_uniforms_vec4[3].xyz);
    float lightingOn = ps_uniforms_vec4[1].w;

    // Double-sided lighting with soft wrap
    float ndl = max(dot(norm, lightDir), 0.0);
    float backNdl = max(dot(-norm, lightDir), 0.0);

    // Subsurface transmission glow when backlit by tropical sun
    vec3 sunLight = ps_uniforms_vec4[2].rgb;
    vec3 ambient = ps_uniforms_vec4[1].rgb;
    vec3 transmissionGlow = sunLight * (backNdl * 0.42 * vTranslucency);

    vec3 lit = mix(
        vec3(1.0) + transmissionGlow,
        ambient + sunLight * ndl + transmissionGlow,
        lightingOn
    );

    // Foliage (lighting off) carries its baked crown shading in the vertex colour, as AlphaTestEffect draws it
    // (VertexColorEnabled); bark has no vertex colour and is lit per pixel instead.
    vec3 vertexTint = mix(vColor, vec3(1.0), lightingOn);
    vec3 rgb = ps_uniforms_vec4[0].rgb * lit * vertexTint * tex.rgb;
    rgb = mix(rgb, ps_uniforms_vec4[4].rgb, vFog);

    gl_FragColor = vec4(rgb, tex.a);
}
"""


def build_vegetation_shader(out_dir: Path) -> tuple[str, int]:
    params = [
        {"name": "World",         "class": CLASS_MATRIX, "type": TYPE_SINGLE,    "rows": 4, "cols": 4},
        {"name": "ViewProj",      "class": CLASS_MATRIX, "type": TYPE_SINGLE,    "rows": 4, "cols": 4},
        {"name": "Wind",          "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "Sway",          "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "Shape",         "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "FogParams",     "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "Diffuse",       "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "Ambient",       "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "Sun",           "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "LightDir",      "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "FogColor",      "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "Texture",       "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0},
    ]
    cbuffers = [
        {"name": "vs_uniforms_vec4", "size": 192,
         "params": [(0, 0), (1, 64), (2, 128), (3, 144), (4, 160), (5, 176)]},
        {"name": "ps_uniforms_vec4", "size": 80,
         "params": [(6, 0), (7, 16), (8, 32), (9, 48), (10, 64)]},
    ]
    shaders = [
        {
            "stage": 0, "file": "VegetationWind.fx", "entry": "VegWindPS", "code": VEG_WIND_PS,
            "samplers": [{"name": "ps_s0", "tex_slot": 0, "smp_slot": 0, "param_index": 11}],
            "cbuffers": [1],
        },
        {
            "stage": 1, "file": "VegetationWind.fx", "entry": "VegWindVS", "code": VEG_WIND_VS,
            "cbuffers": [0],
            "attrs": [
                {"name": "vs_v0", "usage": USAGE_POSITION, "index": 0, "location": 0},
                {"name": "vs_v1", "usage": USAGE_NORMAL,   "index": 0, "location": 1},
                {"name": "vs_v2", "usage": USAGE_TEXCOORD, "index": 0, "location": 2},
                {"name": "vs_v3", "usage": USAGE_COLOR,    "index": 0, "location": 3},
            ],
        },
    ]
    data = pack_mgfx("VegetationWind", cbuffers, shaders, params, "VegetationWind", vs_index=1, ps_index=0)
    (out_dir / "vegetation_wind.mgfx").write_bytes(data)
    return ("vegetation_wind.mgfx", len(data))


# =====================================================================
# TERRAIN SURFACE SHADER (Dual-scale anti-tiling stochastic rotation)
# =====================================================================

TERRAIN_SURFACE_VS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform vec4 vs_uniforms_vec4[10];
// [0..3] = World matrix
// [4..7] = ViewProj matrix
// [8]    = CameraPos (x, y, z, unused) -- view vector for the ground specular; fog is by view depth
// [9]    = FogParams (fogStart, fogEnd, unused, unused)
uniform vec4 posFixup;

attribute vec4 vs_v0; // Position
attribute vec4 vs_v1; // Normal
attribute vec4 vs_v2; // Color
attribute vec4 vs_v3; // TexCoord

varying vec3 vNormal;
varying vec4 vColor;
varying vec3 vWorldPos;
varying float vFog;
varying float vQuarryShare;
varying float vAshShare;
varying vec3 vToCamera;

void main()
{
    vec4 local = vec4(vs_v0.xyz, 1.0);

    vec4 worldPos;
    worldPos.x = dot(local, vs_uniforms_vec4[0]);
    worldPos.y = dot(local, vs_uniforms_vec4[1]);
    worldPos.z = dot(local, vs_uniforms_vec4[2]);
    worldPos.w = dot(local, vs_uniforms_vec4[3]);

    vWorldPos = worldPos.xyz;
    vToCamera = vs_uniforms_vec4[8].xyz - worldPos.xyz;

    vec4 n = vec4(vs_v1.xyz, 0.0);
    vNormal = vec3(dot(n, vs_uniforms_vec4[0]),
                   dot(n, vs_uniforms_vec4[1]),
                   dot(n, vs_uniforms_vec4[2]));

    vColor = vs_v2;
    vQuarryShare = vs_v3.x;
    vAshShare = vs_v3.y;

    vec4 clip;
    clip.x = dot(worldPos, vs_uniforms_vec4[4]);
    clip.y = dot(worldPos, vs_uniforms_vec4[5]);
    clip.z = dot(worldPos, vs_uniforms_vec4[6]);
    clip.w = dot(worldPos, vs_uniforms_vec4[7]);

    // View-depth fog (clip.w), as BasicEffect/AlphaTestEffect fog everything else (R7-N2).
    vFog = clamp((clip.w - vs_uniforms_vec4[9].x) / max(vs_uniforms_vec4[9].y - vs_uniforms_vec4[9].x, 0.001), 0.0, 1.0);

    gl_Position = clip;
    gl_Position.y = gl_Position.y * posFixup.y;
    gl_Position.xy += posFixup.zw * gl_Position.ww;
    gl_Position.z = gl_Position.z * 2.0 - gl_Position.w;
}
"""

TERRAIN_SURFACE_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform vec4 ps_uniforms_vec4[5];
// [0] = Ambient:  (r, g, b, lightingEnabled)
// [1] = Sun:      (r, g, b, unused)
// [2] = LightDir: (x, y, z, unused) -- towards the sun/moon: flat ground at noon has dot(N, LightDir) > 0 (R7-01)
// [3] = FogColor: (r, g, b, unused)
// [4] = PbrParams: (normalStrength, specularStrength, unused, unused) -- normalStrength 0 turns the maps off
uniform sampler2D ps_s0;
uniform sampler2D ps_s1;
uniform sampler2D ps_s2;
uniform sampler2D ps_s3; // forest floor: normal XY (OpenGL "nor_gl") in RG, roughness in B
uniform sampler2D ps_s4; // crater ash albedo

varying vec3 vNormal;
varying vec4 vColor;
varying vec3 vWorldPos;
varying float vFog;
varying float vQuarryShare;
varying float vAshShare;
varying vec3 vToCamera;

void main()
{
    // Dual-frequency stochastic rotated sampling (destroys repetition and pattern stamps):
    // Layer 1: base natural scale (~10.5 m)
    vec2 uv1 = vWorldPos.xz * 0.095;

    // Layer 2: rotated by 41 degrees (~17.5 m) with spatial offset
    vec2 rotPos = vec2(vWorldPos.x * 0.7547 - vWorldPos.z * 0.6561 + 19.3,
                       vWorldPos.x * 0.6561 + vWorldPos.z * 0.7547 + 37.1);
    vec2 uv2 = rotPos * 0.057;

    // Smooth organic blend across terrain
    float b = sin(vWorldPos.x * 0.11) * cos(vWorldPos.z * 0.087) * 0.5 + 0.5;
    b = smoothstep(0.28, 0.72, b);

    vec4 tex1 = texture2D(ps_s0, uv1);
    vec4 tex2 = texture2D(ps_s0, uv2);
    vec4 tex = mix(tex1, tex2, b);
    if (vColor.a > 0.001) {
        vec4 mud1 = texture2D(ps_s1, uv1);
        vec4 mud2 = texture2D(ps_s1, uv2);
        vec4 mudTex = mix(mud1, mud2, b);
        tex = mix(tex, mudTex, clamp(vColor.a, 0.0, 1.0));
    }
    vec4 quarry1 = texture2D(ps_s2, uv1);
    vec4 quarry2 = texture2D(ps_s2, uv2);
    vec4 quarryTex = mix(quarry1, quarry2, b);
    tex = mix(tex, quarryTex, clamp(vQuarryShare, 0.0, 1.0));
    if (vAshShare > 0.001) {
        vec4 ash1 = texture2D(ps_s4, uv1);
        vec4 ash2 = texture2D(ps_s4, uv2);
        vec4 ashTex = mix(ash1, ash2, b);
        tex = mix(tex, ashTex, clamp(vAshShare, 0.0, 1.0));
    }

    float lightingOn = ps_uniforms_vec4[0].w;
    float ndl = max(dot(normalize(vNormal), normalize(ps_uniforms_vec4[2].xyz)), 0.0);

    // Forest floor normal and roughness, on the same two layers as the colour. The branch is on a uniform only, so the
    // mip derivatives stay defined. Mud and quarry have no maps yet: the effect fades out with their share.
    float specular = 0.0;
    if (ps_uniforms_vec4[4].x > 0.0) {
        vec4 nr1 = texture2D(ps_s3, uv1);
        vec4 nr2 = texture2D(ps_s3, uv2);
        float forestShare = (1.0 - clamp(vColor.a, 0.0, 1.0)) * (1.0 - clamp(vQuarryShare, 0.0, 1.0)) * (1.0 - clamp(vAshShare, 0.0, 1.0));

        // Tangent space to world XZ: +x is +u, +y points to the top of the image (-v). Layer 2 is rotated by 41 degrees,
        // so its slopes are rotated back with the same basis as its UVs.
        vec2 n1 = nr1.rg * 2.0 - 1.0;
        vec2 n2 = nr2.rg * 2.0 - 1.0;
        vec2 slope1 = vec2(n1.x, -n1.y);
        vec2 slope2 = n2.x * vec2(0.7547, -0.6561) - n2.y * vec2(0.6561, 0.7547);
        vec2 slope = mix(slope1, slope2, b) * (ps_uniforms_vec4[4].x * forestShare);

        vec3 geometryNormal = normalize(vNormal);
        vec3 detailNormal = normalize(vec3(geometryNormal.x + slope.x, geometryNormal.y, geometryNormal.z + slope.y));
        vec3 lightDir = normalize(ps_uniforms_vec4[2].xyz);
        ndl = max(dot(detailNormal, lightDir), 0.0);

        float roughness = mix(nr1.b, nr2.b, b);
        vec3 halfway = normalize(lightDir + normalize(vToCamera));
        specular = pow(max(dot(detailNormal, halfway), 0.0), mix(48.0, 4.0, roughness))
                 * (1.0 - roughness) * ps_uniforms_vec4[4].y * forestShare * step(0.0001, ndl);
    }

    vec3 lit = mix(vec3(1.0), ps_uniforms_vec4[0].rgb + ps_uniforms_vec4[1].rgb * ndl, lightingOn);

    vec3 rgb = tex.rgb * vColor.rgb * lit + ps_uniforms_vec4[1].rgb * (specular * lightingOn);
    rgb = mix(rgb, ps_uniforms_vec4[3].rgb, vFog);

    gl_FragColor = vec4(rgb, 1.0);
}
"""


def build_terrain_shader(out_dir: Path) -> tuple[str, int]:
    params = [
        {"name": "World",         "class": CLASS_MATRIX, "type": TYPE_SINGLE,    "rows": 4, "cols": 4},
        {"name": "ViewProj",      "class": CLASS_MATRIX, "type": TYPE_SINGLE,    "rows": 4, "cols": 4},
        {"name": "CameraPos",     "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "FogParams",     "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "Ambient",       "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "Sun",           "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "LightDir",      "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "FogColor",      "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "Texture",       "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0},
        {"name": "MudTexture",    "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0},
        {"name": "QuarryTexture", "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0},
        {"name": "NormalRoughTexture", "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0},
        {"name": "PbrParams",     "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4},
        {"name": "AshTexture",    "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0},
    ]
    cbuffers = [
        {"name": "vs_uniforms_vec4", "size": 160,
         "params": [(0, 0), (1, 64), (2, 128), (3, 144)]},
        {"name": "ps_uniforms_vec4", "size": 80,
         "params": [(4, 0), (5, 16), (6, 32), (7, 48), (12, 64)]},
    ]
    shaders = [
        {
            "stage": 0, "file": "TerrainSurface.fx", "entry": "TerrainSurfacePS", "code": TERRAIN_SURFACE_PS,
            "samplers": [
                {"name": "ps_s0", "tex_slot": 0, "smp_slot": 0, "param_index": 8},
                {"name": "ps_s1", "tex_slot": 1, "smp_slot": 1, "param_index": 9},
                {"name": "ps_s2", "tex_slot": 2, "smp_slot": 2, "param_index": 10},
                {"name": "ps_s3", "tex_slot": 3, "smp_slot": 3, "param_index": 11},
                {"name": "ps_s4", "tex_slot": 4, "smp_slot": 4, "param_index": 13},
            ],
            "cbuffers": [1],
        },
        {
            "stage": 1, "file": "TerrainSurface.fx", "entry": "TerrainSurfaceVS", "code": TERRAIN_SURFACE_VS,
            "cbuffers": [0],
            "attrs": [
                {"name": "vs_v0", "usage": USAGE_POSITION, "index": 0, "location": 0},
                {"name": "vs_v1", "usage": USAGE_NORMAL,   "index": 0, "location": 1},
                {"name": "vs_v2", "usage": USAGE_COLOR,    "index": 0, "location": 2},
                {"name": "vs_v3", "usage": USAGE_TEXCOORD, "index": 0, "location": 3},
            ],
        },
    ]
    data = pack_mgfx("TerrainSurface", cbuffers, shaders, params, "TerrainSurface", vs_index=1, ps_index=0)
    (out_dir / "terrain_surface.mgfx").write_bytes(data)
    return ("terrain_surface.mgfx", len(data))



# =====================================================================
# SKILL VFX SURFACE SHADER (animated ground zones, beams, rings, meshes)
# =====================================================================

SKILL_VFX_SURFACE_VS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform vec4 vs_uniforms_vec4[4];
uniform vec4 posFixup;

attribute vec4 vs_v0; // Position
attribute vec4 vs_v1; // Color
attribute vec2 vs_v2; // TexCoord

varying vec4 vColor;
varying vec2 vUv;

void main()
{
    vec4 pos;
    pos.x = dot(vs_v0, vs_uniforms_vec4[0]);
    pos.y = dot(vs_v0, vs_uniforms_vec4[1]);
    pos.z = dot(vs_v0, vs_uniforms_vec4[2]);
    pos.w = dot(vs_v0, vs_uniforms_vec4[3]);

    gl_Position = pos;
    gl_Position.y = gl_Position.y * posFixup.y;
    gl_Position.xy += posFixup.zw * gl_Position.ww;
    gl_Position.z = gl_Position.z * 2.0 - gl_Position.w;

    vColor = vs_v1;
    vUv = vs_v2;
}
"""

SKILL_VFX_SURFACE_PS = """#ifdef GL_ES
precision highp float;
precision mediump int;
#endif

uniform sampler2D ps_s0; // MaskTex  (VFX atlas)
uniform sampler2D ps_s1; // NoiseTex (tileable noise: R=FBM, G=Voronoi cells, B=streaks)
uniform vec4 ps_uniforms_vec4[7];
// [0] = TimeParams:    (time, dissolve, edgeSoftness, glowBoost)
// [1] = ScrollParams:  (scrollU1, scrollV1, scrollU2, scrollV2)
// [2] = MaskUvRect:    (uMin, vMin, uSize, vSize)
// [3] = DistortParams: (distortStrength, noiseScale, rimWidth, additiveMode)
// [4] = ColorDark:     (r, g, b, opacity)
// [5] = ColorMid:      (r, g, b, cellularStrength)
// [6] = ColorHot:      (r, g, b, pulseSpeed)

varying vec4 vColor;
varying vec2 vUv;

void main()
{
    float time             = ps_uniforms_vec4[0].x;
    float dissolve         = ps_uniforms_vec4[0].y;
    float edgeSoftness     = ps_uniforms_vec4[0].z;
    float glowBoost        = ps_uniforms_vec4[0].w;

    vec4 scrollParams      = ps_uniforms_vec4[1];
    vec4 maskUvRect        = ps_uniforms_vec4[2];

    float distortStrength  = ps_uniforms_vec4[3].x;
    float noiseScale       = ps_uniforms_vec4[3].y;
    float rimWidth         = ps_uniforms_vec4[3].z;
    float additiveMode     = ps_uniforms_vec4[3].w;

    vec4 colorDark         = ps_uniforms_vec4[4];
    vec3 colorMid          = ps_uniforms_vec4[5].rgb;
    float cellularStrength = ps_uniforms_vec4[5].w;
    vec3 colorHot          = ps_uniforms_vec4[6].rgb;
    float pulseSpeed       = ps_uniforms_vec4[6].w;

    // Dual-layer scrolling tileable noise (fract defends against clamp samplers)
    vec2 noiseUv1 = fract(vUv * noiseScale + time * scrollParams.xy);
    vec2 noiseUv2 = fract(vUv * (noiseScale * 1.45) + time * scrollParams.zw + vec2(0.37, 0.61));
    vec4 n1 = texture2D(ps_s1, noiseUv1);
    vec4 n2 = texture2D(ps_s1, noiseUv2);

    // Organic UV distortion attenuated near cell edges to prevent atlas neighbor bleeding
    vec2 edgeDist = min(vUv, vec2(1.0) - vUv);
    float edgeAtten = smoothstep(0.0, 0.14, min(edgeDist.x, edgeDist.y));
    vec2 distortOffset = ((n1.rg - vec2(0.5)) + (n2.rg - vec2(0.5)) * 0.6) * distortStrength * edgeAtten;
    vec2 localUv = clamp(vUv + distortOffset, vec2(0.01), vec2(0.99));

    // Map cell-local UV into the VFX atlas sub-rect
    vec2 maskUv = maskUvRect.xy + clamp(localUv, vec2(0.005), vec2(0.995)) * maskUvRect.zw;
    vec4 maskSample = texture2D(ps_s0, maskUv);
    float maskVal = maskSample.r * maskSample.a;

    // Organic noise field and Voronoi cellular energy crests
    float organic = mix(n1.r, n2.g, 0.5);
    float cellRaw = clamp(n1.g * 0.65 + n2.g * 0.55, 0.0, 1.0);
    float cells = (cellRaw > 0.0001 ? pow(cellRaw, 1.8) : 0.0) * cellularStrength;

    // Organic dissolve / reveal shape and glowing active rim
    float field = maskVal * (0.72 + 0.38 * organic);
    float soft = max(0.02, edgeSoftness);
    float alphaShape = smoothstep(dissolve, dissolve + soft, field);

    float rimW = max(0.005, rimWidth);
    float rimMask = smoothstep(0.0, 0.005, rimWidth);
    float rimBand = smoothstep(dissolve - rimW * 0.35, dissolve + rimW * 0.45, field)
                  * (1.0 - smoothstep(dissolve + rimW * 0.45, dissolve + rimW * 1.45, field))
                  * rimMask;
    float edgeHighlight = smoothstep(0.08, 0.35, maskVal) * (1.0 - smoothstep(0.35, 0.72, maskVal));

    // Elemental color ramp + living pulse + hot emissive rim/cellular energy
    vec3 col = mix(colorDark.rgb, colorMid, clamp(maskVal * 0.85 + cells * 0.55, 0.0, 1.0));
    float pulse = 0.88 + 0.12 * sin(time * max(0.0, pulseSpeed) + organic * 6.28318);
    col += colorHot * ((rimBand * 1.15 + edgeHighlight * 0.45 + cells * 0.75) * glowBoost * pulse);
    col *= vColor.rgb;

    float finalAlpha = clamp(alphaShape * colorDark.a * vColor.a, 0.0, 1.0);
    if (finalAlpha < 0.008) discard;

    if (additiveMode > 0.5)
    {
        gl_FragColor = vec4(col, finalAlpha);
    }
    else
    {
        gl_FragColor = vec4(col * finalAlpha, finalAlpha);
    }
}
"""


def build_skill_vfx_shaders(out_dir: Path) -> list[tuple[str, int]]:
    vfx_params = [
        {"name": "WorldViewProj", "class": CLASS_MATRIX, "type": TYPE_SINGLE,    "rows": 4, "cols": 4}, # 0 (VS 0..63)
        {"name": "TimeParams",    "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 1 (PS 0)
        {"name": "ScrollParams",  "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 2 (PS 16)
        {"name": "MaskUvRect",    "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 3 (PS 32)
        {"name": "DistortParams", "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 4 (PS 48)
        {"name": "ColorDark",     "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 5 (PS 64)
        {"name": "ColorMid",      "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 6 (PS 80)
        {"name": "ColorHot",      "class": CLASS_VECTOR, "type": TYPE_SINGLE,    "rows": 1, "cols": 4}, # 7 (PS 96)
        {"name": "MaskTex",       "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0}, # 8 (ps_s0)
        {"name": "NoiseTex",      "class": CLASS_OBJECT, "type": TYPE_TEXTURE2D, "rows": 0, "cols": 0}, # 9 (ps_s1)
    ]
    vfx_cbuffers = [
        {"name": "vs_uniforms_vec4", "size": 64,  "params": [(0, 0)]},
        {"name": "ps_uniforms_vec4", "size": 112, "params": [(1, 0), (2, 16), (3, 32), (4, 48), (5, 64), (6, 80), (7, 96)]},
    ]
    vfx_shaders = [
        {
            "stage": 0, "file": "SkillVfxSurface.fx", "entry": "SkillVfxSurfacePS", "code": SKILL_VFX_SURFACE_PS,
            "samplers": [
                {"name": "ps_s0", "tex_slot": 0, "smp_slot": 0, "param_index": 8},
                {"name": "ps_s1", "tex_slot": 1, "smp_slot": 1, "param_index": 9},
            ],
            "cbuffers": [1],
        },
        {
            "stage": 1, "file": "SkillVfxSurface.fx", "entry": "SkillVfxSurfaceVS", "code": SKILL_VFX_SURFACE_VS,
            "cbuffers": [0],
            "attrs": [
                {"name": "vs_v0", "usage": USAGE_POSITION, "index": 0, "location": 0},
                {"name": "vs_v1", "usage": USAGE_COLOR,    "index": 0, "location": 1},
                {"name": "vs_v2", "usage": USAGE_TEXCOORD, "index": 0, "location": 2},
            ],
        },
    ]
    vfx_bytes = pack_mgfx("SkillVfxSurface", vfx_cbuffers, vfx_shaders, vfx_params, "SkillVfxSurface", vs_index=1, ps_index=0)
    (out_dir / "skill_vfx_surface.mgfx").write_bytes(vfx_bytes)
    return [("skill_vfx_surface.mgfx", len(vfx_bytes))]


if __name__ == "__main__":
    build_all()
