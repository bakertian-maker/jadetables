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
    origin(): string;
    select(elementId: string): void;
    attention(needed: boolean, label: string): void;
    soundEnabled(): boolean;
    setSound(on: boolean): void;
    getPref(key: string): string | null;
    setPref(key: string, value: string): void;
    syncPrefs(soundOn: boolean, letters: boolean | null): void;
    followMap(view: HTMLElement | null, jump: boolean, mine: boolean): void;
    play(names: string[]): void;
    watchTiles(state: HTMLElement | null): void;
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
// Three Kingdoms Tycoon names them in TkSounds.cs, the mahjong tables below in "Mahjong tiles".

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

/** Moves a copy of the tile from there to its place, above everything else; the tile itself shows when it lands. */
function fly(tile: Element | null | undefined, from: DOMRect | null | undefined, grown: boolean = true): void {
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
    copy.style.left = `${to.left + (to.width - width) / 2}px`;
    copy.style.top = `${to.top}px`;
    document.body.append(copy);
    const x = from.left + from.width / 2 - to.left - to.width / 2, y = from.top + from.height / 2 - to.top - to.height / 2;
    // From the hand or the table the tile starts at the size it had there; from a player's name plate, at its own.
    const size = grown ? Math.min(2.6, Math.max(0.7, Math.min(from.width, from.height) / width)) : 1;
    tile.animate([{ opacity: 0 }, { opacity: 0 }], FLIGHT);
    const flight = copy.animate([{ transform: `translate(${x}px, ${y}px) scale(${size})` }, { transform: "none" }], { duration: FLIGHT, easing: "cubic-bezier(.25,.7,.35,1)" });
    flight.onfinish = flight.oncancel = () => copy.remove();
    window.setTimeout(() => copy.remove(), FLIGHT * 3);   // in case the browser stops drawing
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

    /** Three Kingdoms Tycoon on a phone: scrolls the map so the lord whose turn it is can be seen above the panel. */
    followMap(view: HTMLElement | null, jump: boolean, mine: boolean): void {
        if (!view) return;
        if (!mapDragged.has(view)) {
            mapDragged.set(view, 0);
            const dragged = () => { mapDragged.set(view, Date.now()); cancelAnimationFrame(mapGlide); };
            view.addEventListener("touchmove", dragged, { passive: true });
            view.addEventListener("wheel", dragged, { passive: true });
        }
        const board = view.firstElementChild as HTMLElement | null;
        const token = view.querySelector<HTMLElement>(".tk-token.is-turn");
        // Wider screens show the whole map and have nothing to scroll.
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
        glide(view, left, top, still ? 1 : view.closest(".is-fast") ? 220 : 420);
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
