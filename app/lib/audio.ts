/**
 * 即時合成的 lofi 背景音樂與操作音效（Web Audio），沒有任何音檔。
 * 瀏覽器要求使用者手勢後才能出聲：第一次 pointerdown／keydown 才建立 AudioContext。
 */

export type Sfx = 'place' | 'done' | 'delete';

const BPM = 76;
const BEAT = 60 / BPM;
const BAR = BEAT * 4;
const SWING = 0.16;

const hz = (midi: number) => 440 * Math.pow(2, (midi - 69) / 12);

/** Cmaj7 → Am7 → Dm7 → G7：和弦音（MIDI）與低音根音 */
const CHORDS = [
  { notes: [60, 64, 67, 71], bass: 36 },
  { notes: [57, 60, 64, 67], bass: 33 },
  { notes: [62, 65, 69, 72], bass: 38 },
  { notes: [55, 59, 62, 65], bass: 31 }
];
/** C 五聲音階，旋律從這裡隨機挑 */
const PENTA = [72, 74, 76, 79, 81, 84];

let ctx: AudioContext | null = null;
let musicBus: GainNode;
let sfxBus: GainNode;
let noise: AudioBuffer;
let wantMusic = true;
let wantSfx = true;
let timer = 0;
let nextBar = 0;
let chord = 0;
let unlocked = false;

function ensure(): AudioContext | null {
  if (typeof window === 'undefined') return null;
  if (!ctx) {
    const AC =
      window.AudioContext ??
      (window as unknown as { webkitAudioContext?: typeof AudioContext })
        .webkitAudioContext;
    if (!AC) return null;
    ctx = new AC();
    const master = ctx.createGain();
    master.gain.value = 0.9;
    master.connect(ctx.destination);

    musicBus = ctx.createGain();
    musicBus.gain.value = 0;
    // lofi 的悶：低通加一點回聲
    const lp = ctx.createBiquadFilter();
    lp.type = 'lowpass';
    lp.frequency.value = 2600;
    const delay = ctx.createDelay(1);
    delay.delayTime.value = BEAT * 0.75;
    const fb = ctx.createGain();
    fb.gain.value = 0.32;
    const wet = ctx.createGain();
    wet.gain.value = 0.3;
    musicBus.connect(lp);
    lp.connect(master);
    lp.connect(delay);
    delay.connect(fb);
    fb.connect(delay);
    delay.connect(wet);
    wet.connect(master);

    sfxBus = ctx.createGain();
    sfxBus.gain.value = 0.55;
    sfxBus.connect(master);

    noise = ctx.createBuffer(1, ctx.sampleRate * 2, ctx.sampleRate);
    const d = noise.getChannelData(0);
    for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
  }
  if (ctx.state === 'suspended' && !document.hidden) void ctx.resume();
  return ctx;
}

function tone(
  c: AudioContext,
  dest: AudioNode,
  type: OscillatorType,
  freq: number,
  t: number,
  dur: number,
  peak: number,
  attack = 0.01
) {
  const o = c.createOscillator();
  const g = c.createGain();
  o.type = type;
  o.frequency.value = freq;
  g.gain.setValueAtTime(0.0001, t);
  g.gain.linearRampToValueAtTime(peak, t + attack);
  g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
  o.connect(g);
  g.connect(dest);
  o.start(t);
  o.stop(t + dur + 0.05);
}

function burst(
  c: AudioContext,
  dest: AudioNode,
  t: number,
  dur: number,
  peak: number,
  filter: BiquadFilterType,
  freq: number
) {
  const s = c.createBufferSource();
  s.buffer = noise;
  const f = c.createBiquadFilter();
  f.type = filter;
  f.frequency.value = freq;
  const g = c.createGain();
  g.gain.setValueAtTime(peak, t);
  g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
  s.connect(f);
  f.connect(g);
  g.connect(dest);
  s.start(t, Math.random());
  s.stop(t + dur + 0.05);
}

function scheduleBar(c: AudioContext, t0: number) {
  const { notes, bass } = CHORDS[chord];
  chord = (chord + 1) % CHORDS.length;
  // 電鋼琴和弦：稍微錯開的掃弦，兩個略失諧的音疊出暖感
  notes.forEach((n, i) => {
    const t = t0 + i * 0.03 + Math.random() * 0.012;
    tone(c, musicBus, 'sine', hz(n), t, BAR * 0.95, 0.07, 0.015);
    tone(c, musicBus, 'triangle', hz(n) * 1.004, t, BAR * 0.7, 0.035, 0.015);
  });
  // 低音：第 1、3 拍
  [0, 2].forEach(b => {
    tone(c, musicBus, 'sine', hz(bass), t0 + b * BEAT, BEAT * 1.6, 0.16, 0.02);
  });
  for (let b = 0; b < 4; b++) {
    const t = t0 + b * BEAT;
    // 鼓：1、3 拍 kick，2、4 拍 snare，反拍 hat（帶 swing）
    if (b % 2 === 0) {
      const o = c.createOscillator();
      const g = c.createGain();
      o.frequency.setValueAtTime(120, t);
      o.frequency.exponentialRampToValueAtTime(42, t + 0.12);
      g.gain.setValueAtTime(0.32, t);
      g.gain.exponentialRampToValueAtTime(0.0001, t + 0.22);
      o.connect(g);
      g.connect(musicBus);
      o.start(t);
      o.stop(t + 0.25);
    } else {
      burst(c, musicBus, t, 0.14, 0.16, 'bandpass', 1800);
    }
    burst(c, musicBus, t + BEAT * (0.5 + SWING), 0.04, 0.05, 'highpass', 7000);
    if (Math.random() < 0.35)
      burst(c, musicBus, t + BEAT * 0.25, 0.03, 0.025, 'highpass', 7000);
    // 稀疏旋律
    if (Math.random() < 0.4) {
      const n = PENTA[Math.floor(Math.random() * PENTA.length)];
      tone(
        c,
        musicBus,
        'triangle',
        hz(n),
        t + BEAT * (Math.random() < 0.5 ? 0 : 0.5 + SWING),
        BEAT * 1.4,
        0.045,
        0.02
      );
    }
  }
  // 黑膠雜訊：低音量的底噪加偶爾爆音
  burst(c, musicBus, t0, BAR, 0.012, 'bandpass', 3200);
  for (let i = 0; i < 3; i++)
    burst(c, musicBus, t0 + Math.random() * BAR, 0.012, 0.06, 'highpass', 2500);
}

function tick() {
  if (!ctx || ctx.state !== 'running') return;
  while (nextBar < ctx.currentTime + 1.2) {
    scheduleBar(ctx, nextBar);
    nextBar += BAR;
  }
}

function applyMusic() {
  const c = ctx;
  if (!c) return;
  const on = wantMusic && unlocked;
  musicBus.gain.cancelScheduledValues(c.currentTime);
  musicBus.gain.setTargetAtTime(on ? 0.55 : 0, c.currentTime, on ? 0.6 : 0.15);
  if (on && !timer) {
    nextBar = c.currentTime + 0.1;
    timer = window.setInterval(tick, 250);
    tick();
  } else if (!on && timer) {
    window.clearInterval(timer);
    timer = 0;
  }
}

/** 掛上首次手勢與分頁可見性的監聽；重複呼叫無害，回傳解除函式 */
export function initAudio() {
  if (typeof window === 'undefined') return () => {};
  const unlock = () => {
    if (!ensure()) return;
    unlocked = true;
    applyMusic();
    window.removeEventListener('pointerdown', unlock, true);
    window.removeEventListener('keydown', unlock, true);
  };
  const visibility = () => {
    if (!ctx) return;
    if (document.hidden) void ctx.suspend();
    else void ctx.resume();
  };
  window.addEventListener('pointerdown', unlock, true);
  window.addEventListener('keydown', unlock, true);
  document.addEventListener('visibilitychange', visibility);
  return () => {
    window.removeEventListener('pointerdown', unlock, true);
    window.removeEventListener('keydown', unlock, true);
    document.removeEventListener('visibilitychange', visibility);
  };
}

export function setMusic(on: boolean) {
  wantMusic = on;
  if (on && ensure()) unlocked = true;
  applyMusic();
}

export function setSfx(on: boolean) {
  wantSfx = on;
}

export function play(name: Sfx) {
  if (!wantSfx) return;
  const c = ensure();
  if (!c) return;
  const t = c.currentTime + 0.005;
  if (name === 'place') {
    // 悶響加一聲清脆的叮
    const o = c.createOscillator();
    const g = c.createGain();
    o.frequency.setValueAtTime(190, t);
    o.frequency.exponentialRampToValueAtTime(80, t + 0.1);
    g.gain.setValueAtTime(0.5, t);
    g.gain.exponentialRampToValueAtTime(0.0001, t + 0.14);
    o.connect(g);
    g.connect(sfxBus);
    o.start(t);
    o.stop(t + 0.16);
    tone(c, sfxBus, 'sine', hz(84), t + 0.03, 0.4, 0.3, 0.004);
    tone(c, sfxBus, 'sine', hz(96), t + 0.03, 0.2, 0.1, 0.004);
  } else if (name === 'done') {
    [72, 76, 79, 84].forEach((n, i) =>
      tone(c, sfxBus, 'triangle', hz(n), t + i * 0.07, 0.35, 0.28, 0.006)
    );
  } else {
    const o = c.createOscillator();
    const g = c.createGain();
    const f = c.createBiquadFilter();
    f.type = 'lowpass';
    f.frequency.value = 900;
    o.type = 'sawtooth';
    o.frequency.setValueAtTime(380, t);
    o.frequency.exponentialRampToValueAtTime(70, t + 0.28);
    g.gain.setValueAtTime(0.3, t);
    g.gain.exponentialRampToValueAtTime(0.0001, t + 0.3);
    o.connect(f);
    f.connect(g);
    g.connect(sfxBus);
    o.start(t);
    o.stop(t + 0.32);
    burst(c, sfxBus, t, 0.12, 0.2, 'lowpass', 1500);
  }
}
