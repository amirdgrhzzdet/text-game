// Azarkuh service worker: second visits load near-instantly without
// ever locking the player into an old version of the game.
//
// Rules:
// - The page itself (navigations and .html) and the Blazor boot
//   files (boot manifest and loader scripts, which name one
//   release's fingerprinted files) always come from the network
//   first, so a new release is seen on the next visit and two
//   releases never mix; the cache is only a fallback when offline.
// - Fingerprinted framework files (_framework/*.wasm with a hash in
//   the name) and the vendored PixiJS never change under the same
//   name, so they are cache-first.
// - Everything else same-origin (css, js, scene pictures in img/)
//   is stale-while-revalidate:
//   instant from cache, refreshed in the background for next time.
// - Player saves and feedback live in localStorage, never here, and
//   cross-origin requests (the feedback form) are left alone.
var CACHE = "azarkuh-v3";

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

    // The Blazor boot manifest and loader scripts name the exact
    // fingerprinted files of one release; serving a stale copy after
    // a publish mixes two releases and the game dies on the loading
    // screen with the red error bar. They are network-first too.
    var isBootFile = url.pathname.indexOf("/_framework/") !== -1
        && !isFingerprinted(url);

    if (isPage || isBootFile) {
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
