// Which games are started and finished, for Google Analytics (section 6 of the growth plan).
// Nothing is sent, or kept in this browser, unless the visitor has accepted analytics cookies: window.gtag
// only exists then (see consent.ts). No names, player ids or room codes are sent as part of an event.
//
// The server says how the player's game stands (GamePlay.cs); this script works out what is new and
// remembers it, so that reloading the page or reconnecting doesn't count a game twice.

export {};

interface GamePlay {
    game: string;
    id: string;
    mode: string;
    difficulty: string | null;
    people: number;
    private: boolean;
    host: boolean;
    started: boolean;
    again: boolean;
    over: boolean;
    ending: string | null;
}

/** What has been sent about one game: seen in the waiting room, when it started, ended, left early. */
interface Sent {
    room?: boolean;
    start?: number;
    end?: boolean;
    left?: boolean;
}

type Details = Record<string, string | number | boolean | undefined>;

const KEY = "jt.measured";
const KEEP = 20;

function send(name: string, details: Details): void {
    window.gtag?.("event", name, { ...details, site_language: document.documentElement.lang });
}

function readSent(): Record<string, Sent> {
    try {
        return JSON.parse(localStorage.getItem(KEY) ?? "{}") as Record<string, Sent>;
    } catch {
        return memory;
    }
}

let memory: Record<string, Sent> = {};

function saveSent(id: string, sent: Sent): void {
    const all = readSent();
    delete all[id];
    all[id] = sent; // the newest last
    memory = Object.fromEntries(Object.entries(all).slice(-KEEP));
    try {
        localStorage.setItem(KEY, JSON.stringify(memory));
    } catch {
        // Storage blocked: remembered for this page only.
    }
}

let current: GamePlay | null = null;
let currentPath = "";

function about(p: GamePlay): Details {
    return { game: p.game, play_mode: p.mode, difficulty: p.difficulty ?? undefined, people: p.people };
}

function minutes(sent: Sent): number {
    return Math.round((Date.now() - (sent.start ?? Date.now())) / 6000) / 10;
}

function report(): void {
    const p = current;
    if (!p || !window.gtag) return;
    const sent = readSent()[p.id] ?? {};
    const before = JSON.stringify(sent);
    if (p.private && !p.started && !sent.room) {
        sent.room = true;
        send(p.host ? "room_created" : "room_joined", { game: p.game });
    }
    if (p.started && !sent.start) {
        sent.start = Date.now();
        // Coming to a game that is already over, such as by an old link, is not a game played.
        if (p.over) sent.end = true;
        else {
            send("game_started", { ...about(p), again: p.again });
            if (p.again) send("play_again", { game: p.game });
        }
    }
    if (p.over && !sent.end) {
        sent.end = true;
        send("game_completed", { ...about(p), ending: p.ending ?? "finished", minutes: minutes(sent) });
    }
    if (JSON.stringify(sent) !== before) saveSent(p.id, sent);
}

/** The player leaves the table before the end. They can still come back and finish. */
function leave(): void {
    const p = current;
    if (!p || !window.gtag) return;
    const sent = readSent()[p.id];
    if (!sent?.start || sent.end || sent.left) return;
    sent.left = true;
    saveSent(p.id, sent);
    send("game_abandoned", { ...about(p), minutes: minutes(sent) });
}

/** The game this page belongs to: "/zh-cn/mahjong/room/K7Q2M" is "mahjong". */
function gameOfPage(): string | undefined {
    return location.pathname.replace(/^\/zh-(cn|hk)(?=\/|$)/i, "").split("/")[1] || undefined;
}

const api = {
    playing(play: GamePlay): void {
        if (current && current.id !== play.id) leave();
        current = play;
        currentPath = location.pathname;
        report();
    },
    event(name: string): void {
        send(name, { game: gameOfPage() });
    },
};
(window as unknown as { jtMeasure: typeof api }).jtMeasure = api;

// Accepting in the middle of a game counts it from there.
window.addEventListener("jt:consent", report);

let reloading = false;
window.addEventListener("jt:reload", () => { reloading = true; });
window.addEventListener("pagehide", () => {
    if (!reloading) leave();
});
const blazor = (window as unknown as { Blazor?: { addEventListener(name: string, cb: () => void): void } }).Blazor;
blazor?.addEventListener("enhancedload", () => {
    if (!current || location.pathname === currentPath) return;
    leave();
    current = null;
});

document.addEventListener("click", (e) => {
    const link = (e.target as Element | null)?.closest<HTMLAnchorElement>("a[data-game], a.lang-opt, a.lang-menu-item");
    if (!link) return;
    if (link.dataset.game) send("game_selected", { game: link.dataset.game, chosen_from: link.closest("header") ? "menu" : link.closest(".ny-page") ? "new_year" : link.matches(".home-feature") ? "banner" : "home" });
    else if (link.hreflang && link.hreflang !== document.documentElement.lang) send("language_changed", { new_language: link.hreflang });
});

// The bar Blazor shows when a page has broken.
const broken = document.getElementById("blazor-error-ui");
if (broken) {
    const watch = new MutationObserver(() => {
        if (getComputedStyle(broken).display === "none") return;
        watch.disconnect();
        send("game_error", { game: gameOfPage(), error_kind: "page" });
    });
    watch.observe(broken, { attributes: true, attributeFilter: ["style", "class"] });
}

// The connection was lost for good while the player was looking at the page.
const connection = document.getElementById("components-reconnect-modal");
connection?.addEventListener("components-reconnect-state-changed", (e) => {
    const state = (e as CustomEvent<{ state: string }>).detail.state;
    if (!document.hidden && (state === "failed" || state === "rejected")) send("game_error", { game: gameOfPage(), error_kind: "connection" });
});
