// Lazy script loading for heavy optional pieces (the PixiJS village
// map). They are fetched only when the player actually opens them,
// so the first load stays small; a failed load rejects and the
// caller falls back to plain buttons.
window.textGameLazy = {
    _promises: {},
    loadScript: function (src) {
        var url = new URL(src, document.baseURI).href;
        if (!this._promises[url]) {
            this._promises[url] = new Promise(function (resolve, reject) {
                var script = document.createElement("script");
                script.src = url;
                script.async = true;
                script.onload = function () { resolve(true); };
                script.onerror = function () {
                    delete window.textGameLazy._promises[url];
                    reject(new Error("script failed: " + src));
                };
                document.head.appendChild(script);
            });
        }
        return this._promises[url];
    }
};

// Browser-side save helpers. Normal and developer saves live in
// separate localStorage slots so a test game never overwrites the
// real one. The save text itself is the core's open JSON format.
window.textGameSave = {
    keyFor: function (mode) {
        return mode === "developer" ? "textgame-save-developer" : "textgame-save-normal";
    },
    get: function (mode) {
        var value = localStorage.getItem(this.keyFor(mode));
        // Pre-mode saves were played with everything open: they belong
        // to the developer slot.
        if (value === null && mode === "developer")
            value = localStorage.getItem("textgame-save");
        return value;
    },
    set: function (mode, json) { localStorage.setItem(this.keyFor(mode), json); },
    download: function (mode, json) {
        var blob = new Blob([json], { type: "application/json" });
        var url = URL.createObjectURL(blob);
        var a = document.createElement("a");
        a.href = url;
        a.download = mode === "developer" ? "savegame-developer.json" : "savegame.json";
        a.click();
        URL.revokeObjectURL(url);
    }
};

// Player feedback and story/character proposals. Sending goes
// through Web3Forms to the maker's email (the payload, including
// the public send-only access key, is built by FeedbackPanel);
// a copy of each message also lives in its own localStorage slot,
// separate from the game saves above, so the player can download
// or copy what they wrote.
window.textGameFeedback = {
    key: "azarkuh-feedback-v1",
    get: function () { return localStorage.getItem(this.key); },
    set: function (json) { localStorage.setItem(this.key, json); },
    send: async function (payload) {
        try {
            var response = await fetch("https://api.web3forms.com/submit", {
                method: "POST",
                headers: {
                    "Content-Type": "application/json",
                    "Accept": "application/json"
                },
                body: JSON.stringify(payload)
            });
            var data = null;
            try { data = await response.json(); } catch (e) { /* non-JSON reply */ }
            var ok = response.ok && (!data || data.success !== false);
            return {
                ok: ok,
                message: (data && data.message) || ("HTTP " + response.status)
            };
        } catch (e) {
            return { ok: false, message: String(e) };
        }
    },
    download: function (text) {
        var blob = new Blob([text], { type: "text/plain;charset=utf-8" });
        var url = URL.createObjectURL(blob);
        var a = document.createElement("a");
        a.href = url;
        a.download = "azarkuh-feedback.txt";
        a.click();
        URL.revokeObjectURL(url);
    },
    copy: async function (text) {
        try {
            await navigator.clipboard.writeText(text);
            return true;
        } catch (e) {
            var area = document.createElement("textarea");
            area.value = text;
            area.style.position = "fixed";
            area.style.opacity = "0";
            document.body.appendChild(area);
            area.select();
            var ok = false;
            try { ok = document.execCommand("copy"); } catch (e2) { ok = false; }
            document.body.removeChild(area);
            return ok;
        }
    }
};
