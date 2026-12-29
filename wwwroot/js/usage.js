// How long the app is on screen (UsageService asks every few seconds).

let shownAt = document.visibilityState === "visible" ? performance.now() : null;
let seconds = 0;

function settle() {
    const now = performance.now();
    if (shownAt !== null) seconds += (now - shownAt) / 1000;
    shownAt = document.visibilityState === "visible" ? now : null;
}

document.addEventListener("visibilitychange", settle);

export function takeSecondsOnScreen() {
    settle();
    const taken = seconds;
    seconds = 0;
    return taken;
}
