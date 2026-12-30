// Installed-app shortcuts ("/?station=…"). With launch_handler "focus-existing", one opened while the app runs only
// focuses the window and arrives here. RadioPlayer tunes in place (homeChrome.js); before it has started, the page is opened with the station.
window.stationLaunch = { onLaunch: null };

if ("launchQueue" in window) {
    window.launchQueue.setConsumer((params) => {
        if (!params.targetURL) return;
        const target = new URL(params.targetURL);
        const station = target.searchParams.get("station");
        if (!station) return;

        if (window.stationLaunch.onLaunch) window.stationLaunch.onLaunch(station);
        // Same address: the app is just starting on it, and Home reads the station from the URL.
        else if (target.href !== window.location.href) window.location.assign(target.href);
    });
}
