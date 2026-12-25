using Godot;

namespace OpenCity.Game;

/// <summary>
/// One material for every hand-placed model. The vertex colour carries the paint in RGB and the kind of surface in alpha
/// (see the constants), so a whole model is a single surface: painted panels, brick, glass that lights up at night, lamps, water…
/// Everything is mapped in the model's own space, so a rotated copy looks the same.
/// </summary>
public static class ModelShaders
{
    public const int Paint = 0, Concrete = 1, Metal = 2, Brick = 3, Roof = 4, Asphalt = 5, Grass = 6, Glass = 7, Lamp = 8,
        Beacon = 9, Water = 10, Leaf = 11, Gloss = 12, Curtain = 13, Dirt = 14, Sign = 15;

    /// <summary>Alpha that encodes a surface kind.</summary>
    public static float Alpha(int kind) => kind / 20f;

    public static readonly string Kit = """
        shader_type spatial;
        render_mode diffuse_burley, specular_schlick_ggx;
        global uniform float night;
        uniform sampler2D concrete_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D concrete_n : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D steel_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D steel_n : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D bricks_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D bricks_n : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D roof_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D roof_n : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D asphalt_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D grass_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        varying vec3 lpos;
        varying vec3 lnrm;
        varying mat3 nmat;
        varying flat vec2 place;
        // 1: open round the clock
        uniform float all_night = 0.0;
        """ + Shaders.LightsOut + """
        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float vnoise(vec2 p) {
            vec2 i = floor(p); vec2 f = fract(p); vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
        }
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
        void vertex() {
            lpos = VERTEX;
            lnrm = NORMAL;
            nmat = mat3(VIEW_MATRIX) * mat3(MODEL_MATRIX);
            place = floor(MODEL_MATRIX[3].xz);
        }
        void fragment() {
            int kind = int(floor(COLOR.a * 20.0 + 0.5));
            vec3 ln = normalize(lnrm);
            bool top = ln.y > 0.6;
            vec2 uv; vec3 tu; vec3 tv;
            face_frame(ln, lpos, uv, tu, tv);
            vec3 c = COLOR.rgb;
            vec3 base = c;
            vec3 n = ln;
            float rough = 0.8;
            float metal = 0.0;
            vec3 emit = vec3(0.0);
            bool foot = !top;
            vec3 conc = texture(concrete_c, uv / 4.0).rgb;
            vec3 concn = texture(concrete_n, uv / 4.0).rgb;
            vec3 steel = texture(steel_c, uv / 3.0).rgb;
            vec3 steeln = texture(steel_n, uv / 3.0).rgb;
            vec3 brick = texture(bricks_c, uv / 2.6).rgb;
            vec3 brickn = texture(bricks_n, uv / 2.6).rgb;
            vec3 rooft = texture(roof_c, uv / 3.0).rgb;
            vec3 roofn = texture(roof_n, uv / 3.0).rgb;
            vec3 asph = texture(asphalt_c, uv / 5.0).rgb;
            vec3 grs = texture(grass_c, uv / 7.0).rgb;
            if (kind == 0) {            // painted panel: paint keeps its colour, a little relief
                base = c * mix(1.0, luma(conc) * 1.75, 0.22);
                n = tilt(ln, tu, tv, concn, 0.25);
                rough = 0.7;
            } else if (kind == 1) {     // concrete
                base = c * mix(1.0, luma(conc) * 1.75, 0.5);
                n = tilt(ln, tu, tv, concn, 0.6);
                rough = 0.88;
            } else if (kind == 2) {     // steel cladding
                base = c * mix(1.0, luma(steel) * 1.75, 0.4);
                n = tilt(ln, tu, tv, steeln, 0.6);
                rough = 0.5; metal = 0.15;
            } else if (kind == 3) {     // brick
                base = mix(c * mix(1.0, luma(brick) * 1.75, 0.45), brick * 1.12 * mix(vec3(1.0), c * 1.25, 0.4), 0.55);
                n = tilt(ln, tu, tv, brickn, 0.7);
                rough = 0.85;
            } else if (kind == 4) {     // roofing
                base = c * mix(1.0, luma(rooft) * 1.8, 0.45);
                n = tilt(ln, tu, tv, roofn, 0.6);
                rough = 0.75;
            } else if (kind == 5) {     // asphalt
                base = c * mix(1.0, luma(asph) * 1.8, 0.5);
                rough = 0.92;
            } else if (kind == 6) {     // lawn
                base = c * mix(1.0, luma(grs) * 2.4, 0.4) * (0.9 + 0.2 * vnoise(lpos.xz * 0.18));
                rough = 0.95;
            } else if (kind == 7) {     // window pane: r = chance to be lit, g = warm or cool light
                float lit = step(0.45, c.r) * max(all_night, work_lit(hash(vec2(floor(c.g * 200.0 + 0.5), 0.0) + place)));
                vec3 warm = mix(vec3(1.0, 0.74, 0.42), vec3(0.82, 0.92, 1.0), step(0.8, c.g));
                base = vec3(0.09, 0.14, 0.21) + vec3(0.12, 0.16, 0.2) * smoothstep(0.0, 1.0, fract(lpos.y * 0.37 + uv.x * 0.21));
                base = mix(base, warm * 0.6, lit * night * 0.6);
                emit = lit * night * warm * 1.5;
                rough = 0.08; metal = 0.3; foot = false;
            } else if (kind == 8) {     // lamp: glows after dark
                base = mix(c * 0.85 + vec3(0.1), c, night);
                emit = c * (0.1 + night * 4.5);
                rough = 0.3; foot = false;
            } else if (kind == 9) {     // warning beacon: blinks after dark
                float pulse = 0.5 + 0.5 * sin(TIME * 3.0 + lpos.y * 0.2);
                base = c * 0.7;
                emit = c * night * (1.2 + 4.0 * pulse);
                rough = 0.3; foot = false;
            } else if (kind == 10) {    // water
                vec2 p = lpos.xz;
                float a = sin(dot(p, vec2(0.61, 0.33)) + TIME * 0.7) + sin(dot(p, vec2(-0.29, 0.77)) - TIME * 0.5);
                float b = sin(dot(p, vec2(1.37, -1.08)) + TIME * 1.2) + sin(dot(p, vec2(0.93, 1.58)) - TIME * 1.0);
                base = c * (0.9 + 0.1 * a + 0.05 * b);
                if (top) n = normalize(vec3(a * 0.03 + b * 0.025, 1.0, b * 0.03 - a * 0.025));
                rough = 0.12; foot = false;
                SPECULAR = 0.7;
            } else if (kind == 11) {    // foliage
                float f = vnoise(lpos.xz * 1.3 + lpos.y * 0.9) * 0.6 + vnoise(lpos.xz * 4.0 - lpos.y * 2.0) * 0.4;
                base = c * (0.72 + 0.56 * f);
                rough = 0.95; foot = false;
            } else if (kind == 12) {    // glossy enamel (vehicles, play equipment)
                rough = 0.32; foot = false;
            } else if (kind == 13) {    // glazing with mullions: lit bay by bay after dark
                vec2 g = uv / vec2(1.5, 3.3);
                vec2 f = fract(g);
                vec2 id = floor(g);
                float mull = clamp(step(f.x, 0.05) + step(0.95, f.x) + step(f.y, 0.035) + step(0.965, f.y), 0.0, 1.0);
                vec3 glass = c * 0.55 + vec3(0.1, 0.13, 0.16) * smoothstep(0.0, 1.0, fract(f.y * 0.8 + f.x * 0.25));
                float lit = step(0.42, hash(id * 1.7 + floor(ln.xz * 2.0))) * max(all_night, work_lit(hash(id * 2.3 + place)));
                vec3 warm = mix(vec3(1.0, 0.8, 0.52), vec3(0.85, 0.94, 1.0), step(0.6, hash(id + 3.0)));
                base = mix(glass, vec3(0.78, 0.8, 0.82), mull);
                base = mix(base, warm * 0.5, (1.0 - mull) * lit * night * 0.5);
                emit = (1.0 - mull) * lit * night * warm * 0.75;
                rough = mix(0.07, 0.5, mull); metal = 0.35 * (1.0 - mull); foot = false;
            } else if (kind == 14) {    // earth, gravel, sand
                base = c * (0.74 + 0.4 * vnoise(lpos.xz * 0.55 + lpos.y) + 0.16 * vnoise(lpos.xz * 4.0));
                rough = 0.97;
            } else {                    // sign face: always readable, lit from within through the evening
                base = c;
                emit = c * (0.05 + night * max(all_night, shop_lit(hash(place))) * 2.2);
                rough = 0.4; foot = false;
            }
            if (foot) base *= mix(0.72, 1.0, smoothstep(0.0, 2.6, lpos.y));   // contact shadow at the foot
            ALBEDO = base;
            ROUGHNESS = rough;
            METALLIC = metal;
            EMISSION = emit;
            NORMAL = normalize(nmat * n);
        }
        """;

    /// <summary>Additive light on the ground under lamps: vertex colour times night.</summary>
    public static readonly string Glow = """
        shader_type spatial;
        render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;
        global uniform float night;
        void fragment() {
            ALBEDO = COLOR.rgb * COLOR.rgb * night * 1.5;
        }
        """;

    private static ShaderMaterial? _kit, _kitAllNight, _glow;

    /// <param name="allNight">For places that never close: their windows and signs stay lit until dawn.</param>
    public static ShaderMaterial KitMaterial(bool allNight = false) =>
        allNight ? _kitAllNight ??= NewKit(1) : _kit ??= NewKit(0);

    private static ShaderMaterial NewKit(float allNight)
    {
        var m = Shaders.Make(Shaders.Clay(Kit, origin: true));
        foreach (var t in new[] { "concrete_c", "concrete_n", "steel_c", "steel_n", "bricks_c", "bricks_n", "roof_c", "roof_n", "asphalt_c", "grass_c" })
            m.SetShaderParameter(t, Shaders.Tex(t));
        m.SetShaderParameter("all_night", allNight);
        return m;
    }

    public static ShaderMaterial GlowMaterial() => _glow ??= Shaders.Make(Glow);
}
