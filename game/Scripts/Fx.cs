using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Shaders for effects drawn over the city: smoke, problem bubbles, selection.</summary>
public static class Fx
{
    /// <summary>A camera-facing puff that rises, drifts downwind, swells and fades. INSTANCE_CUSTOM: x = phase, y = seed.</summary>
    public const string Smoke = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
        global uniform float night;
        varying float age;
        varying float seed;
        void vertex() {
            seed = INSTANCE_CUSTOM.y;
            age = fract(INSTANCE_CUSTOM.x + TIME * (0.085 + seed * 0.02));
            float size = mix(5.0, 22.0, age);
            vec3 origin = MODEL_MATRIX[3].xyz + vec3(age * age * 26.0 + sin(TIME * 0.4 + seed * 20.0) * 2.0 * age, age * 46.0, age * 9.0);
            vec3 right = normalize(INV_VIEW_MATRIX[0].xyz);
            vec3 up = normalize(INV_VIEW_MATRIX[1].xyz);
            vec3 world = origin + (right * VERTEX.x + up * VERTEX.y) * size;
            POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
        }
        void fragment() {
            vec2 p = UV * 2.0 - 1.0;
            float r = length(p + 0.18 * vec2(sin(seed * 40.0 + age * 5.0), cos(seed * 23.0 + age * 4.0)));
            float puff = smoothstep(1.0, 0.25, r);
            float fade = smoothstep(0.0, 0.08, age) * (1.0 - age) * (1.0 - age);
            ALBEDO = mix(vec3(0.88, 0.87, 0.84), vec3(0.62, 0.62, 0.64), age) * mix(1.0, 0.22, night);
            ALPHA = puff * fade * 0.55;
        }
        """;

    /// <summary>A tongue of fire that stands upright and faces the camera. INSTANCE_CUSTOM: x = how high it burns (0..1), y = seed.</summary>
    public const string Flame = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
        global uniform float night;
        varying flat float seed;
        varying flat float burns;
        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float noise(vec2 p) {
            vec2 i = floor(p), f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
        }
        void vertex() {
            seed = INSTANCE_CUSTOM.y;
            burns = INSTANCE_CUSTOM.x;
            vec3 origin = MODEL_MATRIX[3].xyz;
            // towards the camera, so that the wall it comes out of does not cut it in half
            origin += normalize(INV_VIEW_MATRIX[3].xyz - origin) * 1.6;
            float tall = mix(2.4, 8.5, burns) * (0.8 + 0.4 * fract(seed * 7.3)) * step(0.01, burns);
            vec3 right = normalize(INV_VIEW_MATRIX[0].xyz);
            vec3 up = normalize(mix(vec3(0.0, 1.0, 0.0), INV_VIEW_MATRIX[1].xyz, 0.45));
            vec3 world = origin + (right * VERTEX.x * 0.72 + up * (VERTEX.y + 0.36)) * tall;
            POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
        }
        void fragment() {
            float h = 1.0 - UV.y;
            float t = TIME * 1.7 + seed * 50.0;
            float n = noise(vec2(UV.x * 3.2 + seed * 31.0, UV.y * 2.6 + t)) * 0.65 + noise(vec2(UV.x * 7.0 + seed * 17.0, UV.y * 5.5 + t * 1.9)) * 0.35;
            // the tip is blown about, the foot stays where it is
            float x = (UV.x - 0.5) * 2.0 + (noise(vec2(seed * 9.0, UV.y * 1.8 + t * 0.8)) - 0.5) * 1.1 * h;
            // round at the foot, widest a quarter up, a ragged tip
            float edge = 0.82 * smoothstep(-0.12, 0.24, h) * pow(1.0 - h, 0.75);
            float heat = clamp((edge - abs(x)) * 1.7 + (n - 0.55) * (0.7 + 1.1 * h), 0.0, 1.0) * smoothstep(0.0, 0.1, h);
            ALBEDO = mix(mix(vec3(0.8, 0.07, 0.01), vec3(1.0, 0.34, 0.02), smoothstep(0.05, 0.4, heat)), vec3(1.0, 0.8, 0.28), smoothstep(0.5, 1.0, heat)) * mix(1.2, 0.8, night);
            ALPHA = smoothstep(0.04, 0.3, heat) * 0.95;
        }
        """;

    /// <summary>Smoke of a burning house, thick and dark. INSTANCE_CUSTOM: x = phase, y = seed, z = how hard it burns (0..1), w = how far it has been put out (0..1).</summary>
    public const string FireSmoke = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
        global uniform float night;
        varying float age;
        varying flat vec3 how;
        void vertex() {
            how = INSTANCE_CUSTOM.yzw;
            age = fract(INSTANCE_CUSTOM.x + TIME * (0.075 + how.x * 0.02));
            float size = mix(7.0, 34.0, age) * mix(0.55, 1.0, how.y);
            vec3 origin = MODEL_MATRIX[3].xyz + vec3(age * age * 30.0 + sin(TIME * 0.5 + how.x * 20.0 + age * 5.0) * 3.0 * age, 1.5 + age * mix(34.0, 74.0, how.y), age * 10.0);
            origin += normalize(INV_VIEW_MATRIX[3].xyz - origin) * 2.0;
            vec3 right = normalize(INV_VIEW_MATRIX[0].xyz);
            vec3 up = normalize(INV_VIEW_MATRIX[1].xyz);
            POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(origin + (right * VERTEX.x + up * VERTEX.y) * size, 1.0);
        }
        void fragment() {
            vec2 p = UV * 2.0 - 1.0;
            float r = length(p + 0.2 * vec2(sin(how.x * 40.0 + age * 5.0 + p.y * 3.0), cos(how.x * 23.0 + age * 4.0 + p.x * 3.0)));
            float fade = smoothstep(0.0, 0.05, age) * (1.0 - age * age);
            vec3 soot = mix(vec3(0.045, 0.04, 0.04), vec3(0.2, 0.195, 0.195), age);
            vec3 steam = mix(vec3(0.86, 0.87, 0.88), vec3(0.7, 0.71, 0.73), age);
            vec3 lit = mix(soot, steam, how.z) * mix(1.0, 0.3, night);
            // lit from below by the fire
            ALBEDO = lit + vec3(0.75, 0.24, 0.04) * (1.0 - how.z) * how.y * pow(1.0 - age, 7.0) * mix(0.1, 0.7, night);
            ALPHA = smoothstep(1.0, 0.35, r) * fade * mix(0.88, 0.5, how.z) * smoothstep(0.0, 0.2, how.y);
        }
        """;

    /// <summary>See-through tinted solid for placement previews: shaded just enough to read the shape.</summary>
    public const string Ghost = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_prepass_alpha, shadows_disabled;
        uniform vec3 tint = vec3(0.55, 0.85, 1.0);
        void fragment() {
            vec3 n = normalize(NORMAL);
            float light = 0.5 + 0.5 * clamp(dot(n, normalize(vec3(0.35, 0.8, 0.5))), 0.0, 1.0);
            float rim = pow(1.0 - clamp(n.z, 0.0, 1.0), 2.5);
            ALBEDO = tint * light + vec3(0.3) * rim;
            ALPHA = 0.6;
        }
        """;

    /// <summary>Flat disc showing how far a school or park reaches. A 2x2 plane scaled to the radius.</summary>
    public const string Reach = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
        uniform vec3 tint = vec3(0.55, 0.85, 1.0);
        uniform float radius_m = 100.0;
        void fragment() {
            float r = length(UV * 2.0 - 1.0);
            if (r > 1.0) discard;
            ALBEDO = tint;
            // the land inside is coloured by the surfaces themselves (see Shaders.Clay); this is the rim
            ALPHA = 0.95 * smoothstep(radius_m - 4.0, radius_m - 3.0, r * radius_m);
        }
        """;

    /// <summary>A column of people: its colour at full strength, sides a little darker than the top so it keeps its shape.</summary>
    public const string Column = """
        shader_type spatial;
        render_mode unshaded, shadows_disabled;
        varying vec3 up;
        void vertex() { up = NORMAL; }
        void fragment() { ALBEDO = COLOR.rgb * (up.y > 0.5 ? 1.0 : 0.72 + 0.2 * abs(up.x)); }
        """;

    /// <summary>
    /// The part of a column hidden by the walls of its own building, laid over them thinly: the building keeps its look and
    /// the column can be followed down to the ground. Other buildings in front hide it as usual. COLOR.a: lot size in cells / 8.
    /// </summary>
    public static readonly string ColumnInside = $$"""
        shader_type spatial;
        render_mode unshaded, shadows_disabled, depth_test_disabled, depth_draw_never;
        uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
        varying vec3 up;
        varying flat vec3 lot;
        void vertex() {
            up = NORMAL;
            lot = vec3(MODEL_MATRIX[3].xz, COLOR.a * {{(8 * Grid.CellMeters / 2).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}});
        }
        void fragment() {
            vec4 seen = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_tex, SCREEN_UV).r, 1.0);
            seen.xyz /= seen.w;
            vec2 off = abs((INV_VIEW_MATRIX * vec4(seen.xyz, 1.0)).xz - lot.xy);
            if (seen.z < VERTEX.z + 0.05 || max(off.x, off.y) > lot.z) discard;
            ALBEDO = COLOR.rgb * (up.y > 0.5 ? 1.0 : 0.72 + 0.2 * abs(up.x));
            ALPHA = 0.72;
        }
        """;

    /// <summary>Glowing frame around the selected lot. A 1x1 plane scaled to the lot; size_m = its size in metres.</summary>
    public const string Frame = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, cull_disabled, shadows_disabled;
        uniform vec2 size_m = vec2(24.0);
        void fragment() {
            vec2 d = min(UV, 1.0 - UV) * size_m;
            float e = min(d.x, d.y);
            float pulse = 0.75 + 0.25 * sin(TIME * 4.0);
            ALBEDO = vec3(0.45, 0.9, 1.0);
            ALPHA = (1.0 - smoothstep(0.7, 1.3, e)) * pulse + 0.1;
        }
        """;

    /// <summary>
    /// Speech bubble of a fixed size on screen, its tail on the anchor point, drawn over everything.
    /// INSTANCE_CUSTOM: x = scale, y = bob phase, z = sideways shift in bubble widths.
    /// </summary>
    public const string Bubble = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_test_disabled, shadows_disabled;
        uniform sampler2D tex : source_color, filter_linear_mipmap;
        uniform float px = 40.0;
        global uniform float night;
        void vertex() {
            vec4 clip = PROJECTION_MATRIX * VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz, 1.0);
            float bob = sin(TIME * 2.4 + INSTANCE_CUSTOM.y * 6.283) * 0.05;
            vec2 quad = vec2(VERTEX.x + INSTANCE_CUSTOM.z, VERTEX.y + 0.5 + bob) * INSTANCE_CUSTOM.x;
            // clip space runs downward here
            clip.xy += vec2(quad.x, -quad.y) * px * 2.0 / VIEWPORT_SIZE * clip.w;
            POSITION = clip;
        }
        void fragment() {
            vec4 t = texture(tex, UV);
            ALBEDO = t.rgb * mix(1.0, 0.62, night);
            ALPHA = t.a;
        }
        """;
}
