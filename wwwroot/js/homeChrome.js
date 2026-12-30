// Online/offline status and installed-app shortcut launches, for RadioPlayer.

let cleanups = [];

export function init(dotNet) {
    dispose();

    const report = () => dotNet.invokeMethodAsync("OnNetworkChanged", navigator.onLine).catch(() => {});
    window.addEventListener("online", report);
    window.addEventListener("offline", report);
    cleanups.push(() => {
        window.removeEventListener("online", report);
        window.removeEventListener("offline", report);
    });
    if (!navigator.onLine) report();

    // A shortcut opened while the app runs: tune in place, so the radio isn't interrupted.
    window.stationLaunch.onLaunch = (station) => dotNet.invokeMethodAsync("LaunchStation", station).catch(() => {});
    cleanups.push(() => { window.stationLaunch.onLaunch = null; });
}

export function dispose() {
    while (cleanups.length) cleanups.pop()();
}
