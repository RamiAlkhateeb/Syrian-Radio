// Home page: online/offline status and installed-app shortcut launches.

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

    // A shortcut opened while Home is on screen: tune in place (js/launch.js handles the other pages).
    window.stationLaunch.onHome = (station) => dotNet.invokeMethodAsync("LaunchStation", station).catch(() => {});
    cleanups.push(() => { window.stationLaunch.onHome = null; });
}

export function dispose() {
    while (cleanups.length) cleanups.pop()();
}
