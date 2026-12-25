using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>All materials in one place. Global shader uniforms: "night" (0 day .. 1 night) and "clock" (hours, 12 noon .. 36 the next noon).</summary>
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

    /// <summary>
    /// When lights go out: 1 while still lit, 0 after. <c>h</c> (0..1) is the lot drawn by a window, a floor or a whole shop;
    /// by midnight every one of them is dark, and stays so until the next dusk. Work ends at 18:30, shops close at 22:00,
    /// and that is about when people start going to bed.
    /// </summary>
    public const string LightsOut = """
        global uniform float clock;
        float lit_until(float t) { return 1.0 - smoothstep(t - 0.05, t, clock); }
        float work_lit(float h) { return lit_until(18.55 + 5.45 * h); }
        float shop_lit(float h) { return lit_until(22.05 + 1.95 * pow(h, 1.7)); }
        float home_lit(float h) { return lit_until(21.8 + 2.2 * pow(h, 1.4)); }
        """;

    /// <summary>
    /// Zoned buildings. Per instance: COLOR.rgb tint, COLOR.a strength (signs), custom.x window style, custom.y building seed,
    /// custom.z = abandoned + 2 * material, custom.w = night accent (integer part: 1 crown band, 2 corner edges, 3 both; fraction: hue).
    /// Windows are fitted to each face in the box's own frame, so bays are whole and centred.
    /// </summary>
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
        varying vec3 lnrm;
        varying vec3 scl;
        """ + Noise + Surface + LightsOut + """
        vec3 hue_rgb(float h) {
            return clamp(abs(fract(h + vec3(0.0, 0.6667, 0.3333)) * 6.0 - 3.0) - 1.0, 0.0, 1.0);
        }
        vec3 shop_col(float h) {
            float i = floor(h * 6.0);
            return i < 0.5 ? vec3(1.0, 0.68, 0.22) : i < 1.5 ? vec3(1.0, 0.3, 0.22) : i < 2.5 ? vec3(0.2, 0.9, 0.78)
                : i < 3.5 ? vec3(0.3, 0.55, 1.0) : i < 4.5 ? vec3(0.4, 0.95, 0.45) : vec3(1.0, 0.4, 0.68);
        }
        float box_in(vec2 f, vec2 lo, vec2 hi) { return step(lo.x, f.x) * step(f.x, hi.x) * step(lo.y, f.y) * step(f.y, hi.y); }
        void vertex() {
            wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
            custom = INSTANCE_CUSTOM;
            lpos = VERTEX;
            lnrm = NORMAL;
            scl = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
        }
        void fragment() {
            // styles: 0 plain, 1 house, 2 office grid, 3 factory band, 4 flats, 5 curtain wall, 6 ribbon, 7 tall strips,
            // 8 shopfront, 9 small punched, 10 glowing sign, 11 aviation light, 12 lamp, 14 roller door, 15 parking bays, 16 stair core
            float style = floor(custom.x + 0.5);
            float seed = custom.y;
            float dead = step(0.5, mod(custom.z, 2.0));
            float mt = floor(custom.z * 0.5 + 0.01);   // 1 plaster, 2 brick, 3 concrete, 4 steel, 5 paint, 6 corrugated, 7 siding, 8 asphalt
            float accMode = floor(custom.w + 0.001);
            float accHue = fract(custom.w);
            bool top = lnrm.y > 0.6;
            bool sideX = abs(lnrm.x) > 0.5;
            vec3 m = lpos * scl;                        // metres in the box's own frame, y from its base
            float faceW = sideX ? scl.z : scl.x;
            float u = sideX ? m.z : m.x;
            float v = m.y;
            float H = scl.y;
            float faceId = sideX ? (lnrm.x > 0.0 ? 1.0 : 2.0) : (lnrm.z > 0.0 ? 3.0 : 4.0);

            vec2 uv; vec3 tu; vec3 tv;
            face_frame(wnrm, wpos, uv, tu, tv);
            vec3 tex = vec3(0.57); vec3 nm = vec3(0.5, 0.5, 1.0); float k = 0.45;
            vec3 tint = COLOR.rgb;
            if (top || (mt > 2.5 && mt < 3.5)) { tex = texture(concrete_c, uv / 4.0).rgb; nm = texture(concrete_n, uv / 4.0).rgb; }
            else if (mt < 1.5 || (mt > 6.5 && mt < 7.5)) { tex = texture(plaster_c, uv / 3.0).rgb; nm = texture(plaster_n, uv / 3.0).rgb; k = 0.3; }
            else if (mt < 2.5) { tex = texture(bricks_c, uv / 2.6).rgb; nm = texture(bricks_n, uv / 2.6).rgb; k = 0.8; tint *= 0.86; }
            else if (mt < 4.5 || (mt > 5.5 && mt < 6.5)) { tex = texture(steel_c, uv / 3.0).rgb; nm = texture(steel_n, uv / 3.0).rgb; k = 0.35; }
            vec3 base = tint * mix(1.0, clamp(luma(tex) * 1.75, 0.45, 1.5), k);
            float rough = 0.8;
            float metal = 0.0;
            vec3 emit = vec3(0.0);
            float nstr = 0.55;
            if (!top) {
                if (mt > 5.5 && mt < 6.5) {             // corrugated sheet
                    float fw = fwidth(u);
                    base *= mix(0.92, 0.8 + 0.24 * abs(sin(u * 9.0)), clamp(1.0 - fw * 5.0, 0.0, 1.0));
                    rough = 0.55; metal = 0.25;
                } else if (mt > 6.5 && mt < 7.5) {      // lap siding
                    float fw = fwidth(v);
                    base *= mix(0.94, 0.78 + 0.22 * smoothstep(0.0, 0.25, fract(v / 0.3)), clamp(1.0 - fw * 5.0, 0.0, 1.0));
                } else if (mt > 4.5 && mt < 5.5) { rough = 0.35; nstr = 0.0; }
            }

            // edges: a thin bright rim where faces meet reads like a cut model kit
            float edge;
            if (top) edge = min(scl.x * 0.5 - abs(m.x), scl.z * 0.5 - abs(m.z));
            else edge = min(faceW * 0.5 - abs(u), H - v);
            float rim = 1.0 - smoothstep(0.0, 0.3, edge);

            float nightOn = smoothstep(0.2, 0.5, night) * (1.0 - dead);
            float shopOpen = shop_lit(hash(vec2(seed, 12.6)));   // a shop, its signs and the tower's accents go dark as one
            bool windows = (style > 0.5 && style < 9.5) || (style > 13.5 && style < 14.5) || style > 15.5;
            if (top) {
                if (style > 14.5 && style < 15.5) {     // parking bays painted on the slab
                    float fw = fwidth(m.x);
                    float line = 1.0 - smoothstep(0.06, 0.06 + fw, abs(fract(m.x / 2.7 + 0.5) - 0.5) * 2.7);
                    line *= step(abs(m.z), scl.z * 0.5 - 0.25);
                    base = mix(base, vec3(0.75), line * 0.85);
                } else if (windows && style < 9.5) {    // flat roof inside a parapet
                    float pr = hash(vec2(seed, 2.3));
                    vec3 roofc = pr < 0.34 ? vec3(0.2, 0.2, 0.19) : pr < 0.56 ? vec3(0.09, 0.1, 0.115) 
                        : pr < 0.74 ? vec3(0.27, 0.26, 0.24)
                        : pr < 0.88 ? vec3(0.12, 0.062, 0.045) : vec3(0.08, 0.13, 0.065);
                    roofc *= mix(1.0, luma(tex) * 1.75, 0.5);
                    float inner = smoothstep(0.42, 0.46, edge);
                    roofc *= mix(0.62, 1.0, smoothstep(0.45, 1.5, edge));
                    base = mix(tint * 1.08, roofc, inner);
                }
            } else if (windows) {
                bool office = (style > 1.5 && style < 2.5) || (style > 4.5 && style < 7.5);
                bool homey = style < 1.5 || (style > 3.5 && style < 4.5) || (style > 8.5 && style < 9.5);
                vec2 cell = vec2(3.4, 2.9); vec2 lo = vec2(0.28, 0.3); vec2 hi = vec2(0.72, 0.8);
                float margin = 0.5; float v0 = 0.3; float topm = 0.25;
                if (style < 1.5) { }
                else if (style < 2.5) { cell = vec2(2.4, 3.6); lo = vec2(0.07, 0.24); hi = vec2(0.93, 0.9); margin = 0.6; v0 = 0.0; topm = 0.7; }
                else if (style < 3.5) { cell = vec2(4.0, 999.0); lo = vec2(0.06, 0.62); hi = vec2(0.94, 0.9); margin = 0.8; v0 = 0.0; topm = 0.0; }
                else if (style < 4.5) { cell = vec2(3.2, 3.1); lo = vec2(0.22, 0.28); hi = vec2(0.78, 0.82); margin = 0.6; v0 = 0.2; topm = 0.5; }
                else if (style < 5.5) { cell = vec2(1.7, 3.6); lo = vec2(0.035, 0.24); hi = vec2(0.965, 1.0); margin = 0.12; v0 = 0.0; topm = 0.35; }
                else if (style < 6.5) { cell = vec2(1.6, 3.5); lo = vec2(0.0, 0.34); hi = vec2(1.0, 0.86); margin = 0.7; v0 = 0.0; topm = 0.5; }
                else if (style < 7.5) { cell = vec2(2.1, 3.6); lo = vec2(0.24, 0.0); hi = vec2(0.76, 0.85); margin = 0.5; v0 = 0.4; topm = 0.8; }
                else if (style < 8.5) { cell = vec2(4.4, 999.0); lo = vec2(0.05, 0.1); hi = vec2(0.95, 0.72); margin = 0.3; v0 = 0.0; topm = 0.0; }
                else if (style < 9.5) { cell = vec2(2.7, 3.3); lo = vec2(0.3, 0.36); hi = vec2(0.7, 0.76); margin = 0.6; v0 = 0.2; topm = 0.4; }
                else if (style < 14.5) { cell = vec2(999.0, 999.0); lo = vec2(0.05, 0.0); hi = vec2(0.95, 0.92); margin = 0.0; v0 = 0.0; topm = 0.0; }
                else { cell = vec2(999.0, 3.2); lo = vec2(0.3, 0.08); hi = vec2(0.7, 0.92); margin = 0.15; v0 = 0.0; topm = 0.2; }

                float usable = faceW - 2.0 * margin;
                float nb = max(1.0, floor(usable / cell.x + 0.5));
                float nf = max(1.0, floor((H - v0 - topm) / cell.y + 0.5));
                vec2 cf = vec2((u + faceW * 0.5 - margin) / (usable / nb), (v - v0) / ((H - v0 - topm) / nf));
                vec2 id = floor(cf);
                vec2 f = fract(cf);
                float inside = step(0.0, cf.x) * step(cf.x, nb) * step(0.0, cf.y) * step(cf.y, nf) * step(cell.x * 0.55 > 900.0 ? 0.6 : cell.x * 0.55, usable);
                if (style > 3.5 && style < 4.5 && hash(vec2(id.x + faceId * 5.0, seed)) < 0.28) { lo.x = 0.36; hi.x = 0.64; }
                float win = box_in(f, lo, hi) * inside;
                float wr = hash(id * 1.37 + vec2(seed * 0.013, faceId * 7.0));
                float hb = hash(vec2(seed, 3.1));
                float ht = hash(vec2(seed, 5.7));
                vec3 trim = mix(tint, vec3(0.72, 0.7, 0.64), 0.75);
                if (hash(vec2(seed, 8.2)) < 0.3) trim = tint * 0.45;

                if (style > 13.5 && style < 14.5) {     // roller door: slats, no glass
                    float fw = fwidth(v);
                    float slat = mix(0.9, 0.78 + 0.24 * smoothstep(0.0, 0.3, fract(v / 0.32)), clamp(1.0 - fw * 5.0, 0.0, 1.0));
                    base = mix(base, tint * 0.7 * slat + vec3(0.02), win);
                    rough = mix(rough, 0.5, win);
                    win = 0.0;
                } else {
                    // layered wall: plinth, string courses, cornice band
                    if (style < 4.5 || style > 8.5) {
                        float course = (1.0 - step(0.045, f.y)) * inside * step(0.5, id.y) * step(hash(vec2(seed, 6.6)), 0.55);
                        float cornice = step(H - topm, v) * step(0.3, topm);
                        base = mix(base, trim, max(course, cornice) * 0.8);
                        if (v < v0) base *= 0.72;
                    }
                    vec2 fl = lo - vec2(0.045, 0.05);
                    vec2 fh = hi + vec2(0.045, 0.04);
                    float frame = box_in(f, fl, fh) * inside * (1.0 - win);
                    float sill = box_in(f, vec2(lo.x - 0.07, lo.y - 0.09), vec2(hi.x + 0.07, lo.y - 0.02)) * inside;
                    vec2 wf = (f - lo) / (hi - lo);
                    float recess = win * smoothstep(0.78, 1.0, wf.y);
                    vec3 glass = office ? vec3(0.09, 0.19, 0.3) : vec3(0.08, 0.12, 0.17);
                    vec3 framec = trim;
                    float mull = 0.0;
                    if (style < 1.5) { mull = max(step(abs(wf.x - 0.5), 0.045), step(abs(wf.y - 0.55), 0.035)); }
                    else if (style > 3.5 && style < 4.5) { mull = step(abs(wf.x - 0.5), 0.03); }
                    else if (style > 4.5 && style < 5.5) {  // glass skin: the tint is the glass, spandrels and mullions in between
                        glass = tint * 0.7;
                        framec = mix(tint, vec3(0.5), 0.55);
                        base = mix(framec, tint * 0.32 + vec3(0.02), box_in(f, vec2(lo.x, 0.03), vec2(hi.x, 1.0)) * inside);
                        frame = 0.0; sill = 0.0;
                    }
                    else if (style > 5.5 && style < 6.5) { mull = step(abs(f.x - 0.5), 0.46) < 0.5 ? 1.0 : 0.0; framec = vec3(0.12); sill = 0.0; frame = 0.0; }
                    else if (style > 6.5 && style < 7.5) { mull = step(f.y, 0.2); framec = tint * 0.5; sill = 0.0; }
                    else if (style > 7.5 && style < 8.5) {  // shopfront: fascia band above the glass in the shop's colour
                        vec3 shopc = shop_col(hash(vec2(seed, 4.4)));
                        float fascia = step(0.77, cf.y) * step(cf.y, 0.93) * step(margin, faceW * 0.5 - abs(u));
                        base = mix(base, mix(shopc, vec3(0.5), 0.55) * 0.42, fascia);
                        emit += fascia * mix(shopc, vec3(1.0), 0.15) * nightOn * shopOpen * step(hash(vec2(seed, 9.9)), 0.8) * 0.7;
                        float door = step(abs(wf.x - 0.5), 0.02) * step(hash(vec2(id.x, seed + faceId)), 0.4);
                        mull = max(door, step(abs(wf.y - 0.78), 0.02));
                        framec = vec3(0.1); sill = 0.0;
                        glass = vec3(0.08, 0.12, 0.15);
                    }
                    else if (style > 15.5) { mull = step(fract(v / 1.6), 0.06); framec = vec3(0.3); sill = 0.0; glass = vec3(0.09, 0.14, 0.18); }
                    // sky sheen, a few drawn blinds
                    glass += vec3(0.07, 0.11, 0.16) * smoothstep(0.2, 0.9, wf.x * 0.6 + wf.y * 0.7);
                    if (homey && hash(id + vec2(seed, 1.7)) < 0.3) glass = mix(glass, vec3(0.42, 0.4, 0.34), step(1.0 - 0.3 - 0.5 * hash(id + 2.9), wf.y) * 0.85);
                    base = mix(base, framec, max(frame, sill) * 0.9);
                    base = mix(base, glass * (1.0 - recess * 0.55), win);
                    base = mix(base, framec, win * mull);
                    float pane = win * (1.0 - mull);
                    rough = mix(rough, 0.07, pane);
                    metal = max(metal, pane * 0.35);

                    // ---- night ----
                    vec3 warm = vec3(1.0, 0.55, 0.22); vec3 neutral = vec3(1.0, 0.78, 0.5);
                    vec3 cool = vec3(0.62, 0.82, 1.0); vec3 blue = vec3(0.3, 0.52, 1.0);
                    vec3 lightc; float lit; float power = 1.7; float still;
                    if (office) {
                        lightc = ht < 0.18 ? warm : ht < 0.42 ? neutral : ht < 0.78 ? cool : blue;
                        float share = mix(0.04, 0.96, hb);
                        float fr = hash(vec2(id.y * 3.7, seed * 0.021));
                        float blk = hash(vec2(floor(id.x / 4.0) + faceId * 13.0, id.y + seed));
                        float floorOn = step(fr, share);
                        still = work_lit(hash(vec2(id.y * 2.3, seed * 0.037 + 1.0)));   // floor by floor
                        lit = mix(step(0.94, blk), step(0.22, blk) * step(0.05, wr), floorOn);
                        power = 0.6 + 0.7 * hash(vec2(id.y, seed + 4.0));
                        lightc = mix(lightc, neutral, step(0.85, hash(vec2(id.y, seed + 8.0))) * 0.7);
                        power *= mix(0.55, 1.15, smoothstep(0.3, 1.0, wf.y));
                    } else if (style > 2.5 && style < 3.5) {
                        lightc = ht < 0.5 ? vec3(0.6, 0.95, 0.8) : neutral;
                        lit = step(hb, 0.55) * step(0.12, wr);
                        still = work_lit(hash(id + vec2(seed * 0.43, faceId)));
                        power = 0.85;
                    } else if (style > 7.5 && style < 8.5) {
                        vec3 shopc = shop_col(hash(vec2(seed, 4.4)));
                        lightc = mix(neutral, shopc, 0.1 + 0.35 * hash(vec2(seed, id.x)));
                        lit = step(hash(vec2(seed, 9.9)), 0.8) * step(0.1, wr);
                        still = shopOpen;
                        power = 1.25 * mix(1.1, 0.6, wf.y);
                    } else if (style > 15.5) {
                        lightc = ht < 0.5 ? neutral : cool;
                        lit = 1.0; power = 0.9;
                        still = home_lit(hash(vec2(id.y, seed * 0.43)));
                    } else {
                        lightc = ht < 0.55 ? warm : ht < 0.85 ? neutral : cool;
                        float share = style < 1.5 ? 0.14 + 0.3 * hb : mix(0.1, 0.8, pow(hb, 1.4));
                        lit = step(wr, share);
                        still = home_lit(hash(id + vec2(seed * 0.43, faceId)));
                        float wv = hash(id + vec2(seed * 0.7, 5.5));
                        lightc = wv < 0.12 ? vec3(0.45, 0.6, 1.0) : wv < 0.3 ? mix(warm, neutral, 0.5) : wv < 0.38 ? vec3(1.0, 0.45, 0.3) : lightc;
                        power = (0.5 + 0.7 * hash(id + vec2(3.3, seed))) * (wv < 0.12 ? 0.6 : 1.0);
                        power *= mix(0.7, 1.1, wf.y);
                    }
                    // lights come on one by one through dusk
                    float thr = 0.22 + 0.5 * hash(id + vec2(seed * 0.31, 11.0));
                    float on = smoothstep(thr, thr + 0.1, night) * (1.0 - dead);
                    emit += pane * lit * on * still * lightc * power;
                }
                // accent lighting on some towers
                if (accMode > 0.5) {
                    float crown = step(H - 1.1, v) * step(mod(accMode, 2.0), 1.5) * step(0.5, mod(accMode, 2.0));
                    float corner = step(faceW * 0.5 - 0.4, abs(u)) * step(1.5, accMode);
                    float a = max(crown, corner);
                    vec3 ac = mix(hue_rgb(accHue), vec3(1.0), 0.25);
                    base = mix(base, vec3(0.6), a * 0.6);
                    emit = mix(emit, ac * 2.6 * nightOn * shopOpen, a);
                }
            }
            if (style > 9.5 && style < 10.5) { emit = tint * (0.04 + nightOn * shopOpen * 2.4 * COLOR.a); rough = 0.4; base = tint * 0.8; }
            else if (style > 10.5 && style < 11.5) {
                float blink = pow(max(sin(TIME * 2.2 + seed * 0.37), 0.0), 3.0);
                base = vec3(0.35, 0.03, 0.02); emit = vec3(1.0, 0.07, 0.04) * (0.3 + 5.0 * night) * blink * (1.0 - dead);
            }
            else if (style > 11.5 && style < 12.5) { base = vec3(0.8, 0.76, 0.62); emit = vec3(1.0, 0.72, 0.4) * nightOn * home_lit(hash(vec2(seed, 13.1))) * 3.0; }

            if (!top) base *= mix(0.68, 1.0, smoothstep(0.0, 3.0, wpos.y));   // contact shadow at the foot
            base *= 1.0 + 0.3 * rim * (1.0 - night * 0.8);
            ALBEDO = base * mix(1.0, 0.4, dead) * mix(vec3(1.0), vec3(0.9, 0.86, 0.8), dead);
            ROUGHNESS = rough;
            METALLIC = metal;
            EMISSION = emit;
            NORMAL = normalize((VIEW_MATRIX * vec4(tilt(wnrm, tu, tv, nm, nstr), 0.0)).xyz);
        }
        """;

    /// <summary>Pitched roofs of zoned buildings: tile relief, and normals that stay true under the instance's stretch.</summary>
    public static readonly string Roof = """
        shader_type spatial;
        render_mode diffuse_burley;
        uniform sampler2D tex_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D tex_n : filter_linear_mipmap_anisotropic, repeat_enable;
        varying vec3 wpos;
        varying vec3 wnrm;
        varying vec3 wallc;
        """ + Surface + """
        void vertex() {
            wallc = INSTANCE_CUSTOM.rgb;
            wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            vec3 s2 = vec3(dot(MODEL_MATRIX[0].xyz, MODEL_MATRIX[0].xyz), dot(MODEL_MATRIX[1].xyz, MODEL_MATRIX[1].xyz), dot(MODEL_MATRIX[2].xyz, MODEL_MATRIX[2].xyz));
            wnrm = normalize((MODEL_MATRIX * vec4(NORMAL / s2, 0.0)).xyz);
        }
        void fragment() {
            vec2 uv; vec3 tu; vec3 tv;
            vec3 gn = normalize(wnrm);
            face_frame(gn, wpos, uv, tu, tv);
            vec3 t = texture(tex_c, uv / 3.2).rgb;
            // gable ends and the upright side of a shed are wall, marked by a zero vertex alpha
            if (COLOR.a < 0.5) ALBEDO = wallc * mix(1.0, luma(t) * 1.6, 0.15);
            else ALBEDO = COLOR.rgb * mix(1.0, clamp(luma(t) * 1.6, 0.5, 1.4), 0.55);
            ROUGHNESS = 0.8;
            vec3 n = tilt(gn, tu, tv, texture(tex_n, uv / 3.2).rgb, 0.6);
            NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
        }
        """;

    public static ShaderMaterial RoofMaterial()
    {
        var m = Make(Clay(Roof, origin: true));
        m.SetShaderParameter("tex_c", Tex("roof_c"));
        m.SetShaderParameter("tex_n", Tex("roof_n"));
        return m;
    }

    /// <summary>Garden trees and shrubs: faceted canopies in the instance colour.</summary>
    public static readonly string Foliage = """
        shader_type spatial;
        render_mode diffuse_burley;
        varying float up;
        void vertex() { up = VERTEX.y; }
        void fragment() {
            ALBEDO = COLOR.rgb * mix(0.62, 1.12, up);
            ROUGHNESS = 0.95;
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
        var m = Make(Clay(Building, origin: true));
        foreach (var t in new[] { "plaster", "bricks", "concrete", "steel" })
        {
            m.SetShaderParameter(t + "_c", Tex(t + "_c"));
            m.SetShaderParameter(t + "_n", Tex(t + "_n"));
        }
        return m;
    }

    public static ShaderMaterial TexturedMaterial(string texture, float scale, float mixAmount, float normalStrength, bool keepBright = false, float clayTone = 0.94f)
    {
        var m = Make(Clay(Textured(scale, mixAmount, normalStrength, keepBright), tone: clayTone));
        m.SetShaderParameter("tex_c", Tex(texture + "_c"));
        m.SetShaderParameter("tex_n", Tex(texture + "_n"));
        return m;
    }

    /// <summary>Vehicles: UV.x names the material of a part (VehicleModels.Mat, same order), COLOR the paint times the part's own shade.</summary>
    public static readonly string Vehicle = """
        shader_type spatial;
        global uniform float night;
        varying flat int part;
        const vec3 LOOK[17] = vec3[](
            vec3(1.0), vec3(0.018, 0.028, 0.038), vec3(0.012), vec3(0.42, 0.44, 0.46), vec3(0.02, 0.022, 0.025),
            vec3(0.80, 0.81, 0.80), vec3(0.45, 0.48, 0.50), vec3(0.85, 0.87, 0.85), vec3(0.45, 0.015, 0.01), vec3(0.9, 0.35, 0.03),
            vec3(0.02, 0.10, 0.75), vec3(0.75, 0.02, 0.02), vec3(0.02), vec3(0.018, 0.028, 0.038), vec3(0.0, 0.36, 0.14),
            vec3(0.02, 0.06, 0.25), vec3(0.75, 0.75, 0.70));
        void vertex() { part = int(UV.x + 0.5); }
        void fragment() {
            ALBEDO = part == 0 ? COLOR.rgb : LOOK[part];
            ROUGHNESS = 0.6;
            SPECULAR = 0.5;
            if (part == 0) { ROUGHNESS = 0.28; METALLIC = 0.1; }
            else if (part == 1 || part == 13) ROUGHNESS = 0.06;
            else if (part == 2) ROUGHNESS = 0.95;
            else if (part == 3 || part == 6) { ROUGHNESS = 0.35; METALLIC = 0.5; }
            else if (part == 7) EMISSION = vec3(1.0, 0.95, 0.8) * (0.15 + night * 6.0);
            else if (part == 8) EMISSION = vec3(1.0, 0.08, 0.04) * (0.1 + night * 3.0);
            else if (part == 9) EMISSION = vec3(1.0, 0.45, 0.05) * (0.1 + night * 2.0);
            // blue and red lamps flash in turn
            else if (part == 10) EMISSION = vec3(0.1, 0.3, 1.0) * (0.4 + night * 2.0) * step(0.5, fract(TIME * 1.6));
            else if (part == 11) EMISSION = vec3(1.0, 0.08, 0.05) * (0.4 + night * 2.0) * step(fract(TIME * 1.6), 0.5);
            else if (part == 12) EMISSION = vec3(1.0, 0.55, 0.1) * (0.35 + night * 1.2);
            if (part == 13) { ALBEDO = mix(ALBEDO, vec3(1.0, 0.85, 0.55), night * 0.5); EMISSION = vec3(1.0, 0.85, 0.55) * night * 0.8; }
        }
        """;

    /// <summary>
    /// People, see PedestrianRenderer: the parts of the body go by height and side. COLOR is the coat; INSTANCE_CUSTOM how far through two steps
    /// they are, how much the limbs swing, how much of them is seen, and what the rest of the clothes, skin and hair follow from.
    /// </summary>
    public static readonly string Person = """
        shader_type spatial;
        varying vec3 body;
        varying flat float seen;
        varying flat float taste;
        void vertex() {
            body = VERTEX;
            seen = INSTANCE_CUSTOM.b;
            taste = INSTANCE_CUSTOM.a;
            bool arm = abs(VERTEX.z) > 0.22;
            if (arm || VERTEX.y < 0.81 || VERTEX.y > 0.83 && VERTEX.y < 0.85) {
                float hip = arm ? 1.38 : 0.84;
                float a = sin(INSTANCE_CUSTOM.r * 6.2831853) * sign(VERTEX.z) * INSTANCE_CUSTOM.g * (arm ? -0.5 : 0.55);
                vec2 p = vec2(VERTEX.x, VERTEX.y - hip);
                VERTEX.xy = vec2(p.x * cos(a) - p.y * sin(a), p.x * sin(a) + p.y * cos(a) + hip);
            }
        }
        void fragment() {
            if (seen < 0.999 && fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715)))) > seen) discard;
            float other = fract(taste * 7.0);
            vec3 skin = mix(vec3(0.62, 0.38, 0.25), vec3(0.34, 0.18, 0.1), other * other);
            vec3 hair = mix(vec3(0.015, 0.012, 0.01), vec3(0.16, 0.09, 0.05), fract(taste * 13.0));
            vec3 legs = mix(vec3(0.03, 0.045, 0.09), vec3(0.24, 0.2, 0.15), step(0.6, fract(taste * 29.0)) * other);
            vec3 c = COLOR.rgb;
            if (body.y > 1.425) c = body.y > 1.63 || body.x < -0.03 ? hair : skin;
            else if (abs(body.z) > 0.22 && body.y < 0.88) c = skin;
            else if (body.y < 0.82) c = body.y < 0.09 ? vec3(0.02) : legs;
            ALBEDO = c;
            ROUGHNESS = 0.9;
        }
        """;

    /// <summary>Running water. UV: across the stream (-1 and 1 at the banks) and metres down it, see TerrainRenderer.</summary>
    public static readonly string Water = """
        shader_type spatial;
        varying vec3 wpos;
        """ + Noise + """
        void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
        // the surface at a place (metres across, metres down): long threads, waves and ripples, each carried along at its own speed
        float surface(vec2 p, float fine) {
            p.x += sin(p.y * 0.021 - TIME * 0.11) * 3.0 + sin(p.y * 0.047 - TIME * 0.24) * 1.4;
            return vnoise(vec2(p.x * 0.17, (p.y - TIME * 5.0) * 0.016)) * 0.5
                 + vnoise(vec2(p.x * 0.3 + 9.0, (p.y - TIME * 6.5) * 0.1)) * 0.3 * mix(0.4, 1.0, fine)
                 + vnoise(vec2(p.x * 0.9 + 31.0, (p.y - TIME * 7.5) * 0.45)) * 0.2 * fine;
        }
        void fragment() {
            vec2 p = vec2(UV.x * 50.0, UV.y);
            // ripples too small for a pixel would only flicker
            float fine = 1.0 - smoothstep(0.6, 3.0, length(fwidth(wpos.xz)));
            float h = surface(p, fine);
            float hx = surface(p + vec2(1.2, 0.0), fine);
            float hy = surface(p + vec2(0.0, 1.2), fine);
            float bank = smoothstep(0.55, 1.0, abs(UV.x));
            vec3 deep = vec3(0.018, 0.10, 0.145);
            vec3 shallow = vec3(0.09, 0.25, 0.23);
            vec3 c = mix(deep, shallow, clamp(bank * 0.8 + (h - 0.5) * 0.9, 0.0, 1.0));
            // bright threads the current draws out, and foam where it rubs along the banks
            float thread = smoothstep(0.62, 0.82, h);
            float foam = smoothstep(0.86, 1.0, abs(UV.x)) * smoothstep(0.5, 0.7, h);
            ALBEDO = mix(c, vec3(0.42, 0.58, 0.60), thread * 0.22 + foam * 0.35);
            ROUGHNESS = mix(0.12, 0.6, foam);
            METALLIC = 0.0;
            SPECULAR = 0.6;
            vec3 n = normalize(vec3((h - hx) * 0.9, 1.0, (h - hy) * 0.9));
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

    /// <summary>
    /// Adds the "domain map" look to a lit spatial shader: as the global <c>clay</c> goes to 1 the surface turns pale and takes
    /// the colour the global <c>domain_map</c> (one texel per city cell) holds for its place. <paramref name="origin"/>: sample at
    /// the instance's origin, so a whole building part gets one colour; <paramref name="tone"/>: how light the pale surface is;
    /// <paramref name="tint"/>: how strongly the map colours it; <paramref name="keep"/>: GLSL for how much of the normal colour stays.
    /// </summary>
    public static string Clay(string code, bool origin = false, float tone = 1f, float tint = 1f, string keep = "clay_keep")
    {
        var decl = """

            global uniform float clay;
            global uniform vec4 spot_rect;
            global uniform vec4 spot_tint;
            // 1: only the city cells marked in the map glow
            global uniform float spot_only;
            global uniform sampler2D spot_map : filter_nearest, repeat_disable;
            // what a building in hand would reach: centre x and z, radius, strength
            global uniform vec4 reach_at;
            global uniform vec4 reach_tint;
            varying vec3 spot_at;
            global uniform sampler2D domain_map : source_color, filter_linear, repeat_disable;
            // 1: no blending between neighbouring cells
            global uniform float domain_crisp;
            uniform float clay_keep = 0.0;
            varying vec3 clay_at;

            """;
        var head = code.IndexOf("render_mode", StringComparison.Ordinal);
        if (head < 0) head = code.IndexOf("shader_type", StringComparison.Ordinal);
        var semi = code.IndexOf(';', head) + 1;
        code = code[..semi] + decl + code[semi..];

        var at = "spot_at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; " + (origin ? "clay_at = MODEL_MATRIX[3].xyz;" : "clay_at = spot_at;");
        var v = System.Text.RegularExpressions.Regex.Match(code, @"void vertex\(\)\s*\{");
        if (v.Success) code = code[..(v.Index + v.Length)] + " " + at + code[(v.Index + v.Length)..];
        else code = code.Replace("void fragment()", "void vertex() { " + at + " }\n void fragment()");

        var end = code.LastIndexOf('}');
        var f = System.Globalization.CultureInfo.InvariantCulture;
        var body = $$"""
                {
                    vec4 dm = texture(domain_map, clay_at.xz / {{(Grid.Size * Grid.CellMeters).ToString("0.0", f)}});
                    if (domain_crisp > 0.5) dm = texelFetch(domain_map, clamp(ivec2(clay_at.xz / {{Grid.CellMeters.ToString("0.0", f)}}), ivec2(0), ivec2({{Grid.Size - 1}})), 0);
                    // the texture repeats its rim for what lies beyond the map
                    if (any(lessThan(clay_at.xz, vec2(0.0))) || any(greaterThan(clay_at.xz, vec2({{(Grid.Size * Grid.CellMeters).ToString("0.0", f)}})))) dm.a = 0.0;
                    float cl = dot(ALBEDO, vec3(0.3, 0.59, 0.11));
                    vec3 pale = vec3(0.60, 0.625, 0.655) * {{tone.ToString("0.0##", f)}} * mix(0.84, 1.0, clamp(cl * 2.2, 0.0, 1.0));
                    vec3 shown = mix(pale, dm.rgb, dm.a * {{tint.ToString("0.0##", f)}});
                    float stay = clamp({{keep}}, 0.0, 1.0);
                    float k = clay * (1.0 - stay);
                    ALBEDO = mix(ALBEDO, shown, k);
                    // a little of its own light, so sides in shade stay readable as colour
                    EMISSION = EMISSION * (1.0 - k) + shown * (0.13 * k);
                    ROUGHNESS = mix(ROUGHNESS, 0.92, k);
                    METALLIC = METALLIC * (1.0 - k);
                    // with the city in its own colours only the ground is tinted, so buildings can still be judged by theirs
                    float near = step(distance(clay_at.xz, reach_at.xy), reach_at.z) * reach_at.w;
                    ALBEDO = mix(ALBEDO, reach_tint.rgb * (0.45 + 0.75 * dot(ALBEDO, vec3(0.3, 0.59, 0.11))), near * mix({{(origin ? "0.0" : "0.25")}}, 0.9, clay));
                    EMISSION += reach_tint.rgb * near * 0.12 * clay;
                    // the lot under the pointer or the selected building glows as a whole, so it reads at night too
                    float lit = step(spot_rect.x, spot_at.x) * step(spot_at.x, spot_rect.z) * step(spot_rect.y, spot_at.z) * step(spot_at.z, spot_rect.w) * spot_tint.a;
                    if (spot_only > 0.5) lit *= texelFetch(spot_map, clamp(ivec2(spot_at.xz / {{Grid.CellMeters.ToString("0.0", f)}}), ivec2(0), ivec2({{Grid.Size - 1}})), 0).r;
                    ALBEDO = mix(ALBEDO, spot_tint.rgb, lit * 0.35);
                    EMISSION += mix(ALBEDO, spot_tint.rgb, 0.5) * lit * 0.9;
                }

            """;
        return code[..end] + body + code[end..];
    }

    private static readonly string Plain = Clay("""
        shader_type spatial;
        render_mode diffuse_burley;
        uniform float rough = 0.9;
        void fragment() {
            ALBEDO = COLOR.rgb;
            ROUGHNESS = rough;
        }
        """);

    /// <summary>Vertex colours as they are. The lit opaque kind joins the domain-map look; the others are overlays and stay.</summary>
    public static Material VertexColor(float roughness = 0.9f, bool unshaded = false, bool transparent = false)
    {
        if (!unshaded && !transparent)
        {
            var m = Make(Plain);
            m.SetShaderParameter("rough", roughness);
            return m;
        }
        return new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = roughness,
            ShadingMode = unshaded ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
            Transparency = transparent ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
        };
    }
}
