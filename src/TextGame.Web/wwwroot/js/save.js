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
