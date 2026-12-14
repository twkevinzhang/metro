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

    public static readonly string Building = """
        shader_type spatial;
        render_mode diffuse_burley, specular_schlick_ggx;
        global uniform float night;
        varying vec3 wpos;
        varying vec3 wnrm;
        varying vec4 custom;
        """ + Noise + """
        void vertex() {
            wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
            custom = INSTANCE_CUSTOM;
        }
        void fragment() {
            vec3 base = COLOR.rgb;
            float style = custom.x;      // 0 plain, 1 house, 2 office grid, 3 factory band, 4 apartment
            float seed = custom.y;
            float dead = custom.z;       // abandoned
            float baseY = custom.w;      // ground height of the instance
            ROUGHNESS = 0.82;
            ALBEDO = base;
            if (wnrm.y > 0.6) {
                ALBEDO = base * 0.55 + vec3(0.22);
            } else if (style > 0.5) {
                vec2 uv = abs(wnrm.x) > 0.5 ? vec2(wpos.z, wpos.y - baseY) : vec2(wpos.x, wpos.y - baseY);
                vec2 size = style < 1.5 ? vec2(3.4, 3.0) : style < 2.5 ? vec2(2.2, 3.6) : style < 3.5 ? vec2(4.0, 9.0) : vec2(3.0, 3.1);
                vec2 cellc = vec2(uv.x / size.x, (uv.y - 0.9) / size.y);
                vec2 f = fract(cellc);
                vec2 id = floor(cellc);
                vec2 lo = style < 1.5 ? vec2(0.3, 0.3) : style < 2.5 ? vec2(0.08, 0.18) : style < 3.5 ? vec2(0.05, 0.62) : vec2(0.22, 0.25);
                vec2 hi = vec2(1.0) - (style < 3.5 && style > 2.5 ? vec2(0.05, 0.08) : lo);
                float win = step(lo.x, f.x) * step(f.x, hi.x) * step(lo.y, f.y) * step(f.y, hi.y) * step(0.0, uv.y - 0.9);
                vec3 glass = style > 1.5 && style < 2.5 ? vec3(0.20, 0.30, 0.40) : vec3(0.12, 0.15, 0.20);
                ALBEDO = mix(ALBEDO, glass, win * 0.9);
                ROUGHNESS = mix(0.82, 0.12, win);
                METALLIC = win * 0.25;
                float lit = step(style > 2.5 && style < 3.5 ? 0.2 : 0.5, hash(id * 1.37 + vec2(seed * 0.013, floor(wnrm.x * 2.0 + wnrm.z * 3.0))));
                vec3 warm = mix(vec3(1.0, 0.72, 0.42), vec3(0.85, 0.92, 1.0), step(0.75, hash(id + seed)));
                EMISSION = win * lit * night * (1.0 - dead) * warm * 2.4;
            }
            ALBEDO *= mix(1.0, 0.42, dead);
        }
        """;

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

    public static readonly string Ground = """
        shader_type spatial;
        render_mode diffuse_burley;
        varying vec3 wpos;
        """ + Noise + """
        void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
        void fragment() {
            float n = vnoise(wpos.xz * 0.004) * 0.55 + vnoise(wpos.xz * 0.03) * 0.3 + vnoise(wpos.xz * 0.4) * 0.15;
            vec3 a = vec3(0.26, 0.40, 0.17);
            vec3 b = vec3(0.42, 0.52, 0.24);
            ALBEDO = mix(a, b, n);
            float inside = step(0.0, wpos.x) * step(wpos.x, 3840.0) * step(0.0, wpos.z) * step(wpos.z, 3840.0);
            ALBEDO *= mix(0.82, 1.0, inside);
            ROUGHNESS = 0.95;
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
