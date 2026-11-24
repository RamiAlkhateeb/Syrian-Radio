// Touch/mouse gestures for the radio home:
//  - drag the now-playing bar up            → open the full player
//  - drag the player's header or art down   → close it (the sheet follows the finger)
//  - swipe the player's art left / right    → next / previous station (same direction as the LTR skip buttons)
// Blazor stays the source of truth: gestures only call its [JSInvokable] methods.

const SLOP = 8;              // px before a press becomes a drag
const CLOSE_DISTANCE = 110;  // px down to close
const OPEN_DISTANCE = 40;    // px up to open
const SWIPE_DISTANCE = 70;   // px sideways to change station
const FLICK_SPEED = 0.6;     // px/ms counts as a flick even if short

let dotNet = null;
const cleanups = [];

export function init(dotNetHelper) {
    dispose();
    dotNet = dotNetHelper;
    const player = document.querySelector(".full-player");
    const mini = document.querySelector(".mini-player");
    if (!player || !mini) return;

    track(mini, {
        onMove: (d) => { if (d.dy < 0) mini.style.transform = `translateY(${Math.max(d.dy, -60) / 3}px)`; },
        onEnd: (d) => {
            mini.style.transform = "";
            if (d.axis === "y" && (d.dy < -OPEN_DISTANCE || d.vy < -FLICK_SPEED)) invoke("GestureOpenPlayer");
        }
    });

    track(player, {
        handle: (target) => target.closest(".full-player-bar, .full-player-art, .ios-station-display") && !target.closest("input, iframe, .ios-tuner-section"),
        onMove: (d, target) => {
            if (d.axis === "y" && d.dy > 0 && player.scrollTop <= 0) {
                player.style.transition = "none";
                player.style.transform = `translateY(${d.dy}px)`;
            } else if (d.axis === "x" && target.closest(".full-player-art")) {
                const art = player.querySelector(".full-player-art");
                art.style.transition = "none";
                art.style.transform = `translateX(${d.dx * 0.6}px) rotate(${d.dx / 40}deg)`;
            }
        },
        onEnd: (d, target) => {
            const art = player.querySelector(".full-player-art");
            if (art) { art.style.transition = ""; art.style.transform = ""; }

            if (d.axis === "y" && d.dy > 0) {
                if (d.dy > CLOSE_DISTANCE || d.vy > FLICK_SPEED) {
                    // Finish the slide from where the finger left it, then hand the sheet back to CSS.
                    player.style.transition = "";
                    player.style.transform = "translateY(100%)";
                    invoke("GestureClosePlayer");
                    setTimeout(() => { player.style.transform = ""; }, 420);
                } else {
                    player.style.transition = "";
                    player.style.transform = "";
                }
            } else if (d.axis === "x" && target.closest(".full-player-art")) {
                if (d.dx < -SWIPE_DISTANCE || d.vx < -FLICK_SPEED) invoke("MediaNext");
                else if (d.dx > SWIPE_DISTANCE || d.vx > FLICK_SPEED) invoke("MediaPrevious");
            }
        }
    });
}

export function dispose() {
    while (cleanups.length) cleanups.pop()();
    dotNet = null;
}

function invoke(method) {
    if (dotNet) dotNet.invokeMethodAsync(method).catch(() => {});
}

// Pointer tracking on one element; decides the axis once the press moves past SLOP.
function track(el, { handle = () => true, onMove, onEnd }) {
    let start = null;
    let swallowClick = false;

    const down = (e) => {
        if (e.button !== undefined && e.button !== 0) return;
        if (!handle(e.target)) return;
        start = { x: e.clientX, y: e.clientY, t: performance.now(), id: e.pointerId, target: e.target, axis: null };
    };
    const move = (e) => {
        if (!start || e.pointerId !== start.id) return;
        const dx = e.clientX - start.x, dy = e.clientY - start.y;
        if (!start.axis) {
            if (Math.abs(dx) < SLOP && Math.abs(dy) < SLOP) return;
            start.axis = Math.abs(dy) > Math.abs(dx) ? "y" : "x";
            try { el.setPointerCapture(e.pointerId); } catch { /* already released */ }
        }
        onMove(details(start, dx, dy), start.target);
    };
    const up = (e) => {
        if (!start || e.pointerId !== start.id) return;
        const s = start;
        start = null;
        try { el.releasePointerCapture(e.pointerId); } catch { /* not captured */ }
        if (!s.axis) return; // a plain tap: let the click through
        swallowClick = true;
        setTimeout(() => { swallowClick = false; }, 0);
        onEnd(details(s, e.clientX - s.x, e.clientY - s.y), s.target);
    };
    const cancel = (e) => {
        if (!start || e.pointerId !== start.id) return;
        const s = start;
        start = null;
        if (s.axis) onEnd({ ...details(s, 0, 0), axis: s.axis }, s.target);
    };
    // A drag must not also count as a tap (Blazor listens for clicks further up).
    const click = (e) => { if (swallowClick) { e.preventDefault(); e.stopPropagation(); swallowClick = false; } };

    el.addEventListener("pointerdown", down);
    el.addEventListener("pointermove", move);
    el.addEventListener("pointerup", up);
    el.addEventListener("pointercancel", cancel);
    el.addEventListener("click", click, true);
    cleanups.push(() => {
        el.removeEventListener("pointerdown", down);
        el.removeEventListener("pointermove", move);
        el.removeEventListener("pointerup", up);
        el.removeEventListener("pointercancel", cancel);
        el.removeEventListener("click", click, true);
    });
}

function details(s, dx, dy) {
    const dt = Math.max(1, performance.now() - s.t);
    return { axis: s.axis, dx, dy, vx: dx / dt, vy: dy / dt };
}
