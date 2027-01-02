// Browser helpers for GameWeb, called from Blazor through JS interop.
// Guest identity (a random player id and a nickname) is kept in this browser only.

interface Identity {
    id: string;
    name: string;
}

interface GameWebApi {
    identity(guestPrefix?: string): Identity;
    setName(name: string): void;
    copy(text: string): Promise<boolean>;
    canShare(): boolean;
    origin(): string;
    select(elementId: string): void;
    attention(needed: boolean, label: string): void;
    soundEnabled(): boolean;
    setSound(on: boolean): void;
    getPref(key: string): string | null;
    setPref(key: string, value: string): void;
    syncPrefs(soundOn: boolean, letters: boolean | null): void;
    followMap(view: HTMLElement | null, jump: boolean, mine: boolean): void;
    moveWater(canvas: HTMLCanvasElement | null): void;
    loadMap(view: HTMLElement | null, bar: HTMLElement | null): Promise<void>;
    play(names: string[]): void;
    watchTiles(state: HTMLElement | null): void;
    watchCards(state: HTMLElement | null): void;
    watchRows(state: HTMLElement | null): void;
    watchBoard(state: HTMLElement | null): void;
    followBoard(view: HTMLElement | null, opened: boolean): void;
    uprightPhone(): boolean;
}

declare global {
    interface Window {
        gameweb: GameWebApi;
    }
}

const ID_KEY = "gw.id";
const NAME_KEY = "gw.name";
const SOUND_KEY = "gw.sound";
let memoryId: string | null = null;

function newId(): string {
    try {
        if (typeof crypto !== "undefined" && "randomUUID" in crypto) return crypto.randomUUID();
    } catch {
        // randomUUID needs a secure context; fall through.
    }
    let s = "";
    for (let i = 0; i < 32; i++) s += Math.floor(Math.random() * 16).toString(16);
    return s;
}

function read(key: string): string | null {
    try {
        return localStorage.getItem(key);
    } catch {
        return null;
    }
}

function write(key: string, value: string): void {
    try {
        localStorage.setItem(key, value);
    } catch {
        // Storage blocked (private mode): the identity lasts for this page only.
    }
}

// ---- "Your turn" alert -------------------------------------------------------------
// When it becomes the player's turn while the tab is in the background, the tab title
// flashes and a soft chime plays (unless sound is off). Both stop when the tab is shown.

let attentionNeeded = false;
let attentionLabel = "";
let baseTitle: string | null = null;
let flashTimer: number | undefined;
let audio: AudioContext | null = null;

// Browsers only allow sound after the user has interacted with the page, so create the
// audio context on the first tap or key press.
function unlockAudio(): void {
    try {
        audio ??= new AudioContext();
        void audio.resume();
    } catch {
        audio = null;
    }
}
document.addEventListener("pointerdown", unlockAudio, { once: true });
document.addEventListener("keydown", unlockAudio, { once: true });

function chime(): void {
    if (!audio || read(SOUND_KEY) === "off") return;
    const now = audio.currentTime;
    [659.25, 987.77].forEach((freq, i) => {
        const osc = audio!.createOscillator();
        const gain = audio!.createGain();
        osc.type = "sine";
        osc.frequency.value = freq;
        const start = now + i * 0.16;
        gain.gain.setValueAtTime(0.0001, start);
        gain.gain.exponentialRampToValueAtTime(0.18, start + 0.02);
        gain.gain.exponentialRampToValueAtTime(0.0001, start + 0.45);
        osc.connect(gain).connect(audio!.destination);
        osc.start(start);
        osc.stop(start + 0.5);
    });
}

// ---- Game sounds --------------------------------------------------------------------
// Made here from plain waves and noise, so there is nothing to download.
// Three Kingdoms Tycoon names them in TkSounds.cs, the other tables in "Mahjong tiles", "Playing cards" and "Xiangqi" below.

let mixer: AudioNode | null = null;
let noise: AudioBuffer | null = null;

/** Everything goes through one quiet mixer that keeps sounds on top of each other from crackling. */
function output(): AudioNode {
    if (mixer) return mixer;
    const limit = audio!.createDynamicsCompressor();
    limit.threshold.value = -14;
    limit.ratio.value = 8;
    const volume = audio!.createGain();
    volume.gain.value = 0.55;
    volume.connect(limit).connect(audio!.destination);
    return mixer = volume;
}

/** A sound that starts at once and dies away. */
function fading(at: number, volume: number, length: number, attack: number = 0.004): GainNode {
    const gain = audio!.createGain();
    gain.gain.setValueAtTime(0.0001, at);
    gain.gain.exponentialRampToValueAtTime(volume, at + attack);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + length);
    gain.connect(output());
    return gain;
}

function tone(at: number, freq: number, volume: number, length: number, type: OscillatorType = "sine", glideTo?: number): void {
    const osc = audio!.createOscillator();
    osc.type = type;
    osc.frequency.setValueAtTime(freq, at);
    if (glideTo) osc.frequency.exponentialRampToValueAtTime(glideTo, at + length);
    osc.connect(fading(at, volume, length));
    osc.start(at);
    osc.stop(at + length + 0.02);
}

function rustle(at: number, freq: number, volume: number, length: number, type: BiquadFilterType = "bandpass", attack?: number): void {
    if (!noise) {
        noise = audio!.createBuffer(1, audio!.sampleRate, audio!.sampleRate);
        const data = noise.getChannelData(0);
        for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    }
    const source = audio!.createBufferSource();
    source.buffer = noise;
    source.loop = true;
    const filter = audio!.createBiquadFilter();
    filter.type = type;
    filter.frequency.value = freq;
    source.connect(filter).connect(fading(at, volume, length, attack));
    source.start(at, Math.random() * 0.8);
    source.stop(at + length + 0.02);
}

/** A plucked string, like a guzheng. */
function pluck(at: number, freq: number, volume: number = 0.3): void {
    tone(at, freq * 1.01, volume, 0.9, "triangle", freq);
    tone(at, freq * 2, volume * 0.35, 0.45);
    tone(at, freq * 3, volume * 0.15, 0.25);
}

function drum(at: number, volume: number = 0.8): void {
    tone(at, 130, volume, 0.45, "sine", 52);
    tone(at, 330, volume * 0.3, 0.14, "sine", 170); // small speakers can't play the low part
    rustle(at, 400, volume * 0.4, 0.06, "lowpass");
}

/** One mahjong tile put down on another or on the table. No two sound quite the same. */
function clack(at: number, volume: number): void {
    const pitch = 0.94 + Math.random() * 0.12;
    tone(at, 2350 * pitch, volume * 0.5, 0.05, "triangle", 1500 * pitch);
    tone(at, 780 * pitch, volume * 0.6, 0.07, "sine", 420);
    rustle(at, 3800 * pitch, volume * 0.8, 0.025);
}

/** Playing cards slapped onto the table. */
function slap(at: number, volume: number): void {
    const pitch = 0.92 + Math.random() * 0.16;
    rustle(at, 1900 * pitch, volume, 0.05);
    rustle(at, 480, volume * 0.8, 0.05, "lowpass");
    tone(at, 210 * pitch, volume * 0.5, 0.07, "sine", 95);
}

/** A wooden piece set down on a wooden board. */
function wood(at: number, volume: number): void {
    const pitch = 0.95 + Math.random() * 0.1;
    tone(at, 540 * pitch, volume, 0.08, "sine", 310);
    tone(at, 1180 * pitch, volume * 0.45, 0.04, "triangle", 900);
    rustle(at, 2400 * pitch, volume * 0.6, 0.02);
}

const sounds: Record<string, (at: number) => void> = {
    dice: (at) => [0, 0.07, 0.13, 0.22, 0.29, 0.4].forEach((t, i) => rustle(at + t, 2200 + (i % 3) * 500, 0.7 - i * 0.07, 0.045)),
    hooves: (at) => [0, 0.06, 0.13].forEach((t, i) => {
        tone(at + t, 300 - i * 30, 0.2, 0.07, "sine", 130);
        rustle(at + t, 900, 0.2, 0.04);
    }),
    boat: (at) => [0, 0.45].forEach((t) => rustle(at + t, 600, 0.35, 0.6, "bandpass", 0.22)),
    coins: (at) => [0, 0.07, 0.16].forEach((t, i) => {
        tone(at + t, 2500 + i * 330, 0.13, 0.22);
        tone(at + t, 4170 + i * 410, 0.07, 0.14);
    }),
    gong: (at) => [[98, 0.5, 2.4], [147, 0.28, 2], [233, 0.22, 1.7], [311, 0.18, 1.4], [523, 0.13, 1], [784, 0.06, 0.6]].forEach(([freq, volume, length]) => tone(at, freq, volume, length, "sine", freq * 0.985)),
    build: (at) => [0, 0.17, 0.34].forEach((t) => {
        tone(at + t, 620, 0.35, 0.08, "triangle", 380);
        rustle(at + t, 1500, 0.4, 0.03);
    }),
    card: (at) => [587.33, 659.25, 880].forEach((freq, i) => pluck(at + i * 0.07, freq, 0.22)),
    event: (at) => { drum(at); drum(at + 0.16, 0.6); drum(at + 0.42); },
    gate: (at) => { drum(at, 0.9); tone(at, 71, 0.4, 0.9, "sawtooth", 48); rustle(at + 0.05, 240, 0.5, 0.5, "lowpass"); },
    tile: (at) => clack(at, 0.5),
    claim: (at) => { clack(at, 0.45); clack(at + 0.07, 0.55); clack(at + 0.15, 0.6); },
    draw: (at) => clack(at, 0.16),
    flower: (at) => { clack(at, 0.25); pluck(at + 0.05, 1046.5, 0.12); },
    riichi: (at) => { clack(at, 0.5); pluck(at + 0.12, 523.25, 0.25); pluck(at + 0.24, 783.99, 0.25); },
    shuffle: (at) => { for (let i = 0; i < 16; i++) clack(at + i * 0.055 + Math.random() * 0.04, 0.12 + Math.random() * 0.16); },
    slap: (at) => slap(at, 0.7),
    slaps: (at) => [0.4, 0.5, 0.7].forEach((volume, i) => slap(at + i * 0.05, volume)),
    bomb: (at) => { drum(at, 0.9); rustle(at, 320, 0.8, 0.7, "lowpass"); rustle(at + 0.03, 1300, 0.35, 0.25); },
    knock: (at) => [0, 0.12].forEach((t) => tone(at + t, 270, 0.26, 0.06, "triangle", 160)),
    bid: (at) => pluck(at, 587.33, 0.2),
    pickup: (at) => { [0, 0.07, 0.14].forEach((t) => rustle(at + t, 2600, 0.3, 0.04)); pluck(at + 0.2, 523.25, 0.2); pluck(at + 0.3, 783.99, 0.2); },
    deal: (at) => { for (let i = 0; i < 13; i++) rustle(at + i * 0.04, 2300 + Math.random() * 900, 0.34 + Math.random() * 0.2, 0.035); },
    few: (at) => { pluck(at, 880, 0.2); pluck(at + 0.12, 880, 0.2); },
    piece: (at) => wood(at, 0.5),
    stone: (at) => { tone(at, 1900, 0.16, 0.025, "triangle", 1500); wood(at, 0.55); },
    pass: (at) => rustle(at, 1500, 0.22, 0.09),
    capture: (at) => { wood(at, 0.7); wood(at + 0.07, 0.35); tone(at, 170, 0.5, 0.12, "sine", 80); },
    flip: (at) => { rustle(at, 1900, 0.28, 0.06); wood(at + 0.09, 0.42); },
    marble: (at) => {
        const pitch = 0.94 + Math.random() * 0.12;
        tone(at, 1450 * pitch, 0.26, 0.07, "sine", 1050);
        tone(at, 3100 * pitch, 0.08, 0.03, "triangle", 2600);
    },
    check: (at) => { drum(at, 0.6); pluck(at + 0.08, 659.25, 0.2); },
    undo: (at) => { rustle(at, 1100, 0.18, 0.16, "bandpass", 0.08); wood(at + 0.14, 0.22); },
    turn: (at) => { pluck(at, 440); pluck(at + 0.13, 659.25); },
    win: (at) => {
        [440, 523.25, 587.33, 659.25, 783.99, 880].forEach((freq, i) => pluck(at + i * 0.13, freq, 0.32));
        sounds.gong(at + 0.78);
    },
    lose: (at) => [659.25, 587.33, 523.25, 440].forEach((freq, i) => pluck(at + i * 0.24, freq, 0.26)),
};

function startFlash(): void {
    if (flashTimer !== undefined) return;
    baseTitle = document.title;
    let marked = true;
    document.title = `● ${attentionLabel}`;
    flashTimer = window.setInterval(() => {
        marked = !marked;
        document.title = marked ? `● ${attentionLabel}` : baseTitle ?? "";
    }, 1000);
}

function stopFlash(): void {
    if (flashTimer === undefined) return;
    window.clearInterval(flashTimer);
    flashTimer = undefined;
    if (baseTitle !== null) document.title = baseTitle;
    baseTitle = null;
}

document.addEventListener("visibilitychange", () => {
    if (!document.hidden) stopFlash();
});

// When the player last dragged a map around, so it isn't pulled out of their hands.
const mapDragged = new WeakMap<HTMLElement, number>();
let mapGlide = 0;

/** Moves the map in the time a lord takes for one step, so the two go together. Smooth scrolling would start afresh at every step and fall behind. */
function glide(view: HTMLElement, left: number, top: number, time: number): void {
    cancelAnimationFrame(mapGlide);
    const x = view.scrollLeft, y = view.scrollTop, start = performance.now();
    const step = (now: number) => {
        const done = Math.min(1, Math.max(0, (now - start) / time));
        view.scrollTo({ left: x + (left - x) * done, top: y + (top - y) * done, behavior: "instant" });
        if (done < 1) mapGlide = requestAnimationFrame(step);
    };
    mapGlide = requestAnimationFrame(step);
}

/** Keeps a ship on its voyage in the middle of the map's window, until it lands or the player takes hold of the map. */
function goAlong(view: HTMLElement, ship: HTMLElement, height: number): void {
    cancelAnimationFrame(mapGlide);
    let x = view.scrollLeft, y = view.scrollTop, before = performance.now();
    const step = (now: number) => {
        if (!ship.isConnected || !ship.classList.contains("is-at-sea")) return;
        const at = getComputedStyle(ship), near = 1 - Math.exp((before - now) / 160);
        before = now;
        x += (Math.min(Math.max(0, parseFloat(at.left) - view.clientWidth / 2), view.scrollWidth - view.clientWidth) - x) * near;
        y += (Math.min(Math.max(0, parseFloat(at.top) - height / 2), view.scrollHeight - view.clientHeight) - y) * near;
        view.scrollTo({ left: x, top: y, behavior: "instant" });
        mapGlide = requestAnimationFrame(step);
    };
    mapGlide = requestAnimationFrame(step);
}

/** Lets a mouse take hold of a map and pull it around, as a finger does. A press that doesn't move is still a click. */
function dragWithMouse(view: HTMLElement): void {
    let from: { id: number; x: number; y: number; left: number; top: number } | null = null, moved = false;
    let last = { x: 0, y: 0, at: 0 }, speed = { x: 0, y: 0 };
    view.addEventListener("dragstart", (e) => e.preventDefault());
    view.addEventListener("pointerdown", (e) => {
        moved = false;
        if (e.pointerType !== "mouse" || e.button !== 0) return;
        if (view.scrollWidth <= view.clientWidth && view.scrollHeight <= view.clientHeight) return;
        from = { id: e.pointerId, x: e.clientX, y: e.clientY, left: view.scrollLeft, top: view.scrollTop };
        last = { x: e.clientX, y: e.clientY, at: performance.now() };
        speed = { x: 0, y: 0 };
    });
    view.addEventListener("pointermove", (e) => {
        if (!from || e.pointerId !== from.id) return;
        if (!(e.buttons & 1)) { end(); return; }
        if (!moved) {
            if (Math.hypot(e.clientX - from.x, e.clientY - from.y) < 5) return;
            moved = true;
            view.setPointerCapture(from.id);
            view.classList.add("is-dragging");
        }
        mapDragged.set(view, Date.now());
        cancelAnimationFrame(mapGlide);
        const now = performance.now(), time = Math.max(1, now - last.at);
        speed = { x: speed.x * 0.6 + (e.clientX - last.x) / time * 0.4, y: speed.y * 0.6 + (e.clientY - last.y) / time * 0.4 };
        last = { x: e.clientX, y: e.clientY, at: now };
        view.scrollTo({ left: from.left + from.x - e.clientX, top: from.top + from.y - e.clientY, behavior: "instant" });
    });
    const end = () => {
        from = null;
        view.classList.remove("is-dragging");
    };
    view.addEventListener("pointerup", (e) => {
        if (from && moved && performance.now() - last.at < 60 && Math.hypot(speed.x, speed.y) > 0.25 && !matchMedia("(prefers-reduced-motion: reduce)").matches) {
            // Let go while moving: it slides on a little.
            let at = performance.now(), { scrollLeft: x, scrollTop: y } = view;
            const slide = (now: number) => {
                const time = Math.min(40, now - at);
                at = now;
                x -= speed.x * time; y -= speed.y * time;
                speed = { x: speed.x * 0.94 ** (time / 16), y: speed.y * 0.94 ** (time / 16) };
                view.scrollTo({ left: x, top: y, behavior: "instant" });
                if (Math.hypot(speed.x, speed.y) > 0.03) mapGlide = requestAnimationFrame(slide);
            };
            mapGlide = requestAnimationFrame(slide);
        }
        if (e.pointerId === from?.id) end();
    });
    view.addEventListener("pointercancel", end);
    // A drag that ends on a city doesn't open it.
    view.addEventListener("click", (e) => {
        if (moved) { e.stopPropagation(); e.preventDefault(); }
        moved = false;
    }, true);
}

// ---- The water of Three Kingdoms Tycoon ---------------------------------------------
// Ripples that run down the rivers, boats on them, waves on the sea and foam that rolls up the shore. Drawn on a canvas that
// covers only the part of the map in sight, about 24 times a second, and not at all while nobody can see it.
// Everything is in the units of the board, 160 by 100.

interface River { x: number[]; y: number[]; half: number[]; yellow: boolean }
interface Ripple { river: River; at: number; lane: number; length: number; speed: number; age: number; life: number; light: boolean; width: number }
interface Wave { x: number; y: number; size: number; age: number; life: number; light: boolean }
/** A ship on a river: its picture, how long it is on the map, and whether it rows. */
interface RiverBoat { river: River; at: number; speed: number; size: number; picture: HTMLImageElement | null; rows: boolean }

/** How see-through the sea picture is, 400 by 250, and three rings of foam at growing distances from the shore. */
/** Fetches a file and tells how much of it has come. Afterwards the browser has it at hand. */
async function fetchWith(url: string, came: (bytes: number) => void): Promise<void> {
    const reader = (await fetch(url)).body?.getReader();
    for (let sum = 0; reader;) {
        const { done, value } = await reader.read();
        if (done) return;
        came(sum += value.length);
    }
}

const rides = new WeakMap<HTMLElement, { way: string; going: Animation }>();

/** Lets a lord on the road follow its bends instead of cutting across. The way is in percent of the map, as TkRoute.Way writes it. */
function rideAlong(token: HTMLElement): void {
    const way = token.dataset.way ?? "", last = rides.get(token);
    if (way === (last?.way ?? "")) return;
    const style = getComputedStyle(token), time = parseFloat(style.transitionDuration) * 1000, board = token.offsetParent as HTMLElement | null;
    // Where the lord is at this moment
    const x = parseFloat(style.left) / (board?.clientWidth || 1) * 100, y = parseFloat(style.top) / (board?.clientHeight || 1) * 100;
    const early = last?.going.playState === "running";
    last?.going.cancel();
    rides.delete(token);
    const n = way.split(" ").map(Number);
    if (!way && early && time > 0) token.animate([{ left: `${x}%`, top: `${y}%` }, { left: token.style.left, top: token.style.top }], { duration: time });
    if (!way || !(time > 0) || n.length < 4) return;
    // Join the road at its nearest point, and only ever go on from there: never back to where the road begins.
    let next = 2, near = Infinity;
    for (let i = 0; i + 3 < n.length; i += 2) {
        const dx = (n[i + 2]! - n[i]!) * 1.6, dy = n[i + 3]! - n[i + 1]!, px = (x - n[i]!) * 1.6, py = y - n[i + 1]!;
        const t = Math.min(1, Math.max(0, (px * dx + py * dy) / (dx * dx + dy * dy || 1))), d = Math.hypot(px - dx * t, py - dy * t);
        if (d < near - 1e-6) { near = d; next = i + 2; }
    }
    const points = [{ x, y }];
    for (let i = next; i + 1 < n.length; i += 2) points.push({ x: n[i]!, y: n[i + 1]! });
    const far = [0];
    for (let i = 1; i < points.length; i++) far.push(far[i - 1]! + Math.hypot((points[i]!.x - points[i - 1]!.x) * 1.6, points[i]!.y - points[i - 1]!.y));
    const all = far[far.length - 1]! || 1;
    const going = token.animate(points.map((p, i) => ({ left: `${p.x}%`, top: `${p.y}%`, offset: far[i]! / all })), { duration: time, easing: token.classList.contains("is-sailing") && !token.classList.contains("is-at-sea") ? "ease-in-out" : "linear" });
    rides.set(token, { way, going });
}

async function readSea(url: string): Promise<{ wet: Uint8Array; foam: HTMLCanvasElement[] } | null> {
    const w = 400, h = 250, image = new Image();
    image.src = url;
    try { await image.decode(); } catch { return null; }
    const small = document.createElement("canvas");
    small.width = w; small.height = h;
    const pen = small.getContext("2d", { willReadFrequently: true })!;
    pen.drawImage(image, 0, 0, w, h);
    const data = pen.getImageData(0, 0, w, h).data, wet = new Uint8Array(w * h), far = new Float32Array(w * h);
    for (let i = 0; i < w * h; i++) { wet[i] = data[i * 4 + 3]! > 127 ? 1 : 0; far[i] = wet[i] ? 1e6 : 0; }
    // The distance from land: once forwards, once backwards.
    const look = (i: number, j: number, d: number) => { if (far[j]! + d < far[i]!) far[i] = far[j]! + d; };
    for (let y = 1; y < h; y++) for (let x = 1; x < w - 1; x++) { const i = y * w + x; look(i, i - 1, 1); look(i, i - w, 1); look(i, i - w - 1, 1.41); look(i, i - w + 1, 1.41); }
    for (let y = h - 2; y >= 0; y--) for (let x = w - 2; x > 0; x--) { const i = y * w + x; look(i, i + 1, 1); look(i, i + w, 1); look(i, i + w + 1, 1.41); look(i, i + w - 1, 1.41); }
    const foam = [1.3, 2.7, 4.3].map((ring, n) => {
        const c = document.createElement("canvas");
        c.width = w; c.height = h;
        const p = c.getContext("2d")!, out = p.createImageData(w, h);
        for (let i = 0; i < w * h; i++) {
            const x = i % w, y = (i - x) / w;
            // Uneven, with gaps, as foam is
            const break_ = 0.4 + 0.35 * Math.sin(x * 0.21 + y * 0.13 + n * 2) + 0.25 * Math.sin(y * 0.31 - x * 0.09 + n);
            const a = Math.max(0, 1 - Math.abs(far[i]! - ring - Math.sin(x * 0.17 + y * 0.23) * 0.5) / 0.95) * Math.max(0, break_);
            out.data.set([255, 252, 240, Math.min(255, a * 255)], i * 4);
        }
        p.putImageData(out, 0, 0);
        return c;
    });
    return { wet, foam };
}

function readRiver(path: SVGPathElement): River {
    const total = path.getTotalLength(), n = Math.max(8, Math.round(total * 2)), width = Number(path.dataset.width) || 1.5;
    const river: River = { x: [], y: [], half: [], yellow: /^true$/i.test(path.dataset.yellow ?? "") };
    for (let i = 0; i <= n; i++) {
        const p = path.getPointAtLength(total * i / n);
        river.x.push(p.x); river.y.push(p.y);
        river.half.push(width / 2 * Math.min(1, 0.03 + i / n * 4));
    }
    return river;
}

/** A point of a river, some way from its middle, and the direction the water runs there. */
function onRiver(r: River, at: number, lane: number): [number, number, number, number] {
    const i = Math.min(r.x.length - 2, Math.max(0, Math.floor(at))), t = at - i;
    const dx = r.x[i + 1]! - r.x[i]!, dy = r.y[i + 1]! - r.y[i]!, d = Math.hypot(dx, dy) || 1, off = lane * r.half[i]!;
    return [r.x[i]! + dx * t - dy / d * off, r.y[i]! + dy * t + dx / d * off, dx / d, dy / d];
}

function drawBoat(p: CanvasRenderingContext2D, boat: RiverBoat, time: number): void {
    const { picture, size } = boat;
    if (!picture?.complete || !picture.naturalWidth) return;
    const [x, y, dx] = onRiver(boat.river, boat.at, 0.1), left = dx * boat.speed < 0, end = boat.river.x.length - 1;
    // In the measures of its picture, with the water line (88% down) on the river
    const scale = size / picture.naturalWidth, w = picture.naturalWidth, h = picture.naturalHeight, line = h * 0.88;
    p.save();
    p.globalAlpha = Math.max(0, Math.min(1, boat.at / 12 - 1.5, (end - boat.at) / 10));
    p.translate(x, y + size * 0.12);
    p.scale(left ? -scale : scale, scale);
    // Its wake
    p.strokeStyle = "rgba(255,252,238,.75)"; p.lineWidth = w * 0.016; p.lineCap = "round";
    p.beginPath();
    for (const k of [0, 1]) { const far = w * (0.5 + k * 0.13 + Math.sin(time * 3 + k) * 0.02); p.moveTo(-w * 0.4, k * 10); p.quadraticCurveTo(-far, 14 + k * 8, -far - w * 0.13, 4 + k * 20); }
    p.stroke();
    p.rotate(Math.sin(time * 1.9 + size * 9) * 0.025);
    p.drawImage(picture, -w / 2, -line);
    if (boat.rows) {
        // All oars together: forward through the air, back through the water
        const sweep = Math.sin(time * 2.6) * 20, lift = Math.max(0, Math.cos(time * 2.6)) * 9;
        for (const [color, width] of [["#2c1d10", 7], ["#c0935a", 4]] as const) {
            p.strokeStyle = color; p.lineWidth = width;
            p.beginPath();
            for (let i = 0; i < 9; i++) { const at = 88 + 32 * i - w / 2; p.moveTo(at, 240 - line); p.lineTo(at - 12 + sweep, 306 - line - lift); }
            p.stroke();
        }
    }
    p.restore();
}

// ---- Mahjong tiles ------------------------------------------------------------------
// The four mahjong tables are redrawn after every move. By comparing the table with how it was before, this finds
// what has just been thrown, claimed or drawn, moves that tile from where it came from, and plays the sound.

interface TableState {
    wall: number; wins: number; mine: number; riichi: number; flowers: number;
    /** Tiles thrown and tiles in claimed sets, for the bottom, right, top and left player. */
    ponds: number[]; melds: number[];
    drawn: boolean;
    /** Where the chosen (or drawn) tile in the hand is, and where the latest thrown tile lies. */
    chosen: DOMRect | null; thrown: DOMRect | null;
}

const places = ["bottom", "right", "top", "left"];
const pondOf = (table: Element, i: number) => table.querySelector(`.mj-pond.pond-${places[i]}`);
const meldsOf = (table: Element, i: number) => table.querySelector(i === 0 ? ".mj-melds.mine" : `.mj-opp.pos-${places[i]} .mj-melds`);

function readTable(table: Element, state: HTMLElement): TableState {
    const chosen = table.querySelector(".mj-hand .is-selected") ?? table.querySelector(".mj-hand .is-drawn");
    return {
        wall: Number(state.dataset.wall), wins: Number(state.dataset.wins), mine: Number(state.dataset.mine), riichi: Number(state.dataset.riichi),
        flowers: table.querySelectorAll(".tw-flowers .mj-tile").length,
        ponds: places.map((_, i) => pondOf(table, i)?.childElementCount ?? 0),
        melds: places.map((_, i) => meldsOf(table, i)?.querySelectorAll(".mj-tile").length ?? 0),
        drawn: table.querySelector(".mj-hand .is-drawn") !== null,
        chosen: chosen?.getBoundingClientRect() ?? null,
        thrown: table.querySelector(".mj-pond .is-highlight")?.getBoundingClientRect() ?? null,
    };
}

const FLIGHT = 230;

/** Moves a copy of the tile (or playing card) from there to its place, above everything else; the tile itself shows when it lands. */
function fly(tile: Element | null | undefined, from: DOMRect | null | undefined, grown: boolean = true, wait: number = 0): void {
    const to = tile?.getBoundingClientRect();
    if (!tile || !from?.width || !to?.width) return;
    const copy = tile.cloneNode(true) as HTMLElement;
    copy.classList.add("mj-flying");
    copy.classList.remove("is-highlight");
    copy.setAttribute("aria-hidden", "true");
    copy.removeAttribute("title");
    // A tile laid sideways (riichi) is measured as it lies; the copy flies upright.
    const width = Math.min(to.width, to.height);
    copy.style.setProperty("--tw", `${width}px`);
    copy.style.setProperty("--cw", `${width}px`);
    copy.style.left = `${to.left + (to.width - width) / 2}px`;
    copy.style.top = `${to.top}px`;
    document.body.append(copy);
    const x = from.left + from.width / 2 - to.left - to.width / 2, y = from.top + from.height / 2 - to.top - to.height / 2;
    // From the hand or the table the tile starts at the size it had there; from a player's name plate, at its own.
    const size = grown ? Math.min(2.6, Math.max(0.7, Math.min(from.width, from.height) / width)) : 1;
    tile.animate([{ opacity: 0 }, { opacity: 0 }], FLIGHT + wait);
    const flight = copy.animate([{ transform: `translate(${x}px, ${y}px) scale(${size})` }, { transform: "none" }], { duration: FLIGHT, delay: wait, fill: "backwards", easing: "cubic-bezier(.25,.7,.35,1)" });
    flight.onfinish = flight.oncancel = () => copy.remove();
    window.setTimeout(() => copy.remove(), FLIGHT * 3 + wait);   // in case the browser stops drawing
}

function showMoves(table: Element, was: TableState, now: TableState): void {
    if (document.hidden) return;
    const still = matchMedia("(prefers-reduced-motion: reduce)").matches;
    const heard: string[] = [];

    if (now.wall > was.wall) {
        heard.push("shuffle");
        if (!still) table.querySelectorAll(".mj-hand .mj-tile").forEach((tile, i) =>
            tile.animate([{ opacity: 0, translate: "0 -18px" }, { opacity: 1, translate: "0 0" }], { duration: 220, delay: i * 35, easing: "ease-out", fill: "backwards" }));
    } else {
        for (let i = 0; i < 4; i++) {
            if (now.melds[i] > was.melds[i]) {
                heard.push("claim");
                const sets = meldsOf(table, i);
                const set = sets?.lastElementChild;
                if (still || !set) continue;
                if (now.melds[i] - was.melds[i] > 1) fly(set.querySelector(".is-claimed"), was.thrown);
                set.animate([{ scale: 1.3 }, { scale: 1 }], { duration: 320, easing: "ease-out" });
            }
        }
        for (let i = 0; i < 4; i++) {
            if (now.ponds[i] <= was.ponds[i]) continue;
            heard.push(now.riichi > was.riichi ? "riichi" : "tile");
            if (still) continue;
            const tile = pondOf(table, i)?.lastElementChild;
            if (i === 0 && was.chosen) fly(tile, was.chosen);
            else fly(tile, table.querySelector(i === 0 ? ".mj-hand" : `.mj-opp.pos-${places[i]} .mj-plate`)?.getBoundingClientRect(), false);
        }
        if (now.flowers > was.flowers) heard.push("flower");
        if (now.drawn && (!was.drawn || now.wall < was.wall)) {
            heard.push("draw");
            if (!still) table.querySelector(".mj-hand .is-drawn")?.animate([{ opacity: 0, translate: "0 -22px" }, { opacity: 1, translate: "0 0" }], { duration: 200, easing: "ease-out" });
        }
    }
    if (now.wins > was.wins) heard.push(now.mine > was.mine ? "win" : "gong");
    // A thrown tile is heard as it lands.
    if (heard.length) window.setTimeout(() => window.gameweb.play(heard), still ? 0 : FLIGHT - 70);
}

// ---- Playing cards ------------------------------------------------------------------
// Big Two, Tiến lên, Run Fast, Dou Dizhu, Guandan and Tractor, in the same way: cards fly from the hand (or another player's cards) to the table.
// Colour, rank and suit are in each card's label, so the cards that have come or gone can be told by it.

interface CardState {
    turn: number; deal: string; lord: string; bid: string; end: string; live: boolean;
    /** Cards in my hand and where they are; what each player has on the table; players about to go out. */
    hand: Map<string, DOMRect>; plays: string[]; low: number;
}

const playOf = (table: Element, place: string) => table.querySelector(place === "bottom" ? ".ddz-played.mine .ddz-play" : `.ddz-opp.pos-${place} .ddz-play`);
const labelOf = (card: Element) => card.getAttribute("aria-label") ?? "";

function readCards(table: Element, state: HTMLElement): CardState {
    const data = state.dataset;
    return {
        turn: Number(data.turn), deal: data.deal ?? "", lord: data.lord ?? "", bid: data.bid ?? "", end: data.end ?? "", live: data.live === "1",
        hand: new Map([...table.querySelectorAll(".ddz-hand .ddz-card")].map((card) => [labelOf(card), card.getBoundingClientRect()])),
        plays: places.map((place) => [...(playOf(table, place)?.querySelectorAll(".ddz-card") ?? [])].map(labelOf).join()),
        low: table.querySelectorAll(".ddz-count.is-low, .bt-last-card").length,
    };
}

function showCards(table: Element, was: CardState, now: CardState): void {
    if (document.hidden || now.turn === was.turn) return;
    const still = matchMedia("(prefers-reduced-motion: reduce)").matches;
    const heard: string[] = [];
    // The turn counter starts again with a new match.
    const dealt = now.live && (now.deal !== was.deal || now.turn < was.turn);
    const arrive = (cards: Element[], step: number) => {
        if (!still) cards.forEach((card, i) => card.animate([{ opacity: 0, translate: "0 -20px" }, { opacity: 1, translate: "0 0" }], { duration: 220, delay: i * step, easing: "ease-out", fill: "backwards" }));
    };
    let landing = 0;

    if (dealt) {
        heard.push("deal");
        arrive([...table.querySelectorAll(".ddz-hand .ddz-card")], 25);
    } else if (now.lord !== was.lord) {
        heard.push("pickup");
        arrive([...table.querySelectorAll(".ddz-hand .ddz-card")].filter((card) => !was.hand.has(labelOf(card))), 90);
    } else {
        places.forEach((place, i) => {
            if (!now.plays[i] || now.plays[i] === was.plays[i]) return;
            const play = playOf(table, place)!;
            const cards = [...play.querySelectorAll(".ddz-card")];
            heard.push(play.classList.contains("is-bomb") ? "bomb" : cards.length > 2 ? "slaps" : "slap");
            if (still) return;
            const pile = table.querySelector(`.ddz-opp.pos-${place} .ddz-backs .ddz-card`) ?? table.querySelector(`.ddz-opp.pos-${place} .ddz-plate`);
            cards.forEach((card, n) => fly(card, place === "bottom" ? was.hand.get(labelOf(card)) : pile?.getBoundingClientRect(), place === "bottom", n * 18));
            landing = FLIGHT - 70;
        });
        // The last cards of a deal aren't shown on the table, because the result covers it.
        if (now.end && !was.end && !heard.length) heard.push("slap");
        if (now.live && !heard.length) heard.push(now.bid !== was.bid ? "bid" : "knock");
        if (now.live && now.low > was.low) heard.push("few");
    }
    if (now.end && !was.end) heard.push(now.end);
    if (heard.length) window.setTimeout(() => window.gameweb.play(heard), landing);
}

// ---- Chinese Poker ------------------------------------------------------------------
// Nobody takes turns here: cards move between my own rows, players finish one after another, and then the rows are turned over.

interface RowState { round: number; live: boolean; done: number; mine: boolean; moved: number; swept: boolean; end: string; cards: Map<string, DOMRect> }

function readRows(table: Element, state: HTMLElement): RowState {
    const data = state.dataset;
    return {
        round: Number(data.round), live: data.live === "1", done: Number(data.done), mine: data.mine === "1", moved: Number(data.moved),
        swept: data.swept === "1", end: data.end ?? "",
        cards: new Map([...table.querySelectorAll(".cp-card .ddz-card")].map((card) => [labelOf(card), card.getBoundingClientRect()])),
    };
}

/** When each row and then the points appear at the showdown, as in chinesepoker.css. */
const ROW_SHOWN = [100, 800, 1500], POINTS_SHOWN = 2100;

function showRows(table: Element, was: RowState, now: RowState): void {
    if (document.hidden) return;
    const still = matchMedia("(prefers-reduced-motion: reduce)").matches;
    const cards = [...table.querySelectorAll(".cp-card .ddz-card")];
    if (now.live && (!was.live || now.round !== was.round)) {
        window.gameweb.play(["deal"]);
        if (!still) cards.forEach((card, i) => card.animate([{ opacity: 0, translate: "0 -20px" }, { opacity: 1, translate: "0 0" }], { duration: 220, delay: i * 25, easing: "ease-out", fill: "backwards" }));
    } else if (now.end && !was.end) {
        if (!still) ROW_SHOWN.forEach((wait) => window.setTimeout(() => window.gameweb.play(["slaps"]), wait));
        window.setTimeout(() => window.gameweb.play(now.swept ? ["bomb", now.end] : [now.end]), still ? 0 : POINTS_SHOWN);
    } else if (now.mine && !was.mine) {
        window.gameweb.play(["slaps"]);
    } else if (now.live && now.done > was.done) {
        window.gameweb.play(["knock"]);
    } else if (now.moved > was.moved) {
        window.gameweb.play([[...now.cards].filter(([name, at]) => Math.abs((was.cards.get(name)?.top ?? at.top) - at.top) > 20).length > 2 ? "slaps" : "slap"]);
        if (still) return;
        cards.forEach((card) => {
            const from = was.cards.get(labelOf(card)), to = card.getBoundingClientRect();
            if (!from || Math.abs(from.left - to.left) + Math.abs(from.top - to.top) < 2) return;
            card.animate([{ translate: `${from.left - to.left}px ${from.top - to.top}px` }, { translate: "0 0" }], { duration: 200, easing: "cubic-bezier(.25,.7,.35,1)" });
        });
    }
}

// ---- Board games: Xiangqi, Dark Chess, Jungle Chess, Chinese Checkers -------------------
// The boards slide the pieces themselves (in their CSS); this adds the sound of a piece landing.
// Marbles are the exception: they hop along their path here, one jump after another.

interface BoardState { game: string; moves: number; captured: boolean; check: boolean; end: string; sound: string; path: string }

function readBoard(state: HTMLElement): BoardState {
    const data = state.dataset;
    return { game: data.game ?? "", moves: Number(data.moves), captured: data.captured === "1", check: data.check === "1", end: data.end ?? "", sound: data.sound ?? "", path: data.path ?? "" };
}

const SLIDE = 330;   // most of the way through the slide, when the piece looks as if it has arrived

function soundBoard(was: BoardState, now: BoardState): void {
    if (document.hidden || now.game !== was.game) return;
    const heard: string[] = [];
    const moved = now.moves > was.moves;
    if (moved && !now.path) heard.push(now.captured ? "capture" : now.sound || "piece");
    else if (now.moves < was.moves) heard.push("undo");
    if (moved && now.check) heard.push("check");
    if (now.end && !was.end) heard.push(now.end);
    const still = !moved || matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (heard.length) window.setTimeout(() => window.gameweb.play(heard), still ? 0 : now.path ? hopTime(now.path) * hops(now.path) : now.sound === "flip" ? 90 : now.sound === "stone" || now.sound === "pass" ? 0 : SLIDE);
}

/** A marble's path is where it has been, as seen from where it is now, in holes: "-2,0;-1,1.73;0,0". */
const hops = (path: string): number => path.split(";").length - 1;
/** Milliseconds for each hop: long runs go a little faster. */
const hopTime = (path: string): number => hops(path) === 1 ? 260 : Math.max(130, Math.min(210, 1500 / hops(path)));

function hopMarble(state: HTMLElement, was: BoardState, now: BoardState): void {
    if (document.hidden || !now.path || now.game !== was.game || now.moves <= was.moves) return;
    const count = hops(now.path), each = hopTime(now.path);
    const reduced = matchMedia("(prefers-reduced-motion: reduce)").matches;
    const marble = state.parentElement?.querySelector<HTMLElement>(".cc-marble.is-moved");
    const hole = marble?.parentElement?.clientWidth ?? 0;
    if (marble && !reduced) {
        const at = now.path.split(";").map((p) => p.split(",").map((n) => Number(n) * hole) as [number, number]);
        const frames: Keyframe[] = [];
        at.forEach(([x, y], i) => {
            frames.push({ transform: `translate(${x}px, ${y}px)`, offset: i / count });
            const next = at[i + 1];
            // Higher in the middle of each jump, so it looks bigger; a single step may be a slide.
            if (next) frames.push({ transform: `translate(${(x + next[0]) / 2}px, ${(y + next[1]) / 2}px) scale(1.22)`, offset: (i + 0.5) / count });
        });
        marble.animate(frames, { duration: count * each });
    }
    for (let i = 1; i <= (reduced ? 1 : count); i++)
        window.setTimeout(() => window.gameweb.play(["marble"]), reduced ? 0 : i * each - 30);
}

window.gameweb = {
    identity(guestPrefix: string = "Guest"): Identity {
        let id = read(ID_KEY);
        if (!id) {
            id = memoryId ?? newId();
            memoryId = id;
            write(ID_KEY, id);
        }
        let name = read(NAME_KEY);
        if (!name) {
            name = `${guestPrefix} ${Math.floor(1000 + Math.random() * 9000)}`;
            write(NAME_KEY, name);
        }
        return { id, name };
    },

    setName(name: string): void {
        write(NAME_KEY, name.trim().slice(0, 20));
    },

    async copy(text: string): Promise<boolean> {
        if (!navigator.clipboard) return false;
        try {
            await navigator.clipboard.writeText(text);
            return true;
        } catch {
            return false;
        }
    },

    canShare(): boolean {
        return typeof navigator.share === "function";
    },

    origin(): string {
        return location.origin;
    },

    select(elementId: string): void {
        const el = document.getElementById(elementId);
        if (el instanceof HTMLInputElement) el.select();
    },

    attention(needed: boolean, label: string): void {
        const wasNeeded = attentionNeeded;
        attentionNeeded = needed;
        attentionLabel = label;
        if (!needed) {
            stopFlash();
            return;
        }
        if (!wasNeeded && document.hidden) {
            startFlash();
            chime();
        }
    },

    soundEnabled(): boolean {
        return read(SOUND_KEY) !== "off";
    },

    /** Mahjong Solitaire has a layout of its own for these. */
    uprightPhone(): boolean {
        return matchMedia("(max-width: 600px) and (orientation: portrait)").matches;
    },

    /** Small per-browser preferences, such as letter pieces in Xiangqi. */
    getPref(key: string): string | null {
        return read("gw.pref." + key);
    },

    setPref(key: string, value: string): void {
        write("gw.pref." + key, value);
    },

    /** Takes on the signed-in account's settings, quietly (no test chime). */
    syncPrefs(soundOn: boolean, letters: boolean | null): void {
        write(SOUND_KEY, soundOn ? "on" : "off");
        if (letters !== null) write("gw.pref.xq.letters", letters ? "1" : "0");
    },

    /** Three Kingdoms Tycoon: scrolls the map so the lord whose turn it is can be seen above the panel. */
    followMap(view: HTMLElement | null, jump: boolean, mine: boolean): void {
        if (!view) return;
        if (!mapDragged.has(view)) {
            mapDragged.set(view, 0);
            const dragged = () => { mapDragged.set(view, Date.now()); cancelAnimationFrame(mapGlide); };
            view.addEventListener("touchmove", dragged, { passive: true });
            view.addEventListener("wheel", dragged, { passive: true });
            dragWithMouse(view);
            // At once when a lord sets off. Waiting for this function to be called again takes a trip to the server and back,
            // and until then the lord would cut across, to be pulled back onto the road afterwards.
            new MutationObserver((changes) => new Set(changes.map((c) => c.target as HTMLElement)).forEach(rideAlong))
                .observe(view, { subtree: true, attributes: true, attributeFilter: ["data-way"] });
            view.querySelectorAll<HTMLElement>(".tk-token").forEach(rideAlong);
        }
        const board = view.firstElementChild as HTMLElement | null;
        const token = view.querySelector<HTMLElement>(".tk-token.is-turn");
        // The whole map has nothing to scroll.
        if (!board || !token || (view.scrollWidth <= view.clientWidth && view.scrollHeight <= view.clientHeight)) return;
        if (!jump && !mine && Date.now() - (mapDragged.get(view) ?? 0) < 4000) return;
        // Where the lord is going, not where the moving token is just now.
        const x = parseFloat(token.style.left) / 100 * board.offsetWidth, y = parseFloat(token.style.top) / 100 * board.offsetHeight;
        const box = view.getBoundingClientRect();
        // The panel lies over the bottom of the map, except on a phone held sideways, where it is beside it.
        const dock = document.querySelector(".tk-dock")?.getBoundingClientRect();
        const panel = dock && dock.left < box.right - 8 ? dock.top : box.bottom;
        const height = Math.max(120, Math.min(box.bottom, panel) - box.top);
        const still = jump || matchMedia("(prefers-reduced-motion: reduce)").matches;
        const left = Math.min(Math.max(0, x - view.clientWidth / 2), view.scrollWidth - view.clientWidth);
        const top = Math.min(Math.max(0, y - height / 2), view.scrollHeight - view.clientHeight);
        if (!still && token.classList.contains("is-at-sea")) goAlong(view, token, height);
        else glide(view, left, top, still ? 1 : view.closest(".is-fast") ? 220 : 420);
    },

    /** Three Kingdoms Tycoon: fetches the pictures of the map while the bar fills. Done when all are there, or after 20 seconds: whatever is missing then comes later. */
    async loadMap(view: HTMLElement | null, bar: HTMLElement | null): Promise<void> {
        if (!view) return;
        const phone = matchMedia("(max-width: 700px), (max-height: 520px)");
        const images = [...view.querySelectorAll("img")], maps = images.filter((i) => i.dataset.wide), small = images.filter((i) => !i.dataset.wide);
        const pick = (i: HTMLImageElement) => (phone.matches ? i.dataset.phone : i.dataset.wide)!;
        const SMALL = 30000, came = maps.map(() => 0), sizes = maps.map((i) => Number(phone.matches ? i.dataset.phoneSize : i.dataset.wideSize) || 1e6);
        let ready = 0;
        const sum = (n: number[]) => n.reduce((a, b) => a + b, 0), total = sum(sizes) + small.length * SMALL;
        const show = () => bar?.style.setProperty("--done", `${Math.min(100, (sum(came) + ready * SMALL) / total * 100).toFixed(1)}%`);
        const jobs = maps.map(async (image, n) => {
            const url = pick(image);
            try {
                await fetchWith(url, (bytes) => { came[n] = Math.min(bytes, sizes[n]!); show(); });
            } catch {
                // The picture itself may still come.
            }
            image.src = url;
            // A page that is not being shown may never decode its pictures: then open the game without waiting for it.
            await Promise.race([image.decode().catch(() => undefined), new Promise((late) => setTimeout(late, 2000))]);
            came[n] = sizes[n]!;
            show();
        });
        for (const image of small) {
            image.loading = "eager";
            jobs.push((image.complete ? Promise.resolve() : new Promise<void>((done) => { image.onload = image.onerror = () => done(); })).then(() => { ready++; show(); }));
        }
        // A window made larger gets the large pictures, once they are there. The other way round nothing is missing.
        phone.addEventListener("change", () => maps.forEach((i) => {
            if (phone.matches || !i.isConnected) return;
            const large = new Image(), url = pick(i);
            large.src = url;
            large.decode().then(() => { i.src = url; }, () => undefined);
        }));
        await Promise.race([Promise.all(jobs), new Promise((late) => setTimeout(late, 20000))]);
        // Long enough to see the bar full.
        await new Promise((done) => setTimeout(done, 300));
    },

    /** Three Kingdoms Tycoon: from now on the water on the map moves. */
    moveWater(canvas: HTMLCanvasElement | null): void {
        const board = canvas?.parentElement, view = board?.parentElement, pen = canvas?.getContext("2d");
        if (!canvas || !board || !view || !pen) return;
        const rivers = [...board.querySelectorAll<SVGPathElement>(".tk-current")].map(readRiver);
        const between = (a: number, b: number) => a + Math.random() * (b - a);
        const ripples: Ripple[] = [], waves: Wave[] = [], boats: RiverBoat[] = [];
        const ripple = (river: River): Ripple => {
            const lane = between(-0.82, 0.82), light = Math.random() < 0.68;
            return { river, at: between(0, river.x.length - 3), lane, length: between(1.5, 6), speed: between(3.4, 5.4) * (1.15 - lane * lane * 0.7), age: 0, life: between(1.6, 4), light, width: light ? between(0.06, 0.15) : between(0.05, 0.09) };
        };
        for (const river of rivers) {
            const count = Math.round(river.x.length * Math.max(...river.half) * 0.75);
            for (let i = 0; i < count; i++) { const r = ripple(river); r.age = between(0, r.life); ripples.push(r); }
        }
        const [yellow, yangtze] = rivers;
        const ship = (name: string) => board.querySelector<HTMLImageElement>(`.tk-boat.is-${name} img`);
        const sets = (river: River | undefined, at: number, speed: number, size: number, name: string) => { if (river) boats.push({ river, at, speed, size, picture: ship(name), rows: name === "attack" }); };
        sets(yangtze, 60, 1.5, 4.6, "attack");
        sets(yangtze, 200, -0.9, 3.5, "cargo");
        sets(yangtze, 150, 1.2, 3.1, "cargo");
        sets(yellow, 170, 1, 3.1, "cargo");

        let sea: Awaited<ReturnType<typeof readSea>> = null;
        const isSea = (x: number, y: number) => x > 0 && y > 0 && x < 160 && y < 100 && !!sea?.wet[Math.floor(y * 2.5) * 400 + Math.floor(x * 2.5)];
        const wave = (): Wave | null => {
            for (let i = 0; i < 40; i++) {
                const x = between(92, 159), y = between(1, 99);
                if (isSea(x - 3, y) && isSea(x + 2, y) && isSea(x, y - 1.5) && isSea(x, y + 1)) return { x, y, size: between(0.7, 1.5), age: 0, life: between(3, 6.5), light: Math.random() < 0.7 };
            }
            return null;
        };

        const still = matchMedia("(prefers-reduced-motion: reduce)");
        let before = 0, box = "", seen = true;
        const draw = (step: number, time: number) => {
            // The canvas covers what is in sight and a little around it. It lies on the board, so it goes along with it between two drawings.
            const v = view.getBoundingClientRect(), b = board.getBoundingClientRect(), all = board.clientWidth, tall = board.clientHeight, edge = 90;
            const left = Math.max(0, Math.floor(v.left - b.left) - edge), top = Math.max(0, Math.floor(v.top - b.top) - edge);
            const width = Math.min(all, Math.ceil(v.right - b.left) + edge) - left, height = Math.min(tall, Math.ceil(v.bottom - b.top) + edge) - top;
            if (width < 10 || height < 10) return;
            const ratio = Math.min(1.5, devicePixelRatio || 1), place = [left, top, width, height, ratio].join();
            if (place !== box) {
                box = place;
                canvas.style.cssText = `left:${left}px;top:${top}px;width:${width}px;height:${height}px`;
                const w = Math.round(width * ratio), h = Math.round(height * ratio);
                if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
            }
            const unit = all / 160, x0 = left / unit - 4, x1 = (left + width) / unit + 4, y0 = top / unit - 4, y1 = (top + height) / unit + 4;
            pen.setTransform(1, 0, 0, 1, 0, 0);
            pen.clearRect(0, 0, canvas.width, canvas.height);
            pen.setTransform(unit * ratio, 0, 0, unit * ratio, -left * ratio, -top * ratio);
            pen.lineCap = "round";

            if (sea) {
                // Three rings of foam, each brightest after the one further out: waves that roll in.
                sea.foam.forEach((ring, n) => {
                    pen.globalAlpha = 0.1 + 0.75 * Math.max(0, Math.sin(time * 1.25 + n * 1.35)) ** 1.6;
                    pen.drawImage(ring, 0, 0, 160, 100);
                });
                for (let i = 0; i < waves.length; i++) {
                    let w = waves[i]!;
                    w.age += step;
                    if (w.age > w.life) { const next = wave(); if (!next) continue; w = waves[i] = next; }
                    const x = w.x - w.age * 0.42, y = w.y + Math.sin(w.age * 1.3) * 0.12, s = w.size;
                    if (x < x0 || x > x1 || y < y0 || y > y1) continue;
                    pen.globalAlpha = Math.sin(Math.PI * w.age / w.life) * (w.light ? 0.85 : 0.5);
                    pen.strokeStyle = w.light ? "#fdfbee" : "#2f5a62";
                    pen.lineWidth = w.light ? 0.15 : 0.1;
                    pen.beginPath();
                    pen.moveTo(x - s * 1.5, y); pen.quadraticCurveTo(x - s * 0.75, y - s * 0.75, x, y); pen.quadraticCurveTo(x + s * 0.7, y - s * 0.7, x + s * 1.4, y + s * 0.05);
                    if (w.light) { pen.moveTo(x - s * 0.75, y + s * 0.18); pen.quadraticCurveTo(x, y - s * 0.32, x + s * 0.7, y + s * 0.2); }
                    pen.stroke();
                }
            }

            for (let i = 0; i < ripples.length; i++) {
                let r = ripples[i]!;
                r.age += step;
                r.at += r.speed * step * 2;
                const end = r.river.x.length - 2 - r.length * 2;
                if (r.age > r.life || r.at > end) { r = ripples[i] = ripple(r.river); r.at = Math.min(r.at, end); }
                const [x, y] = onRiver(r.river, r.at, r.lane);
                if (x < x0 - 6 || x > x1 + 6 || y < y0 - 6 || y > y1 + 6) continue;
                // Hardly any at the spring, where the river comes out of the hills, and at the mouth
                pen.globalAlpha = Math.sin(Math.PI * r.age / r.life) * (r.light ? 0.9 : 0.5) * Math.min(1, Math.max(0, r.at - 3) / 16, Math.max(0, end - r.at) / 14);
                pen.strokeStyle = r.light ? (r.river.yellow ? "#fbe6b6" : "#f4fbf4") : r.river.yellow ? "#6a4116" : "#2c525b";
                pen.lineWidth = r.width;
                pen.beginPath();
                pen.moveTo(x, y);
                for (let k = 1; k <= r.length * 2; k++) {
                    const p = onRiver(r.river, r.at + k, r.lane + Math.sin(r.at * 0.5 + k * 0.9) * 0.07);
                    pen.lineTo(p[0], p[1]);
                }
                pen.stroke();
            }
            for (const boat of boats) {
                boat.at += boat.speed * step * 2;
                const end = boat.river.x.length - 1;
                if (boat.at > end) boat.at = 18; else if (boat.at < 18) boat.at = end;
                drawBoat(pen, boat, time);
            }
            pen.globalAlpha = 1;
        };
        const frame = (now: number) => {
            if (!canvas.isConnected) { watcher.disconnect(); return; }
            requestAnimationFrame(frame);
            if (!seen || now - before < 40) return;
            const step = Math.min(0.1, (now - before) / 1000);
            before = now;
            if (still.matches) {
                // No movement: drawn again only when another part of the map comes into sight.
                const v = view.getBoundingClientRect(), b = board.getBoundingClientRect(), at = [v.left - b.left, v.top - b.top, v.width, v.height, b.width, !!sea].join();
                if (at !== stillAt) { stillAt = at; draw(0, 1); }
                return;
            }
            draw(step, now / 1000);
        };
        let stillAt = "";
        const watcher = new IntersectionObserver((entries) => { seen = entries[entries.length - 1]!.isIntersecting; });
        watcher.observe(view);
        requestAnimationFrame(frame);
        if (canvas.dataset.sea) void readSea(canvas.dataset.sea).then((read) => {
            sea = read;
            for (let i = 0; i < 75; i++) { const w = wave(); if (w) { w.age = between(0, w.life); waves.push(w); } }
        });
    },

    /** Game sounds, one shortly after the other. Quiet in the background, where only the "your turn" chime is wanted. */
    play(names: string[]): void {
        if (!audio || document.hidden || read(SOUND_KEY) === "off") return;
        // A phone call or a locked screen puts the sound to sleep. Whatever comes while it wakes up is left out, not saved up.
        if (audio.state !== "running") {
            void audio.resume().catch(() => undefined);
            if (audio.state === "suspended" && audio.currentTime > 0) return;
        }
        names.forEach((name, i) => sounds[name]?.(audio!.currentTime + 0.01 + i * 0.22));
    },

    /** Mahjong tables: from now on, tiles move and sound when they are played. The state element lies inside the table. */
    watchTiles(state: HTMLElement | null): void {
        const table = state?.closest(".mj-tiles");
        if (!state || !table) return;
        let was = readTable(table, state);
        const watcher = new MutationObserver(() => {
            if (!table.isConnected) {
                watcher.disconnect();
                return;
            }
            const now = readTable(table, state);
            showMoves(table, was, now);
            was = now;
        });
        watcher.observe(table, { subtree: true, childList: true, attributes: true, attributeFilter: ["class", "data-wall", "data-wins", "data-riichi"] });
    },

    /** Big Two and Dou Dizhu: from now on, cards move and sound when they are played. The state element lies inside the table. */
    watchCards(state: HTMLElement | null): void {
        const table = state?.closest<HTMLElement>(".ddz-table");
        if (!state || !table) return;
        table.dataset.moving = "";   // the plain fade-in of doudizhu.css is no longer needed
        let was = readCards(table, state);
        // Cards picked or a page scrolled since the last move: see where they are just before they are played.
        const look = () => { was = readCards(table, state); };
        table.addEventListener("pointerdown", look, true);
        table.addEventListener("keydown", look, true);
        new MutationObserver(() => {
            const now = readCards(table, state);
            showCards(table, was, now);
            was = now;
        }).observe(state, { attributes: true });
    },

    /** Chinese Poker: the same for its rows. */
    watchRows(state: HTMLElement | null): void {
        const table = state?.closest<HTMLElement>(".cp-table");
        if (!state || !table) return;
        let was = readRows(table, state);
        // Cards picked or a page scrolled since the last move: see where they are just before they are moved.
        const look = () => { was = readRows(table, state); };
        table.addEventListener("pointerdown", look, true);
        table.addEventListener("keydown", look, true);
        new MutationObserver(() => {
            const now = readRows(table, state);
            showRows(table, was, now);
            was = now;
        }).observe(state, { attributes: true });
    },

    /** The board games: from now on, moves can be heard. */
    watchBoard(state: HTMLElement | null): void {
        if (!state) return;
        let was = readBoard(state);
        new MutationObserver(() => {
            const now = readBoard(state);
            hopMarble(state, was, now);
            soundBoard(was, now);
            was = now;
        }).observe(state, { attributes: true });
    },

    /** A board seen close up on a phone: opens on this player's side, then keeps what matters (.is-follow) in view. */
    followBoard(view: HTMLElement | null, opened: boolean): void {
        if (!view || view.scrollWidth <= view.clientWidth + 2) return;
        const mark = view.querySelector<SVGElement>(".is-follow");
        if (opened) view.scrollTo((view.scrollWidth - view.clientWidth) / 2, view.scrollHeight);
        if (!mark) return;
        const box = mark.getBoundingClientRect(), around = view.getBoundingClientRect(), edge = 12;
        if (box.left >= around.left + edge && box.right <= around.right - edge && box.top >= around.top + edge && box.bottom <= around.bottom - edge) return;
        view.scrollBy({
            left: box.left + box.width / 2 - around.left - around.width / 2, top: box.top + box.height / 2 - around.top - around.height / 2,
            behavior: opened || matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth",
        });
    },

    setSound(on: boolean): void {
        write(SOUND_KEY, on ? "on" : "off");
        if (on) {
            unlockAudio();
            chime(); // let the player hear what it sounds like
        }
    },
};

// ---- Header drop-downs --------------------------------------------------------------
// Native details provide click and keyboard activation. Mouse users can also hover over a game group.

const headerMenu = "details.nav-category, details.nav-menu, details.lang-menu";

function closeMenus(except?: Element | null): void {
    document.querySelectorAll<HTMLDetailsElement>(headerMenu).forEach((menu) => {
        if (menu !== except && menu.open) menu.open = false;
    });
}

// The game group that hovering opened: the first click on its title keeps it open instead of closing it.
let hoverOpened: HTMLDetailsElement | null = null;

document.addEventListener("pointerover", (e) => {
    if (e.pointerType !== "mouse") return;
    const menu = (e.target as Element | null)?.closest<HTMLDetailsElement>("details.nav-category");
    if (!menu || menu.contains(e.relatedTarget as Node | null)) return;
    closeMenus(menu);
    if (!menu.open) hoverOpened = menu;
    menu.open = true;
});

document.addEventListener("pointerout", (e) => {
    if (e.pointerType !== "mouse") return;
    const menu = (e.target as Element | null)?.closest<HTMLDetailsElement>("details.nav-category");
    if (!menu || menu.contains(e.relatedTarget as Node | null)) return;
    hoverOpened = null;
    if (menu.contains(document.activeElement)) return;
    menu.open = false;
});

// Keyboard: tabbing out of a menu closes it. Only when focus moves to another element: Safari doesn't
// focus a link or button that is clicked or tapped, so there focus "goes nowhere" (relatedTarget is
// null) at the moment a finger lands on a menu item. Closing then would hide the item before the tap
// arrives. Taps and clicks elsewhere are handled below.
document.addEventListener("focusout", (e) => {
    const next = e.relatedTarget as Node | null;
    if (!next) return;
    const menu = (e.target as Element | null)?.closest<HTMLDetailsElement>(headerMenu);
    if (menu && !menu.contains(next)) menu.open = false;
});

// Touching anywhere outside the menus closes them. (iPhone Safari sends no click for a tap on a blank
// part of the page, so the click handler below can't do this on its own.)
document.addEventListener("pointerdown", (e) => {
    if (!(e.target as Element | null)?.closest(headerMenu)) closeMenus();
});

// The Share button of a waiting room: the phone's own menu, to send the link with any app.
document.addEventListener("click", (e) => {
    const button = e.target instanceof Element ? e.target.closest<HTMLElement>("[data-share]") : null;
    if (!button) return;
    navigator.share({ title: document.title, text: button.dataset.shareText ?? "", url: button.dataset.share ?? "" }).then(
        () => (window as { jtMeasure?: { event(name: string): void } }).jtMeasure?.event("invite_shared"),
        () => undefined); // closed again without sharing
});

document.addEventListener("click", (e) => {
    const target = e.target as Element | null;
    const menu = target?.closest<HTMLDetailsElement>(headerMenu) ?? null;
    // detail is 0 for a click made with the keyboard, which should always open or close the group.
    if (menu && menu === hoverOpened && menu.open && e.detail > 0 && target?.closest("summary")) e.preventDefault();
    hoverOpened = null;
    if (menu && target?.closest("a")) closeMenus();   // an item was chosen
    else closeMenus(menu);                           // tapped elsewhere (or opened another menu)
});

document.addEventListener("keydown", (e) => {
    if (e.key !== "Escape") return;
    const menu = document.activeElement?.closest<HTMLDetailsElement>(headerMenu);
    if (menu?.open) menu.querySelector("summary")?.focus();
    closeMenus();
});

// ---- Swipe to select cards (Dou Dizhu) ------------------------------------------------
// In a container marked data-swipe-select, sliding a finger or the mouse across the cards toggles each
// card it passes over, as if each were tapped: quick for straights and airplanes. A plain tap still
// works as before. Works by clicking the card buttons, so the game logic stays in one place.

let swipe: { container: Element; start: HTMLElement; visited: Set<Element>; moved: boolean; pointerId: number } | null = null;

function cardAt(x: number, y: number, container: Element): HTMLElement | null {
    const el = document.elementFromPoint(x, y)?.closest<HTMLElement>("button.ddz-card");
    return el && container.contains(el) ? el : null;
}

document.addEventListener("pointerdown", (e) => {
    const target = e.target as Element | null;
    const container = target?.closest("[data-swipe-select]");
    const card = target?.closest<HTMLElement>("button.ddz-card");
    if (!container || !card || (e.pointerType === "mouse" && e.button !== 0)) return;
    swipe = { container, start: card, visited: new Set([card]), moved: false, pointerId: e.pointerId };
});

document.addEventListener("pointermove", (e) => {
    if (!swipe || e.pointerId !== swipe.pointerId) return;
    const card = cardAt(e.clientX, e.clientY, swipe.container);
    if (!card || swipe.visited.has(card)) return;
    if (!swipe.moved) {
        // First move onto another card: this is a swipe. Toggle the card it started on too.
        swipe.moved = true;
        swipe.start.click();
    }
    swipe.visited.add(card);
    card.click();
});

function endSwipe(e: PointerEvent): void {
    if (!swipe || e.pointerId !== swipe.pointerId) return;
    if (swipe.moved) {
        // The browser may still send a click to the card under the finger: it was already toggled.
        const swallow = (ev: Event) => { ev.stopPropagation(); ev.preventDefault(); };
        window.addEventListener("click", swallow, { capture: true, once: true });
        setTimeout(() => window.removeEventListener("click", swallow, { capture: true }), 350);
    }
    swipe = null;
}
document.addEventListener("pointerup", endSwipe);
document.addEventListener("pointercancel", endSwipe);

// ---- Accounts ----------------------------------------------------------------------
// Sign-in and register forms carry this browser's player id (input[data-player-id]), so the games
// already played here are added to the account. Logging out (or deleting the account) gives the
// browser a new id, so whoever uses it next plays separately.

function fillPlayerIdFields(): void {
    const fields = document.querySelectorAll<HTMLInputElement>("input[data-player-id]");
    if (fields.length === 0) return;
    const id = window.gameweb.identity().id;
    fields.forEach((f) => { f.value = id; });
}

document.addEventListener("submit", (e) => {
    const form = e.target as HTMLElement | null;
    if (form?.hasAttribute("data-logout")) {
        try {
            localStorage.removeItem(ID_KEY);
        } catch {
            // Storage blocked: nothing kept to clear.
        }
        memoryId = null;
    }
}, true);

if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", fillPlayerIdFields);
else fillPlayerIdFields();
const blazor = (window as unknown as { Blazor?: { addEventListener(name: string, cb: () => void): void } }).Blazor;
blazor?.addEventListener("enhancedload", fillPlayerIdFields);

export {};
