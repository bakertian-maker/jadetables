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
