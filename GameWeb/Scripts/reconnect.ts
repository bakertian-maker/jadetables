// Reconnection handling for Blazor Server's live connection.
//
// Phones drop the connection when they sleep or switch apps. Blazor fires
// "components-reconnect-state-changed" on #components-reconnect-modal; we show a small
// banner while it retries, retry again when the page becomes visible, and reload the page
// when the server no longer has our session. A reload puts the player straight back in
// their seat, because their identity is kept in this browser.
//
// A phone can also drop the connection without telling the page. Then everything looks fine but nothing
// answers, or the retries wait on a dead connection. So after a while in the background we ask the server
// for a sign of life, and if the site can be reached but this page's connection can't, we reload.

interface ReconnectDetail {
    state: "show" | "hide" | "retrying" | "failed" | "rejected" | "paused" | "resume-failed" | string;
}

interface BlazorApi {
    reconnect?: () => Promise<boolean>;
    resumeCircuit?: () => Promise<boolean>;
}

declare const Blazor: BlazorApi | undefined;
declare const DotNet: { invokeMethodAsync<T>(assembly: string, method: string): Promise<T> } | undefined;

const modal = document.getElementById("components-reconnect-modal") as HTMLDialogElement | null;
const retryButton = document.getElementById("components-reconnect-button");

function setState(state: "retrying" | "failed" | "reloading"): void {
    if (!modal) return;
    if (state !== "reloading") watch();
    modal.dataset.state = state;
    if (!modal.open) modal.show();
}

function hide(): void {
    if (modal?.open) modal.close();
    document.removeEventListener("visibilitychange", retryWhenVisible);
}

function reload(): void {
    setState("reloading");
    window.dispatchEvent(new Event("jt:reload")); // measure.ts: the player isn't leaving
    location.reload();
}

async function retry(): Promise<void> {
    document.removeEventListener("visibilitychange", retryWhenVisible);
    setState("retrying");
    try {
        const reconnected = (await Blazor?.reconnect?.()) ?? false;
        if (reconnected) return; // Blazor sends "hide" when it is back
        // The server forgot this session (e.g. the phone slept too long): try to resume, else reload.
        const resumed = (await Blazor?.resumeCircuit?.()) ?? false;
        if (resumed) hide();
        else reload();
    } catch {
        setState("failed");
        document.addEventListener("visibilitychange", retryWhenVisible);
    }
}

function retryWhenVisible(): void {
    if (document.visibilityState === "visible") void retry();
}

modal?.addEventListener("components-reconnect-state-changed", (event: Event) => {
    const { state } = (event as CustomEvent<ReconnectDetail>).detail;
    switch (state) {
        case "show":
        case "retrying":
            setState("retrying");
            break;
        case "hide":
            hide();
            break;
        case "failed":
        case "resume-failed":
            // Retries ran out (often because the phone was asleep): try again as soon as the page is visible.
            setState("failed");
            document.addEventListener("visibilitychange", retryWhenVisible);
            break;
        case "rejected":
            reload();
            break;
    }
});

retryButton?.addEventListener("click", () => void retry());

/** How long the page may be without its connection, in view of the player, before we look for another way. */
const PATIENCE = 6000;
const ANSWER = 5000;
let watching = 0;

const wait = (ms: number) => new Promise<void>((done) => setTimeout(done, ms));

/**
 * Can the site be reached at all? Otherwise a reload would only show the browser's error page.
 * Asks a few times at once: the browser may still hold several dead connections and try those first.
 * Giving up closes them, so that the next round, and the reload, use new ones.
 */
async function siteAnswers(): Promise<boolean> {
    const stop = new AbortController(), timer = setTimeout(() => stop.abort(), ANSWER);
    try {
        return await new Promise<boolean>((done) => {
            let open = 5;
            for (let i = open; i > 0; i--) {
                fetch(`/favicon.svg?live=${Date.now()}-${i}`, { method: "HEAD", cache: "no-store", signal: stop.signal })
                    .then((r) => { if (r.ok) done(true); }, () => undefined)
                    .finally(() => { if (--open === 0) done(false); });
            }
        });
    } finally {
        clearTimeout(timer);
        stop.abort();
    }
}

/** While the banner is open: if reconnecting takes long although the site answers, loads the page again. */
function watch(): void {
    if (watching) return;
    let seen = 0;
    watching = window.setInterval(async () => {
        if (!modal?.open || modal.dataset.state === "reloading") {
            clearInterval(watching);
            watching = 0;
            return;
        }
        // Only time in view counts: a page in the background stands still.
        seen = document.visibilityState === "visible" ? seen + 1000 : 0;
        if (seen < PATIENCE) return;
        seen = PATIENCE - ANSWER - 2000; // the next round two seconds after this one has given up
        if (await siteAnswers() && modal.open && document.visibilityState === "visible") reload();
    }, 1000);
}

/** After a while in the background: does the connection still work, although the browser hasn't noticed anything? */
async function checkConnection(): Promise<void> {
    if (modal?.open || typeof DotNet === "undefined") return;
    let answered = false;
    const question = (async () => {
        try {
            await DotNet.invokeMethodAsync<boolean>("GameWeb", "StillThere");
        } catch {
            // No live connection on this page, or one that is known to be lost: the banner deals with that.
        }
        answered = true;
    })();
    await Promise.race([question, wait(ANSWER)]);
    if (answered || modal?.open || document.visibilityState !== "visible") return;
    if (await siteAnswers() && !answered && !modal?.open) reload();
}

let hiddenAt = 0;
document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "hidden") hiddenAt = Date.now();
    else if (hiddenAt && Date.now() - hiddenAt > 5000) void checkConnection();
});
// Back to this page with the browser's Back button: the browser may show it as it was left.
window.addEventListener("pageshow", (event) => {
    if (event.persisted) void checkConnection();
});

export {};
