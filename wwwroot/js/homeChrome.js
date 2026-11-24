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

    // With launch_handler "focus-existing", a shortcut opened while the app runs arrives here instead of reloading.
    if ("launchQueue" in window) {
        window.launchQueue.setConsumer((params) => {
            try {
                const station = new URL(params.targetURL).searchParams.get("station");
                if (station) dotNet.invokeMethodAsync("LaunchStation", station).catch(() => {});
            } catch { /* not a URL we handle */ }
        });
    }
}

export function dispose() {
    while (cleanups.length) cleanups.pop()();
}
