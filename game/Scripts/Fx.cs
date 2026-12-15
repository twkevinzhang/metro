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
}
