// Installed-app shortcuts ("/?station=…"). With launch_handler "focus-existing", one opened while the app runs only
// focuses the window and arrives here. Home tunes in place (homeChrome.js); any other page goes to Home with the station.
window.stationLaunch = { onHome: null };

if ("launchQueue" in window) {
    window.launchQueue.setConsumer((params) => {
        if (!params.targetURL) return;
        const target = new URL(params.targetURL);
        const station = target.searchParams.get("station");
        if (!station) return;

        if (window.stationLaunch.onHome) window.stationLaunch.onHome(station);
        // Same address: the app is just starting on it, and Home reads the station from the URL.
        else if (target.href !== window.location.href) window.location.assign(target.href);
    });
}
