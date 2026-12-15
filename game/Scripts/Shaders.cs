using Godot;

namespace OpenCity.Game;

/// <summary>All materials in one place. "night" is a global shader uniform (0 day .. 1 night).</summary>
public static class Shaders
{
    private const string Noise = """
        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float vnoise(vec2 p) {
            vec2 i = floor(p); vec2 f = fract(p); vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
        }
        """;

    /// <summary>Axis-aligned planar mapping in world metres, plus a world-space normal-map tilt (meshes carry no tangents).</summary>
    private const string Surface = """
        void face_frame(vec3 n, vec3 p, out vec2 uv, out vec3 tu, out vec3 tv) {
            vec3 a = abs(n);
            if (a.y > 0.6) { uv = p.xz; tu = vec3(1.0, 0.0, 0.0); tv = vec3(0.0, 0.0, 1.0); }
            else if (a.x > a.z) { uv = vec2(-p.z * sign(n.x), -p.y); tu = vec3(0.0, 0.0, -sign(n.x)); tv = vec3(0.0, -1.0, 0.0); }
            else { uv = vec2(p.x * sign(n.z), -p.y); tu = vec3(sign(n.z), 0.0, 0.0); tv = vec3(0.0, -1.0, 0.0); }
        }
        vec3 tilt(vec3 n, vec3 tu, vec3 tv, vec3 nm, float strength) {
            vec3 t = nm * 2.0 - 1.0;
            t.y = -t.y;
            return normalize(tu * t.x * strength + tv * t.y * strength + n * t.z);
        }
        float luma(vec3 c) { return dot(c, vec3(0.299, 0.587, 0.114)); }
        """;

    public static readonly string Building = """
        shader_type spatial;
        render_mode diffuse_burley, specular_schlick_ggx;
        global uniform float night;
        uniform sampler2D plaster_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D plaster_n : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D bricks_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D bricks_n : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D concrete_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D concrete_n : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D steel_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D steel_n : filter_linear_mipmap_anisotropic, repeat_enable;
        varying vec3 wpos;
        varying vec3 wnrm;
        varying vec4 custom;
        varying vec3 lpos;
        varying vec3 scl;
        """ + Noise + Surface + """
        void vertex() {
            wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
            custom = INSTANCE_CUSTOM;
            lpos = VERTEX;
            scl = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
        }
        void fragment() {
            float style = custom.x;      // 0 plain, 1 house, 2 office grid, 3 factory band, 4 apartment
            float seed = custom.y;
            float dead = custom.z;       // abandoned
            float baseY = custom.w;      // ground height of the instance
            bool top = wnrm.y > 0.6;

            vec2 uv; vec3 tu; vec3 tv;
            face_frame(wnrm, wpos, uv, tu, tv);
            // surface: houses and flats get plaster or brick, offices and rooftops concrete, factories steel cladding
            float pick = hash(vec2(seed, 7.0));
            vec3 tex; vec3 nm; float brick = 0.0;
            if (top || style < 0.5 || (style > 1.5 && style < 2.5)) {
                tex = texture(concrete_c, uv / 4.0).rgb; nm = texture(concrete_n, uv / 4.0).rgb;
            } else if (style > 2.5 && style < 3.5) {
                tex = texture(steel_c, uv / 3.0).rgb; nm = texture(steel_n, uv / 3.0).rgb;
            } else if (pick < 0.45) {
                tex = texture(bricks_c, uv / 2.6).rgb; nm = texture(bricks_n, uv / 2.6).rgb; brick = 1.0;
            } else {
                tex = texture(plaster_c, uv / 3.0).rgb; nm = texture(plaster_n, uv / 3.0).rgb;
            }
            // keep the palette tint (clean, slightly saturated model paint); the photo adds only its relief
            vec3 tint = COLOR.rgb;
            vec3 base = tint * mix(1.0, luma(tex) * 1.75, 0.45);
            base = mix(base, tex * 1.12 * mix(vec3(1.0), tint * 1.25, 0.35), brick * 0.75);
            if (top) base = base * 0.5 + vec3(0.09);
            vec3 n = tilt(wnrm, tu, tv, nm, 0.55);
            float rough = 0.78;

            // bevelled edges: a thin bright rim where faces meet reads like a cut model kit
            vec3 m = lpos * scl;
            float edge;
            if (top) edge = min(scl.x * 0.5 - abs(m.x), scl.z * 0.5 - abs(m.z));
            else if (abs(wnrm.x) > abs(wnrm.z)) edge = min(scl.z * 0.5 - abs(lpos.z * scl.z), scl.y - m.y);
            else edge = min(scl.x * 0.5 - abs(lpos.x * scl.x), scl.y - m.y);
            float rim = 1.0 - smoothstep(0.0, 0.3, edge);

            if (!top && style > 0.5) {
                vec2 wuv = abs(wnrm.x) > 0.5 ? vec2(wpos.z, wpos.y - baseY) : vec2(wpos.x, wpos.y - baseY);
                vec2 size = style < 1.5 ? vec2(3.4, 3.0) : style < 2.5 ? vec2(2.2, 3.6) : style < 3.5 ? vec2(4.0, 9.0) : vec2(3.0, 3.1);
                vec2 cellc = vec2(wuv.x / size.x, (wuv.y - 0.9) / size.y);
                vec2 f = fract(cellc);
                vec2 id = floor(cellc);
                vec2 lo = style < 1.5 ? vec2(0.3, 0.3) : style < 2.5 ? vec2(0.08, 0.18) : style < 3.5 ? vec2(0.05, 0.62) : vec2(0.22, 0.25);
                vec2 hi = vec2(1.0) - (style < 3.5 && style > 2.5 ? vec2(0.05, 0.08) : lo);
                float above = step(0.0, wuv.y - 0.9);
                float win = step(lo.x, f.x) * step(f.x, hi.x) * step(lo.y, f.y) * step(f.y, hi.y) * above;
                // frame around each window, a sill below it, shade under the lintel (the glass sits recessed)
                vec2 fl = lo - vec2(0.045, 0.05);
                vec2 fh = hi + vec2(0.045, 0.04);
                float frame = step(fl.x, f.x) * step(f.x, fh.x) * step(fl.y, f.y) * step(f.y, fh.y) * above * (1.0 - win);
                float sill = step(lo.x - 0.07, f.x) * step(f.x, hi.x + 0.07) * step(lo.y - 0.09, f.y) * step(f.y, lo.y - 0.02) * above;
                float recess = win * smoothstep(hi.y - 0.22, hi.y, f.y);
                vec3 glass = style > 1.5 && style < 2.5 ? vec3(0.22, 0.34, 0.46) : vec3(0.13, 0.17, 0.23);
                glass += vec3(0.08, 0.1, 0.12) * smoothstep(0.2, 0.9, f.x + f.y * 0.4 - 0.3);
                base = mix(base, vec3(0.93, 0.92, 0.88), max(frame, sill) * 0.85);
                base = mix(base, glass * (1.0 - recess * 0.55), win);
                rough = mix(rough, 0.08, win);
                METALLIC = win * 0.3;
                float lit = step(style > 2.5 && style < 3.5 ? 0.2 : 0.5, hash(id * 1.37 + vec2(seed * 0.013, floor(wnrm.x * 2.0 + wnrm.z * 3.0))));
                vec3 warm = mix(vec3(1.0, 0.72, 0.42), vec3(0.85, 0.92, 1.0), step(0.75, hash(id + seed)));
                EMISSION = win * lit * night * (1.0 - dead) * warm * 2.4;
            }
            if (!top) base *= mix(0.6, 1.0, smoothstep(0.0, 3.5, wpos.y));   // contact shadow at the foot
            base += vec3(0.13) * rim * (1.0 - night * 0.8);
            ALBEDO = base * mix(1.0, 0.42, dead);
            ROUGHNESS = rough;
            NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
        }
        """;

    /// <summary>Vertex-coloured surfaces given a tiling photo texture for relief (roofs, roads, rooftop clutter).</summary>
    public static string Textured(float scale, float mixAmount, float normalStrength, bool keepBright = false) => TexturedCode(F(scale), F(mixAmount), F(normalStrength), keepBright);

    private static string F(float v) => v.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture);

    private static string TexturedCode(string scale, string mixAmount, string normalStrength, bool keepBright) => $$"""
        shader_type spatial;
        render_mode diffuse_burley;
        uniform sampler2D tex_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D tex_n : filter_linear_mipmap_anisotropic, repeat_enable;
        varying vec3 wpos;
        varying vec3 wnrm;
        """ + Surface + $$"""
        void vertex() {
            wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
        }
        void fragment() {
            vec2 uv; vec3 tu; vec3 tv;
            face_frame(wnrm, wpos, uv, tu, tv);
            vec3 t = texture(tex_c, uv / {{scale}}).rgb;
            vec3 c = COLOR.rgb;
            float k = {{mixAmount}};
            {{(keepBright ? "k *= 1.0 - smoothstep(0.55, 0.75, luma(c));" : "")}}
            ALBEDO = c * mix(1.0, luma(t) * 1.8, k);
            ROUGHNESS = 0.85;
            vec3 n = tilt(wnrm, tu, tv, texture(tex_n, uv / {{scale}}).rgb, {{normalStrength}});
            NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
        }
        """;

    public static Texture2D Tex(string name) => GD.Load<Texture2D>($"res://assets/tex/{name}.jpg");

    public static ShaderMaterial BuildingMaterial()
    {
        var m = Make(Building);
        foreach (var t in new[] { "plaster", "bricks", "concrete", "steel" })
        {
            m.SetShaderParameter(t + "_c", Tex(t + "_c"));
            m.SetShaderParameter(t + "_n", Tex(t + "_n"));
        }
        return m;
    }

    public static ShaderMaterial TexturedMaterial(string texture, float scale, float mixAmount, float normalStrength, bool keepBright = false)
    {
        var m = Make(Textured(scale, mixAmount, normalStrength, keepBright));
        m.SetShaderParameter("tex_c", Tex(texture + "_c"));
        m.SetShaderParameter("tex_n", Tex(texture + "_n"));
        return m;
    }

    public static readonly string Car = """
        shader_type spatial;
        global uniform float night;
        varying vec3 lpos;
        void vertex() { lpos = VERTEX; }
        void fragment() {
            ALBEDO = COLOR.rgb;
            ROUGHNESS = 0.3;
            METALLIC = 0.25;
            if (lpos.y > 1.06) { ALBEDO = mix(ALBEDO, vec3(0.06, 0.08, 0.1), 0.8); ROUGHNESS = 0.08; }
            float band = step(0.55, lpos.y) * step(lpos.y, 0.95) * step(0.45, abs(lpos.z));
            float front = step(2.05, lpos.x) * band;
            float rear = step(lpos.x, -2.05) * band;
            EMISSION = front * vec3(1.0, 0.95, 0.8) * (0.15 + night * 6.0) + rear * vec3(1.0, 0.08, 0.04) * (0.1 + night * 3.0);
        }
        """;

    public static readonly string Bus = """
        shader_type spatial;
        global uniform float night;
        varying vec3 lpos;
        void vertex() { lpos = VERTEX; }
        void fragment() {
            ALBEDO = COLOR.rgb;
            ROUGHNESS = 0.35;
            METALLIC = 0.1;
            // window band along the sides and across the windscreen, white roof
            float side = step(1.2, abs(lpos.z)) * step(abs(lpos.x), 5.2);
            float glass = step(1.55, lpos.y) * step(lpos.y, 2.65) * max(side * step(0.35, fract(lpos.x * 0.55)), step(5.45, lpos.x));
            if (glass > 0.5) { ALBEDO = mix(vec3(0.07, 0.1, 0.13), vec3(1.0, 0.9, 0.65), night * 0.55); ROUGHNESS = 0.08; EMISSION = vec3(1.0, 0.88, 0.6) * night * 0.9; }
            else if (lpos.y > 3.05) ALBEDO = vec3(0.93);
            float band = step(0.5, lpos.y) * step(lpos.y, 1.0) * step(0.6, abs(lpos.z));
            EMISSION += step(5.45, lpos.x) * band * vec3(1.0, 0.95, 0.8) * (0.15 + night * 6.0) + step(lpos.x, -5.45) * band * vec3(1.0, 0.08, 0.04) * (0.1 + night * 3.0);
        }
        """;

    public static readonly string Water = """
        shader_type spatial;
        varying vec3 wpos;
        void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
        void fragment() {
            vec2 p = wpos.xz;
            // a few wave trains at unrelated angles, so no grid shows through
            float a = sin(dot(p, vec2(0.21, 0.13)) + TIME * 0.6) + sin(dot(p, vec2(-0.09, 0.27)) - TIME * 0.45);
            float b = sin(dot(p, vec2(0.47, -0.38)) + TIME * 1.1) + sin(dot(p, vec2(0.33, 0.58)) - TIME * 0.9);
            ALBEDO = mix(vec3(0.07, 0.24, 0.33), vec3(0.12, 0.33, 0.41), 0.5 + 0.2 * a + 0.08 * b);
            ROUGHNESS = 0.22;
            METALLIC = 0.0;
            SPECULAR = 0.6;
            vec3 n = normalize(vec3(a * 0.025 + b * 0.02, 1.0, b * 0.025 - a * 0.02));
            NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
        }
        """;

    public static readonly string Ground = """
        shader_type spatial;
        render_mode diffuse_burley;
        uniform sampler2D grass_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        varying vec3 wpos;
        """ + Noise + """
        void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
        void fragment() {
            float n = vnoise(wpos.xz * 0.004) * 0.55 + vnoise(wpos.xz * 0.03) * 0.3 + vnoise(wpos.xz * 0.4) * 0.15;
            vec3 a = vec3(0.30, 0.45, 0.19);
            vec3 b = vec3(0.47, 0.57, 0.27);
            vec3 g = texture(grass_c, wpos.xz / 7.0).rgb;
            float l = dot(g, vec3(0.299, 0.587, 0.114));
            ALBEDO = mix(a, b, n) * mix(1.0, l * 2.4, 0.4);
            float inside = step(0.0, wpos.x) * step(wpos.x, 3840.0) * step(0.0, wpos.z) * step(wpos.z, 3840.0);
            ALBEDO *= mix(0.84, 1.0, inside);
            ROUGHNESS = 0.95;
        }
        """;

    /// <summary>Daytime sky from a CC0 panorama, warmed at dusk and faded to a night gradient.</summary>
    public static readonly string Sky = """
        shader_type sky;
        uniform sampler2D panorama : filter_linear;
        uniform vec3 tint = vec3(1.0);
        uniform float energy = 1.0;
        uniform float night_mix = 0.0;
        uniform vec3 night_top = vec3(0.02, 0.025, 0.06);
        uniform vec3 night_horizon = vec3(0.10, 0.08, 0.12);
        void sky() {
            vec3 day = min(texture(panorama, SKY_COORDS).rgb, vec3(6.0)) * tint * energy;
            float up = clamp(EYEDIR.y, 0.0, 1.0);
            vec3 nightc = mix(night_horizon, night_top, sqrt(up));
            if (EYEDIR.y < 0.0) day = mix(day, vec3(0.32, 0.36, 0.3) * tint * energy, clamp(-EYEDIR.y * 6.0, 0.0, 1.0));
            COLOR = mix(day, nightc, night_mix);
        }
        """;

    public static readonly string Lamp = """
        shader_type spatial;
        render_mode unshaded;
        global uniform float night;
        void fragment() {
            vec3 c = vec3(1.0, 0.82, 0.55);
            ALBEDO = mix(vec3(0.75), c * (1.0 + night * 5.0), night);
        }
        """;

    public static readonly string Billboard = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_test_disabled;
        uniform sampler2D tex : source_color, filter_linear;
        void vertex() {
            MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
            float d = length(MODELVIEW_MATRIX[3].xyz);
            MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(vec4(d * 0.02, 0, 0, 0), vec4(0, d * 0.02, 0, 0), vec4(0, 0, 1, 0), vec4(0, 0, 0, 1));
        }
        void fragment() {
            vec4 t = texture(tex, UV);
            ALBEDO = t.rgb;
            ALPHA = t.a;
        }
        """;

    public static readonly string LightPool = """
        shader_type spatial;
        render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;
        global uniform float night;
        uniform vec3 tint = vec3(1.0, 0.72, 0.42);
        uniform float strength = 0.28;
        void fragment() {
            float r = length(UV - vec2(0.5)) * 2.0;
            float a = 1.0 - smoothstep(0.0, 1.0, r);
            ALBEDO = tint * a * a * a * night * strength;
        }
        """;

    public static readonly string Beam = """
        shader_type spatial;
        render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;
        global uniform float night;
        void fragment() {
            float along = 1.0 - UV.x;            // bright at the car, fading ahead
            float spread = 1.0 - abs(UV.y - 0.5) * 2.0;
            float a = along * along * smoothstep(0.0, 0.6, spread) * smoothstep(0.0, 0.08, UV.x);
            ALBEDO = vec3(1.0, 0.93, 0.75) * a * night * 0.55;
        }
        """;

    public static ShaderMaterial Make(string code) => new() { Shader = new Shader { Code = code } };

    public static StandardMaterial3D VertexColor(float roughness = 0.9f, bool unshaded = false, bool transparent = false) => new()
    {
        VertexColorUseAsAlbedo = true,
        Roughness = roughness,
        ShadingMode = unshaded ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
        Transparency = transparent ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
    };
}
