// Browser-side save helpers. The save text itself is the core's open
// savegame.json format; here it only lives in localStorage or travels
// as a downloaded file, so a web save and a console save are the same.
window.textGameSave = {
    key: "textgame-save",
    get: function () { return localStorage.getItem(this.key); },
    set: function (json) { localStorage.setItem(this.key, json); },
    download: function (json) {
        var blob = new Blob([json], { type: "application/json" });
        var url = URL.createObjectURL(blob);
        var a = document.createElement("a");
        a.href = url;
        a.download = "savegame.json";
        a.click();
        URL.revokeObjectURL(url);
    }
};
