import type { CustomLayerInterface, Map as MlMap } from 'maplibre-gl';

/**
 * 乘客的點：MapLibre 自訂 WebGL 圖層。
 * renderingMode 設為 "3d" 以共用深度緩衝，所以會被建築、橋面遮住；每個點有高度，
 * 等車的乘客可以站在高架月台上。
 *
 * 位置以「相對於固定原點的偏移」（墨卡托單位）上傳：32 位元浮點在城市尺度的絕對座標只有
 * 約 2 m 的精度，改用偏移後精度約 0.4 cm；原點的平移在 CPU 以雙精度併入矩陣。
 */

const VERT = `#version 300 es
in vec3 a_pos;
uniform mat4 u_matrix;
uniform float u_size;
void main() {
  gl_Position = u_matrix * vec4(a_pos, 1.0);
  gl_PointSize = u_size;
}`;

const FRAG = `#version 300 es
precision mediump float;
uniform vec4 u_color;
out vec4 outColor;
void main() {
  float d = length(gl_PointCoord - vec2(0.5));
  float a = 1.0 - smoothstep(0.38, 0.5, d);
  if (a <= 0.0) discard;
  outColor = vec4(u_color.rgb * a * u_color.a, a * u_color.a);
}`;

/** 經緯度 → 墨卡托座標（0..1） */
export function toMercator(lon: number, lat: number): [number, number] {
  const x = (lon + 180) / 360;
  const s = Math.sin((lat * Math.PI) / 180);
  const y = 0.5 - Math.log((1 + s) / (1 - s)) / (4 * Math.PI);
  return [x, y];
}

/** 1 公尺在墨卡托單位下的長度（依緯度） */
export function metersToMercator(lat: number): number {
  return 1 / (40075016.686 * Math.cos((lat * Math.PI) / 180));
}

export class DotsLayer implements CustomLayerInterface {
  id = 'passengers';
  type = 'custom' as const;
  renderingMode = '3d' as const;

  private gl: WebGL2RenderingContext | null = null;
  private program: WebGLProgram | null = null;
  private vao: WebGLVertexArrayObject | null = null;
  private buffer: WebGLBuffer | null = null;
  private uMatrix: WebGLUniformLocation | null = null;
  private uSize: WebGLUniformLocation | null = null;
  private uColor: WebGLUniformLocation | null = null;
  private data = new Float32Array(0);
  private count = 0;
  private dirty = false;
  private map: MlMap | null = null;

  /** 固定原點（墨卡托）與該處每公尺的墨卡托長度 */
  private ox: number;
  private oy: number;
  private kz: number;
  /** 點的直徑（CSS 像素） */
  size = 4;

  constructor(originLon: number, originLat: number) {
    [this.ox, this.oy] = toMercator(originLon, originLat);
    this.kz = metersToMercator(originLat);
  }

  /** lons、lats、heights（公尺）各取前 n 個；每幀呼叫一次 */
  set(
    lons: ArrayLike<number>,
    lats: ArrayLike<number>,
    heights: ArrayLike<number>,
    n: number
  ) {
    if (this.data.length < n * 3)
      this.data = new Float32Array(Math.ceil(n * 3 * 1.5));
    for (let i = 0; i < n; i++) {
      const [x, y] = toMercator(lons[i], lats[i]);
      this.data[i * 3] = x - this.ox;
      this.data[i * 3 + 1] = y - this.oy;
      this.data[i * 3 + 2] = heights[i];
    }
    this.count = n;
    this.dirty = true;
  }

  onAdd(map: MlMap, gl: WebGL2RenderingContext | WebGLRenderingContext) {
    const g = gl as WebGL2RenderingContext;
    this.map = map;
    this.gl = g;
    const compile = (type: number, src: string) => {
      const sh = g.createShader(type)!;
      g.shaderSource(sh, src);
      g.compileShader(sh);
      if (!g.getShaderParameter(sh, g.COMPILE_STATUS)) {
        throw new Error(g.getShaderInfoLog(sh) ?? 'shader compile failed');
      }
      return sh;
    };
    const prog = g.createProgram()!;
    g.attachShader(prog, compile(g.VERTEX_SHADER, VERT));
    g.attachShader(prog, compile(g.FRAGMENT_SHADER, FRAG));
    g.linkProgram(prog);
    if (!g.getProgramParameter(prog, g.LINK_STATUS)) {
      throw new Error(g.getProgramInfoLog(prog) ?? 'program link failed');
    }
    this.program = prog;
    this.uMatrix = g.getUniformLocation(prog, 'u_matrix');
    this.uSize = g.getUniformLocation(prog, 'u_size');
    this.uColor = g.getUniformLocation(prog, 'u_color');
    this.buffer = g.createBuffer();
    this.vao = g.createVertexArray();
    g.bindVertexArray(this.vao);
    g.bindBuffer(g.ARRAY_BUFFER, this.buffer);
    const loc = g.getAttribLocation(prog, 'a_pos');
    g.enableVertexAttribArray(loc);
    g.vertexAttribPointer(loc, 3, g.FLOAT, false, 12, 0);
    g.bindVertexArray(null);
  }

  render(
    gl: WebGL2RenderingContext | WebGLRenderingContext,
    args: { modelViewProjectionMatrix: ArrayLike<number> }
  ) {
    const g = gl as WebGL2RenderingContext;
    if (!this.program || !this.count) return;
    const m = args.modelViewProjectionMatrix;
    // MapLibre 的矩陣作用在「目前縮放下的世界像素」座標（0..worldSize），不是 0..1 的墨卡托單位。
    // M' = M × translate(ox·W, oy·W, 0) × scale(W)，其中 W = 512·2^zoom；
    // 平移以雙精度併入矩陣，頂點只存相對原點的小偏移。
    const W = 512 * 2 ** (this.map?.getZoom() ?? 0);
    const t = new Float32Array(16);
    // x、y 以世界像素計（乘 W），z 直接是公尺
    for (let i = 0; i < 8; i++) t[i] = m[i] * W;
    for (let i = 8; i < 12; i++) t[i] = m[i];
    for (let r = 0; r < 4; r++) {
      t[12 + r] = (m[r] * this.ox + m[4 + r] * this.oy) * W + m[12 + r];
    }

    g.useProgram(this.program);
    g.uniformMatrix4fv(this.uMatrix, false, t);
    g.uniform1f(this.uSize, this.size * (this.map?.getPixelRatio() ?? 1));
    g.uniform4f(this.uColor, 0.07, 0.07, 0.07, 0.92);
    g.bindVertexArray(this.vao);
    g.bindBuffer(g.ARRAY_BUFFER, this.buffer);
    if (this.dirty) {
      g.bufferData(
        g.ARRAY_BUFFER,
        this.data.subarray(0, this.count * 3),
        g.DYNAMIC_DRAW
      );
      this.dirty = false;
    }
    g.enable(g.DEPTH_TEST);
    g.depthFunc(g.LEQUAL);
    g.drawArrays(g.POINTS, 0, this.count);
    g.bindVertexArray(null);
  }

  onRemove() {
    const g = this.gl;
    if (!g) return;
    if (this.program) g.deleteProgram(this.program);
    if (this.buffer) g.deleteBuffer(this.buffer);
    if (this.vao) g.deleteVertexArray(this.vao);
    this.program = null;
    this.buffer = null;
    this.vao = null;
  }
}
