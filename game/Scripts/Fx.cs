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
