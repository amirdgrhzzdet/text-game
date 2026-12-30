// Azarkuh service worker: second visits load near-instantly without
// ever locking the player into an old version of the game.
//
// Rules:
// - The page itself (navigations and .html) always comes from the
//   network first, so a new release is seen on the next visit; the
//   cache is only a fallback when offline.
// - Fingerprinted framework files (_framework/*.wasm with a hash in
//   the name) and the vendored PixiJS never change under the same
//   name, so they are cache-first.
// - Everything else same-origin (css, js) is stale-while-revalidate:
//   instant from cache, refreshed in the background for next time.
// - Player saves and feedback live in localStorage, never here, and
//   cross-origin requests (the feedback form) are left alone.
var CACHE = "azarkuh-v1";

self.addEventListener("install", function () {
    self.skipWaiting();
});

self.addEventListener("activate", function (event) {
    event.waitUntil(
        caches.keys().then(function (keys) {
            return Promise.all(keys
                .filter(function (k) { return k !== CACHE; })
                .map(function (k) { return caches.delete(k); }));
        }).then(function () { return self.clients.claim(); })
    );
});

function isFingerprinted(url) {
    return /\/_framework\/[^/]+\.[a-z0-9]{8,}\.(wasm|js|dat)$/.test(url.pathname)
        || url.pathname.indexOf("/lib/pixi/") !== -1;
}

self.addEventListener("fetch", function (event) {
    var request = event.request;
    if (request.method !== "GET") return;
    var url = new URL(request.url);
    if (url.origin !== self.location.origin) return;

    var isPage = request.mode === "navigate"
        || url.pathname.endsWith(".html")
        || url.pathname.endsWith("/");

    if (isPage) {
        // Network first: a fresh release always wins.
        event.respondWith(
            fetch(request).then(function (response) {
                var copy = response.clone();
                caches.open(CACHE).then(function (cache) {
                    cache.put(request, copy);
                });
                return response;
            }).catch(function () {
                return caches.match(request, { ignoreSearch: true });
            })
        );
        return;
    }

    if (isFingerprinted(url)) {
        event.respondWith(
            caches.match(request).then(function (cached) {
                if (cached) return cached;
                return fetch(request).then(function (response) {
                    var copy = response.clone();
                    caches.open(CACHE).then(function (cache) {
                        cache.put(request, copy);
                    });
                    return response;
                });
            })
        );
        return;
    }

    // Stale-while-revalidate for css/js and the rest.
    event.respondWith(
        caches.match(request).then(function (cached) {
            var network = fetch(request).then(function (response) {
                var copy = response.clone();
                caches.open(CACHE).then(function (cache) {
                    cache.put(request, copy);
                });
                return response;
            }).catch(function () { return cached; });
            return cached || network;
        })
    );
});
