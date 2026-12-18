// Living 2D village map, drawn with PixiJS (vendored locally under
// lib/pixi, MIT license beside it; no CDN, no npm, nothing for the
// player to install). Presentation only: places, roads, who may be
// counted where, and whether travel is allowed all arrive in the
// state object from Blazor, and a click on a reachable place asks
// Blazor to perform the real travel through the game core. Every
// shape here is programmed geometry; there are no image assets.
(function () {
    "use strict";

    var instances = new WeakMap();
    var pixiPromise = null;

    var SHORT_LABEL = {
        "square": "میدان روستا",
        "bakery": "نانوایی",
        "market": "بازار",
        "chief-house": "خانه کدخدا",
        "farm": "مزرعه‌ها",
        "mine": "معدن آهن",
        "smithy": "آهنگری",
        "forest-road": "جاده خروجی",
        "forest": "جنگل آذرکوه"
    };

    function loadPixi() {
        if (window.PIXI) return Promise.resolve(window.PIXI);
        if (!pixiPromise) {
            pixiPromise = new Promise(function (resolve, reject) {
                var script = document.createElement("script");
                script.src = new URL("lib/pixi/pixi.min.js", document.baseURI).href;
                script.async = true;
                script.onload = function () {
                    if (window.PIXI) resolve(window.PIXI);
                    else reject(new Error("PixiJS loaded without PIXI global"));
                };
                script.onerror = function () {
                    pixiPromise = null;
                    reject(new Error("PixiJS script failed to load"));
                };
                document.head.appendChild(script);
            });
        }
        return pixiPromise;
    }

    function faDigits(value) {
        return String(value).replace(/[0-9]/g, function (d) {
            return "۰۱۲۳۴۵۶۷۸۹"[Number(d)];
        });
    }

    function clamp(value, min, max) {
        return Math.max(min, Math.min(max, value));
    }

    // Small deterministic random source so grass tufts and stones sit
    // in the same places on every visit instead of jumping around.
    function seeded(seed) {
        var s = seed >>> 0;
        return function () {
            s = (s * 1664525 + 1013904223) >>> 0;
            return s / 4294967296;
        };
    }

    function VillageMap(host, dotnet, state) {
        this.host = host;
        this.dotnet = dotnet;
        this.state = state;
        this.pendingState = null;
        this.walking = null;
        this.elapsed = 0;
        this.reducedMotion = window.matchMedia &&
            window.matchMedia("(prefers-reduced-motion: reduce)").matches;
        this.animated = null;
        this.player = null;
        this.tint = null;
        this.lanterns = [];
        this.effects = [];
        this.destroyed = false;
    }

    // Fixed logical world (1000x640, taller bucket on narrow
    // screens) letterboxed into whatever CSS box the host has.
    // One sizing system only: Pixi owns the canvas CSS size via
    // resizeTo + autoDensity + resolution; no CSS width/height
    // rules fight it, and the ResizeObserver compares CSS pixels
    // with CSS pixels (renderer.width is resolution-scaled, which
    // at Windows 125%/150% scaling made the old code resize and
    // rebuild forever and stripe the canvas).
    VillageMap.prototype.init = async function () {
        var PIXI = await loadPixi();
        this.PIXI = PIXI;
        this.app = new PIXI.Application();
        await this.app.init({
            resizeTo: this.host,
            background: 0x86a05c,
            antialias: true,
            preference: "webgl",
            resolution: Math.min(window.devicePixelRatio || 1, 2),
            autoDensity: true
        });
        if (this.destroyed || !this.host.isConnected) {
            this.app.destroy(
                { removeView: true, releaseGlobalResources: true },
                { children: true, texture: true });
            this.app = null;
            return false;
        }
        this.app.canvas.setAttribute("aria-hidden", "true");
        this.app.canvas.style.display = "block";
        this.app.canvas.style.touchAction = "manipulation";
        this.host.appendChild(this.app.canvas);

        var self = this;
        this.app.canvas.addEventListener("webglcontextlost",
            function (event) {
                event.preventDefault();
                self.fail();
            });
        this.tickHandler = function (ticker) {
            try {
                self.tick(Math.min(ticker.deltaMS, 50));
            } catch (error) {
                self.fail();
            }
        };
        this.app.ticker.add(this.tickHandler);

        this.lastCssWidth = 0;
        this.lastCssHeight = 0;
        this.bucket = this.metrics().bucket;
        this.resizeTimer = null;
        this.observer = new ResizeObserver(function () {
            if (self.destroyed) return;
            window.clearTimeout(self.resizeTimer);
            self.resizeTimer = window.setTimeout(function () {
                self.layout();
            }, 120);
        });
        this.observer.observe(this.host);

        this.buildScene();
        this.layout(true);
        return true;
    };

    // A map failure must never take the game down: stop the ticker,
    // tell Blazor once, and let the fallback buttons carry movement.
    VillageMap.prototype.fail = function () {
        if (this.destroyed || this.failed) return;
        this.failed = true;
        if (this.app && this.tickHandler)
            this.app.ticker.remove(this.tickHandler);
        if (this.dotnet)
            this.dotnet.invokeMethodAsync("MapFailed")
                .catch(function () { });
    };

    VillageMap.prototype.layout = function (force) {
        if (this.destroyed || !this.app || this.failed) return;
        var w = this.host.clientWidth;
        var h = this.host.clientHeight;
        if (w <= 0 || h <= 0) return; // hidden tab: skip
        var bucket = this.metrics().bucket;
        var sizeChanged = Math.abs(w - this.lastCssWidth) > 1 ||
                          Math.abs(h - this.lastCssHeight) > 1;
        if (!force && !sizeChanged && bucket === this.bucket) return;
        this.lastCssWidth = w;
        this.lastCssHeight = h;
        // Renderer size is CSS pixels; resolution handles DPR.
        this.app.renderer.resize(w, h);
        if (bucket !== this.bucket) {
            this.bucket = bucket;
            this.buildScene();
        }
        this.fitWorld();
    };

    VillageMap.prototype.fitWorld = function () {
        if (!this.world) return;
        var m = this.metrics();
        var w = this.host.clientWidth || m.width;
        var h = this.host.clientHeight || m.height;
        var scale = Math.min(w / m.width, h / m.height);
        this.world.scale.set(scale);
        this.world.position.set(
            (w - m.width * scale) / 2, (h - m.height * scale) / 2);
    };

    VillageMap.prototype.destroy = function () {
        this.destroyed = true;
        if (this.observer) this.observer.disconnect();
        if (this.resizeTimer) window.clearTimeout(this.resizeTimer);
        if (this.app) {
            if (this.tickHandler) this.app.ticker.remove(this.tickHandler);
            this.app.destroy(
                { removeView: true, releaseGlobalResources: true },
                { children: true, texture: true });
            this.app = null;
        }
    };

    // Logical world: 1000 wide; taller bucket on narrow screens so
    // labels keep room. Scene rebuilds only when the bucket flips,
    // never on every pixel of resize.
    VillageMap.prototype.metrics = function () {
        var hostWidth = this.host.clientWidth || 960;
        var narrow = hostWidth < 560;
        return {
            bucket: narrow ? "narrow" : "wide",
            width: 1000,
            height: narrow ? 800 : 640,
            ui: narrow ? 1.22 : 1,
            labelFont: narrow ? 40 : 28
        };
    };

    VillageMap.prototype.placePos = function (place, m) {
        return { x: place.x / 100 * m.width, y: place.y / 100 * m.height };
    };

    VillageMap.prototype.standPos = function (place, m) {
        var pos = this.placePos(place, m);
        var dy = place.id === "forest" ? 40 : place.id === "farm" ? 54 : 48;
        return { x: pos.x, y: pos.y + dy * m.ui };
    };

    VillageMap.prototype.placeById = function (id, state) {
        var list = (state || this.state).locations;
        for (var i = 0; i < list.length; i++)
            if (list[i].id === id) return list[i];
        return null;
    };

    VillageMap.prototype.setState = function (state) {
        if (this.destroyed || !this.app || this.failed) return;
        if (this.walking) {
            if (state.currentId === this.walking.targetId) {
                // Travel already happened in the core; show its
                // results (new rings, counts) when the walk arrives.
                this.pendingState = state;
                this.applyDayPart(state);
                return;
            }
            // A new game or loaded save jumped elsewhere mid-walk.
            this.walking = null;
            this.pendingState = null;
            this.state = state;
            this.buildScene();
            return;
        }
        var previousId = this.state.currentId;
        this.state = state;
        if (previousId !== state.currentId &&
            this.areConnected(previousId, state.currentId)) {
            // Travel came from the fallback buttons: still walk there.
            this.pendingState = state;
            this.applyDayPart(state);
            this.startWalk(state.currentId, false);
            return;
        }
        this.buildScene();
    };

    VillageMap.prototype.areConnected = function (a, b) {
        return this.state.roads.some(function (r) {
            return (r.a === a && r.b === b) || (r.a === b && r.b === a);
        });
    };

    VillageMap.prototype.nextHopName = function (fromId, toId) {
        var adjacency = {};
        this.state.roads.forEach(function (r) {
            (adjacency[r.a] = adjacency[r.a] || []).push(r.b);
            (adjacency[r.b] = adjacency[r.b] || []).push(r.a);
        });
        var queue = [fromId];
        var parent = {};
        parent[fromId] = null;
        while (queue.length) {
            var current = queue.shift();
            if (current === toId) break;
            (adjacency[current] || []).forEach(function (next) {
                if (!(next in parent)) {
                    parent[next] = current;
                    queue.push(next);
                }
            });
        }
        if (!(toId in parent)) return null;
        var step = toId;
        while (parent[step] && parent[step] !== fromId) step = parent[step];
        var place = this.placeById(step);
        return place ? (SHORT_LABEL[step] || place.name) : null;
    };

    VillageMap.prototype.hint = function (message) {
        this.dotnet.invokeMethodAsync("MapHint", message).catch(function () { });
    };

    VillageMap.prototype.onPlaceTap = function (place) {
        if (this.walking || this.destroyed) return;
        var label = SHORT_LABEL[place.id] || place.name;
        if (place.current) {
            this.hint("همین‌جا هستی: " + place.name + ".");
            return;
        }
        if (!this.state.canMove) {
            this.hint(this.state.canMoveReasonFa ||
                "الان نمی‌توانی در روستا حرکت کنی.");
            return;
        }
        if (!place.reachable) {
            var next = this.nextHopName(this.state.currentId, place.id);
            this.hint("از اینجا جاده مستقیمی به " + label + " نیست." +
                (next ? " اول به " + next + " برو." : ""));
            return;
        }
        var self = this;
        this.startWalk(place.id, true);
        this.dotnet.invokeMethodAsync("RequestTravel", place.id)
            .catch(function () {
                // The core refused or interop failed: walk back by
                // simply rebuilding from the unchanged state.
                self.walking = null;
                self.pendingState = null;
                self.buildScene();
                self.hint("حرکت انجام نشد؛ از دکمه‌های پایین نقشه دوباره تلاش کن.");
            });
    };

    VillageMap.prototype.startWalk = function (targetId, fromCanvas) {
        var m = this.metrics();
        var target = this.placeById(targetId, this.pendingState || this.state);
        if (!target || !this.player) return;
        var from = { x: this.player.container.x, y: this.player.container.y };
        var to = this.standPos(target, m);
        var distance = Math.hypot(to.x - from.x, to.y - from.y);
        this.walking = {
            targetId: targetId,
            from: from,
            to: to,
            elapsed: 0,
            duration: this.reducedMotion ? 1 : clamp(distance * 2.6, 700, 1000),
            fromCanvas: fromCanvas
        };
    };

    VillageMap.prototype.finishWalk = function () {
        var targetId = this.walking.targetId;
        this.walking = null;
        if (this.pendingState) {
            this.state = this.pendingState;
            this.pendingState = null;
        }
        this.buildScene();
        // A soft ring where the player arrived.
        var m = this.metrics();
        var place = this.placeById(targetId);
        if (place && this.effectsLayer) {
            var pos = this.standPos(place, m);
            var ring = new this.PIXI.Graphics()
                .ellipse(0, 0, 34 * m.ui, 13 * m.ui)
                .stroke({ width: 4, color: 0xf2c14e, alpha: 0.9 });
            ring.position.set(pos.x, pos.y + 16 * m.ui);
            this.effectsLayer.addChild(ring);
            this.effects.push({ node: ring, age: 0 });
        }
    };

    VillageMap.prototype.applyDayPart = function (state) {
        if (!this.tint) return;
        var look = {
            Morning: { color: 0xffd9a0, alpha: 0.10, lanterns: false },
            Midday: { color: 0xffffff, alpha: 0, lanterns: false },
            Evening: { color: 0xd96f32, alpha: 0.20, lanterns: true },
            Night: { color: 0x14264d, alpha: 0.44, lanterns: true }
        }[state.dayPart] || { color: 0xffffff, alpha: 0, lanterns: false };
        this.tint.clear()
            .rect(0, 0, this.worldWidth, this.worldHeight)
            .fill({ color: look.color, alpha: look.alpha });
        var self = this;
        this.lanterns.forEach(function (lantern) {
            lantern.visible = look.lanterns;
        });
        this.lanternsVisible = look.lanterns;
        void self;
    };

    VillageMap.prototype.tick = function (deltaMS) {
        if (this.destroyed || !this.animated) return;
        this.elapsed += deltaMS;
        var t = this.elapsed / 1000;
        var sway = this.reducedMotion ? 0 : 1;
        var a = this.animated;

        a.trees.forEach(function (tree, i) {
            tree.rotation = Math.sin(t * 1.1 + i * 1.7) * 0.035 * sway;
        });
        if (a.flag) a.flag.rotation = Math.sin(t * 2.4) * 0.10 * sway;
        if (a.water) {
            var pulse = 1 + Math.sin(t * 2) * 0.08 * sway;
            a.water.scale.set(pulse, pulse);
            a.water.alpha = 0.75 + Math.sin(t * 2.6) * 0.2 * sway;
        }
        if (a.forge) a.forge.alpha = 0.65 + Math.sin(t * 7) * 0.25 * sway;
        a.smoke.forEach(function (puff) {
            var cycle = ((t * 0.22 + puff.phase) % 1);
            puff.node.position.set(
                puff.x + cycle * 26 * sway,
                puff.y - cycle * 74);
            puff.node.scale.set(0.55 + cycle * 1.15);
            puff.node.alpha = (1 - cycle) * 0.34;
        });
        a.rings.forEach(function (ring, i) {
            var s = 1 + Math.sin(t * 2.2 + i) * 0.045 * sway;
            ring.scale.set(s, s);
        });
        if (this.lanternsVisible) {
            this.lanterns.forEach(function (lantern, i) {
                lantern.alpha = 0.82 + Math.sin(t * 3 + i * 2.1) * 0.18 * sway;
            });
        }

        for (var i = this.effects.length - 1; i >= 0; i--) {
            var effect = this.effects[i];
            effect.age += deltaMS;
            var k = effect.age / 650;
            if (k >= 1) {
                effect.node.destroy();
                this.effects.splice(i, 1);
            } else {
                effect.node.scale.set(1 + k * 1.5);
                effect.node.alpha = 1 - k;
            }
        }

        if (this.player) {
            if (this.walking) {
                var walk = this.walking;
                walk.elapsed += deltaMS;
                var p = clamp(walk.elapsed / walk.duration, 0, 1);
                var eased = p < 0.5
                    ? 2 * p * p
                    : 1 - Math.pow(-2 * p + 2, 2) / 2;
                this.player.container.position.set(
                    walk.from.x + (walk.to.x - walk.from.x) * eased,
                    walk.from.y + (walk.to.y - walk.from.y) * eased);
                var stride = Math.sin(p * Math.PI * 7) * sway;
                this.player.body.y = -Math.abs(stride) * 4;
                this.player.legL.rotation = stride * 0.55;
                this.player.legR.rotation = -stride * 0.55;
                this.player.body.rotation =
                    (walk.to.x < walk.from.x ? -1 : 1) * 0.04 * sway;
                if (p >= 1) this.finishWalk();
            } else {
                this.player.body.y = Math.sin(t * 1.8) * 1.4 * sway;
                this.player.legL.rotation = 0;
                this.player.legR.rotation = 0;
                this.player.body.rotation = 0;
            }
        }
    };

    // ---------- scene construction ----------

    VillageMap.prototype.buildScene = function () {
        if (!this.app || this.destroyed) return;
        var PIXI = this.PIXI;
        var m = this.metrics();
        this.worldWidth = m.width;
        this.worldHeight = m.height;

        var walkProgress = null;
        if (this.walking) {
            walkProgress = {
                targetId: this.walking.targetId,
                fraction: clamp(this.walking.elapsed / this.walking.duration, 0, 1),
                duration: this.walking.duration,
                fromCanvas: this.walking.fromCanvas
            };
        }

        this.app.stage.removeChildren().forEach(function (child) {
            child.destroy({ children: true, texture: true });
        });
        this.effects = [];
        this.lanterns = [];
        this.animated = { trees: [], smoke: [], rings: [], flag: null, water: null, forge: null };

        var world = new PIXI.Container();
        this.app.stage.addChild(world);
        this.world = world;
        this.fitWorld();

        var ground = new PIXI.Container();
        var roads = new PIXI.Container();
        var places = new PIXI.Container();
        this.tint = new PIXI.Graphics();
        var labels = new PIXI.Container();
        this.effectsLayer = new PIXI.Container();
        world.addChild(ground, roads, places, this.tint, labels, this.effectsLayer);

        this.drawGround(ground, m);
        this.drawRoads(roads, m);
        var self = this;
        this.state.locations.forEach(function (place) {
            self.drawPlace(places, labels, place, m);
        });
        this.drawLanterns(labels, m);
        this.player = this.drawPlayer(labels, m);
        this.applyDayPart(this.pendingState || this.state);

        if (walkProgress) {
            var target = this.placeById(
                walkProgress.targetId, this.pendingState || this.state);
            var current = this.placeById(this.state.currentId);
            if (target && current) {
                this.walking = {
                    targetId: walkProgress.targetId,
                    from: this.standPos(current, m),
                    to: this.standPos(target, m),
                    elapsed: walkProgress.fraction * walkProgress.duration,
                    duration: walkProgress.duration,
                    fromCanvas: walkProgress.fromCanvas
                };
                var p = walkProgress.fraction;
                this.player.container.position.set(
                    this.walking.from.x + (this.walking.to.x - this.walking.from.x) * p,
                    this.walking.from.y + (this.walking.to.y - this.walking.from.y) * p);
            } else {
                this.walking = null;
            }
        }
    };

    VillageMap.prototype.drawGround = function (layer, m) {
        var PIXI = this.PIXI;
        var g = new PIXI.Graphics();
        g.rect(0, 0, m.width, m.height).fill(0x86a05c);

        // Mountain shoulder along the north edge (Azarkuh).
        g.poly([0, 0, 1000, 0, 1000, 46, 860, 20, 720, 58, 560, 18,
                410, 52, 250, 16, 110, 50, 0, 24])
            .fill({ color: 0x6d7f5e, alpha: 0.85 });
        g.poly([0, 0, 1000, 0, 1000, 22, 800, 8, 610, 30, 420, 6, 210, 28, 0, 10])
            .fill({ color: 0x8b9a7d, alpha: 0.7 });

        // Field patches.
        var patches = [
            [30, 120, 250, 130, 0x93ac63], [300, 90, 260, 120, 0x7d9a55],
            [600, 130, 210, 110, 0x93ac63], [60, 300, 200, 120, 0x7d9a55],
            [650, 300, 300, 120, 0x8aa45f], [300, 430, 180, 110, 0x93ac63]
        ];
        patches.forEach(function (p) {
            g.roundRect(p[0], p[1] * m.height / 640, p[2], p[3] * m.height / 640, 26)
                .fill({ color: p[4], alpha: 0.75 });
        });

        var farm = this.placePos(this.placeById("farm"), m);
        g.roundRect(farm.x - 175, farm.y - 78 * m.ui, 350, 150 * m.ui, 24)
            .fill(0xc9a959);
        for (var row = -3; row <= 3; row++) {
            g.moveTo(farm.x - 165, farm.y + row * 19 * m.ui)
                .lineTo(farm.x + 165, farm.y + row * 19 * m.ui)
                .stroke({ width: 5, color: 0xa9853d, alpha: 0.65, cap: "round" });
        }

        // Forest floor in the south-west, rocky ground at the mine.
        var forest = this.placePos(this.placeById("forest"), m);
        var forestRoad = this.placePos(this.placeById("forest-road"), m);
        [[forest.x, forest.y, 150], [forestRoad.x - 60, forestRoad.y + 30, 105],
         [forest.x + 90, forest.y - 60, 95]].forEach(function (c) {
            g.circle(c[0], c[1], c[2]).fill({ color: 0x4d7048, alpha: 0.9 });
        });
        var mine = this.placePos(this.placeById("mine"), m);
        g.ellipse(mine.x, mine.y + 8, 125, 82).fill({ color: 0x8a7a68, alpha: 0.9 });
        g.ellipse(mine.x - 70, mine.y + 48, 70, 38).fill({ color: 0x7c6c5c, alpha: 0.8 });

        var square = this.placePos(this.placeById("square"), m);
        g.circle(square.x, square.y, 92 * m.ui).fill(0xb9a37e);
        g.circle(square.x, square.y, 76 * m.ui).fill(0xc7b28a);
        var market = this.placePos(this.placeById("market"), m);
        g.ellipse(market.x, market.y + 16, 118, 72).fill({ color: 0xb9a37e, alpha: 0.85 });

        // Grass tufts and stones, fixed by seed.
        var rand = seeded(20261218);
        for (var i = 0; i < 130; i++) {
            var x = rand() * m.width;
            var y = 60 + rand() * (m.height - 80);
            if (rand() < 0.72) {
                g.moveTo(x, y).lineTo(x - 4, y - 10)
                    .moveTo(x + 4, y).lineTo(x + 7, y - 12)
                    .stroke({ width: 2.4, color: 0x5f7f42, alpha: 0.7, cap: "round" });
            } else {
                g.ellipse(x, y, 5 + rand() * 7, 3 + rand() * 4)
                    .fill({ color: 0x9a8d78, alpha: 0.8 });
            }
        }
        layer.addChild(g);
    };

    VillageMap.prototype.drawRoads = function (layer, m) {
        var PIXI = this.PIXI;
        var self = this;
        var edge = new PIXI.Graphics();
        var dirt = new PIXI.Graphics();
        var centre = new PIXI.Graphics();

        function road(a, b) {
            edge.moveTo(a.x, a.y).lineTo(b.x, b.y)
                .stroke({ width: 36 * m.ui, color: 0x8a6f4d, alpha: 0.9, cap: "round" });
            dirt.moveTo(a.x, a.y).lineTo(b.x, b.y)
                .stroke({ width: 27 * m.ui, color: 0xc2a878, cap: "round" });
            var length = Math.hypot(b.x - a.x, b.y - a.y);
            var steps = Math.max(2, Math.floor(length / 34));
            for (var i = 1; i < steps; i++) {
                var p = i / steps;
                centre.circle(a.x + (b.x - a.x) * p, a.y + (b.y - a.y) * p, 3)
                    .fill({ color: 0xa98c5f, alpha: 0.8 });
            }
        }

        this.state.roads.forEach(function (r) {
            road(self.placePos(self.placeById(r.a), m),
                 self.placePos(self.placeById(r.b), m));
        });

        // Entrance road: in from the bottom edge to the square,
        // curving past the fields.
        var square = this.placePos(this.placeById("square"), m);
        var start = { x: m.width * 0.40, y: m.height + 10 };
        var control = { x: m.width * 0.36, y: m.height * 0.72 };
        edge.moveTo(start.x, start.y)
            .quadraticCurveTo(control.x, control.y, square.x, square.y)
            .stroke({ width: 32 * m.ui, color: 0x8a6f4d, alpha: 0.75, cap: "round" });
        dirt.moveTo(start.x, start.y)
            .quadraticCurveTo(control.x, control.y, square.x, square.y)
            .stroke({ width: 23 * m.ui, color: 0xc2a878, alpha: 0.9, cap: "round" });

        layer.addChild(edge, dirt, centre);
    };

    VillageMap.prototype.tree = function (x, y, s, tone) {
        var PIXI = this.PIXI;
        var tree = new PIXI.Container();
        tree.position.set(x, y);
        var g = new PIXI.Graphics();
        g.rect(-4 * s, -14 * s, 8 * s, 16 * s).fill(0x6b4a2f);
        g.poly([-26 * s, -8 * s, 26 * s, -8 * s, 0, -52 * s]).fill(tone);
        g.poly([-20 * s, -34 * s, 20 * s, -34 * s, 0, -72 * s]).fill(tone);
        g.poly([-14 * s, -56 * s, 14 * s, -56 * s, 0, -88 * s]).fill(tone);
        tree.addChild(g);
        this.animated.trees.push(tree);
        return tree;
    };

    VillageMap.prototype.house = function (w, h, wall, roof, s) {
        var PIXI = this.PIXI;
        var house = new PIXI.Container();
        var g = new PIXI.Graphics();
        g.ellipse(0, h * 0.52, w * 0.62, 12 * s)
            .fill({ color: 0x000000, alpha: 0.18 });
        g.roundRect(-w / 2, -h / 2, w, h, 6 * s).fill(wall)
            .stroke({ width: 3, color: 0x5d4630, alpha: 0.55 });
        g.poly([-w * 0.62, -h / 2, w * 0.62, -h / 2, w * 0.34, -h * 0.98,
                -w * 0.34, -h * 0.98]).fill(roof);
        g.roundRect(-11 * s, h * 0.02, 22 * s, h * 0.48, 8 * s).fill(0x6b4a2f);
        g.roundRect(-w * 0.38, -h * 0.28, 20 * s, 20 * s, 4 * s).fill(0xf6d98a)
            .stroke({ width: 3, color: 0x6b4a2f });
        g.roundRect(w * 0.20, -h * 0.28, 20 * s, 20 * s, 4 * s).fill(0xf6d98a)
            .stroke({ width: 3, color: 0x6b4a2f });
        house.addChild(g);
        return house;
    };

    VillageMap.prototype.smokeAt = function (layer, x, y, s) {
        for (var i = 0; i < 4; i++) {
            var puff = new this.PIXI.Graphics()
                .circle(0, 0, 11 * s)
                .fill({ color: 0xf4efe6, alpha: 0.5 });
            puff.position.set(x, y);
            layer.addChild(puff);
            this.animated.smoke.push({ node: puff, x: x, y: y, phase: i / 4 });
        }
    };

    VillageMap.prototype.buildingFor = function (place, m) {
        var PIXI = this.PIXI;
        var s = m.ui;
        var box = new PIXI.Container();
        var g = new PIXI.Graphics();
        box.addChild(g);

        switch (place.id) {
            case "square": {
                // Well with shimmering water, flag, benches.
                g.circle(0, 6 * s, 30 * s).fill(0x8d8578)
                    .stroke({ width: 4, color: 0x5d554a });
                var water = new PIXI.Graphics()
                    .circle(0, 0, 19 * s).fill(0x6fb3c9);
                water.position.set(0, 6 * s);
                box.addChild(water);
                this.animated.water = water;
                g.rect(-3 * s, -96 * s, 6 * s, 96 * s).fill(0x6b4a2f);
                var flag = new PIXI.Container();
                flag.position.set(3 * s, -94 * s);
                flag.addChild(new PIXI.Graphics()
                    .poly([0, 0, 44 * s, 10 * s, 0, 24 * s]).fill(0xc75146));
                box.addChild(flag);
                this.animated.flag = flag;
                g.roundRect(-66 * s, 22 * s, 42 * s, 10 * s, 4 * s).fill(0x8a6a45);
                g.roundRect(26 * s, 22 * s, 42 * s, 10 * s, 4 * s).fill(0x8a6a45);
                g.roundRect(-58 * s, -34 * s, 24 * s, 24 * s, 3 * s).fill(0xa67c52);
                g.circle(52 * s, -22 * s, 13 * s).fill(0x9c6b43);
                break;
            }
            case "bakery": {
                box.addChild(this.house(104 * s, 76 * s, 0xf3e2c2, 0xb45f3d, s));
                var oven = new PIXI.Graphics();
                oven.roundRect(34 * s, -78 * s, 18 * s, 42 * s, 4 * s).fill(0x9c8d7c);
                oven.ellipse(0, 34 * s, 17 * s, 10 * s).fill(0xe0a458)
                    .stroke({ width: 3, color: 0xa96f2e });
                box.addChild(oven);
                this.smokeAt(box, 43 * s, -84 * s, s);
                break;
            }
            case "market": {
                box.addChild(this.house(92 * s, 66 * s, 0xeed9ae, 0x8a5a3b, s));
                [-58, 0, 58].forEach(function (offset, i) {
                    var stall = new PIXI.Graphics();
                    var x = offset * s;
                    var y = 40 * s;
                    stall.rect(x - 30 * s, y, 60 * s, 24 * s).fill(0x8a6a45);
                    for (var stripe = 0; stripe < 5; stripe++) {
                        stall.poly([
                            x - 36 * s + stripe * 15 * s, y - 22 * s,
                            x - 21 * s + stripe * 15 * s, y - 22 * s,
                            x - 16 * s + stripe * 15 * s, y - 2 * s,
                            x - 31 * s + stripe * 15 * s, y - 2 * s
                        ]).fill(stripe % 2 ? 0xf3e2c2 :
                            [0xc75146, 0x3f7d74, 0xd9a441][i]);
                    }
                    stall.circle(x - 14 * s, y + 8 * s, 7 * s).fill(0xd9a441);
                    stall.circle(x + 2 * s, y + 8 * s, 7 * s).fill(0xc75146);
                    stall.circle(x + 17 * s, y + 8 * s, 7 * s).fill(0x7d9a55);
                    box.addChild(stall);
                });
                break;
            }
            case "chief-house": {
                box.addChild(this.house(122 * s, 88 * s, 0xf6ead2, 0x7c4a32, s));
                var store = this.house(62 * s, 52 * s, 0xdcc49c, 0x8a5a3b, s);
                store.position.set(-78 * s, 18 * s);
                box.addChild(store);
                var fence = new PIXI.Graphics();
                for (var i = -4; i <= 4; i++) {
                    fence.rect(i * 17 * s - 3 * s, 48 * s, 6 * s, 24 * s)
                        .fill(0x8a6a45);
                }
                fence.rect(-72 * s, 56 * s, 144 * s, 5 * s).fill(0x8a6a45);
                box.addChild(fence);
                break;
            }
            case "farm": {
                var barn = this.house(84 * s, 62 * s, 0xb45f3d, 0x7c4a32, s);
                barn.position.set(-96 * s, -34 * s);
                box.addChild(barn);
                [[86, -30], [122, 8], [-128, 34]].forEach(function (p) {
                    g.circle(p[0] * s, p[1] * s, 24 * s).fill(0xe3c26a)
                        .stroke({ width: 4, color: 0xb99545 });
                    g.circle(p[0] * s, p[1] * s, 12 * s)
                        .stroke({ width: 3, color: 0xb99545 });
                });
                for (var i = 0; i < 9; i++) {
                    var x = (-120 + i * 30) * s;
                    g.moveTo(x, 58 * s).lineTo(x - 5 * s, 34 * s)
                        .moveTo(x + 8 * s, 58 * s).lineTo(x + 13 * s, 36 * s)
                        .stroke({ width: 4, color: 0xd9b95c, cap: "round" });
                }
                break;
            }
            case "mine": {
                g.poly([-86 * s, 42 * s, -34 * s, -72 * s, 22 * s, -88 * s,
                        84 * s, 42 * s]).fill(0x77685a);
                g.poly([-34 * s, -72 * s, 22 * s, -88 * s, 44 * s, -30 * s,
                        -8 * s, -18 * s]).fill(0x8a7a68);
                g.roundRect(-30 * s, -34 * s, 60 * s, 76 * s, 28 * s).fill(0x241d18)
                    .stroke({ width: 7 * s, color: 0x6b4a2f });
                g.moveTo(-14 * s, 42 * s).lineTo(-34 * s, 82 * s)
                    .moveTo(14 * s, 42 * s).lineTo(34 * s, 82 * s)
                    .stroke({ width: 5, color: 0x5d554a, cap: "round" });
                g.roundRect(48 * s, 34 * s, 46 * s, 28 * s, 5 * s).fill(0x8a6a45);
                g.circle(60 * s, 68 * s, 9 * s).fill(0x3d342c);
                g.circle(84 * s, 68 * s, 9 * s).fill(0x3d342c);
                g.circle(70 * s, 30 * s, 13 * s).fill(0x9a8d78);
                g.circle(-66 * s, 52 * s, 16 * s).fill(0x9a8d78);
                break;
            }
            case "smithy": {
                box.addChild(this.house(100 * s, 74 * s, 0xe6d3b3, 0x4d443c, s));
                var forge = new PIXI.Graphics();
                forge.roundRect(36 * s, -84 * s, 20 * s, 48 * s, 4 * s).fill(0x7c6c5c);
                var glow = new PIXI.Graphics()
                    .circle(0, 0, 17 * s).fill({ color: 0xff8c42, alpha: 0.85 });
                glow.position.set(-38 * s, 28 * s);
                forge.circle(-38 * s, 28 * s, 24 * s).fill(0x5d4630);
                box.addChild(forge, glow);
                this.animated.forge = glow;
                this.smokeAt(box, 46 * s, -90 * s, s);
                var anvil = new PIXI.Graphics();
                anvil.poly([18 * s, 34 * s, 58 * s, 34 * s, 48 * s, 44 * s,
                            42 * s, 44 * s, 42 * s, 58 * s, 30 * s, 58 * s,
                            30 * s, 44 * s, 24 * s, 44 * s]).fill(0x59636e);
                box.addChild(anvil);
                break;
            }
            case "forest-road": {
                g.rect(-5 * s, -44 * s, 10 * s, 76 * s).fill(0x6b4a2f);
                g.poly([-6 * s, -44 * s, -58 * s, -36 * s, -6 * s, -24 * s])
                    .fill(0xa67c52);
                g.poly([6 * s, -22 * s, 56 * s, -14 * s, 6 * s, -4 * s])
                    .fill(0xa67c52);
                g.ellipse(-44 * s, 38 * s, 20 * s, 11 * s).fill(0x9a8d78);
                g.ellipse(46 * s, 42 * s, 15 * s, 9 * s).fill(0x9a8d78);
                box.addChild(this.tree(-72 * s, 28 * s, 0.85 * s, 0x3f6b45));
                box.addChild(this.tree(76 * s, 22 * s, 0.7 * s, 0x4d7a4e));
                break;
            }
            case "forest": {
                var spots = [[-58, 26, 1.05], [-18, -6, 1.25], [30, 18, 1.1],
                             [68, -18, 0.9], [-84, -28, 0.85], [6, 42, 0.8]];
                var tones = [0x33583c, 0x3f6b45, 0x4d7a4e];
                for (var j = 0; j < spots.length; j++) {
                    box.addChild(this.tree(
                        spots[j][0] * s, spots[j][1] * s,
                        spots[j][2] * s, tones[j % tones.length]));
                }
                g.ellipse(-34 * s, 52 * s, 18 * s, 9 * s).fill(0xa67c52);
                g.roundRect(38 * s, 44 * s, 52 * s, 14 * s, 7 * s).fill(0x8a6a45);
                break;
            }
            default: {
                g.circle(0, 0, 26 * s).fill(0xf3e2c2);
            }
        }
        return box;
    };

    VillageMap.prototype.drawPlace = function (placesLayer, labelsLayer, place, m) {
        var PIXI = this.PIXI;
        var pos = this.placePos(place, m);
        var container = new PIXI.Container();
        container.position.set(pos.x, pos.y);
        container.eventMode = "static";
        container.cursor = "pointer";
        container.hitArea = new PIXI.Circle(0, 0, 82 * m.ui);

        var ring = new PIXI.Graphics()
            .ellipse(0, 34 * m.ui, 72 * m.ui, 27 * m.ui)
            .stroke({
                width: place.current ? 6 : 4,
                color: place.current ? 0xf2c14e :
                    place.reachable ? 0xfff3cf : 0x6d6252,
                alpha: place.current ? 0.95 : place.reachable ? 0.8 : 0.35
            });
        container.addChild(ring);
        if (place.current || place.reachable) this.animated.rings.push(ring);

        var building = this.buildingFor(place, m);
        building.eventMode = "none";
        if (!place.current && !place.reachable) building.alpha = 0.48;
        container.addChild(building);

        var self = this;
        container.on("pointerover", function () {
            building.scale.set(1.06);
            ring.alpha = 1;
        });
        container.on("pointerout", function () {
            building.scale.set(1);
            ring.alpha = place.current ? 0.95 : place.reachable ? 0.8 : 0.35;
        });
        container.on("pointertap", function () { self.onPlaceTap(place); });
        placesLayer.addChild(container);

        // Label pill, kept above the day-part tint so it stays readable.
        var labelOffsets = {
            "square": [0, -112], "bakery": [76, 72], "market": [-86, 88],
            "chief-house": [-70, 84], "farm": [-128, 68], "mine": [-92, 62],
            "smithy": [-84, 82], "forest-road": [84, 72], "forest": [26, -104]
        };
        var offset = labelOffsets[place.id] || [0, 76];
        var label = new PIXI.Container();
        label.position.set(pos.x + offset[0] * m.ui, pos.y + offset[1] * m.ui);
        label.eventMode = "none";
        var text = new PIXI.Text({
            text: SHORT_LABEL[place.id] || place.name,
            style: {
                fontFamily: "Tahoma, 'Segoe UI', 'Noto Naskh Arabic', sans-serif",
                fontSize: m.labelFont,
                fontWeight: "bold",
                fill: place.current ? 0x2b1d08 : 0xfff6df,
                align: "center"
            }
        });
        text.anchor.set(0.5);
        var pill = new PIXI.Graphics()
            .roundRect(-text.width / 2 - 16, -m.labelFont * 0.72,
                text.width + 32, m.labelFont * 1.44, m.labelFont * 0.72)
            .fill({
                color: place.current ? 0xf2c14e : 0x2e251c,
                alpha: place.current || place.reachable ? 0.92 : 0.72
            })
            .stroke({
                width: 2,
                color: place.current ? 0xfff3cf : 0xd9a441,
                alpha: place.reachable || place.current ? 0.9 : 0.4
            });
        label.addChild(pill, text);
        if (!place.current && !place.reachable) label.alpha = 0.78;
        labelsLayer.addChild(label);

        // People are drawn only when the core says the player may
        // know the count here; otherwise presentCount is null and
        // this place honestly shows nobody.
        if (place.presentCount !== null && place.presentCount !== undefined) {
            var people = new PIXI.Container();
            people.position.copyFrom(pos);
            people.eventMode = "none";
            var shown = Math.min(place.presentCount, 6);
            var tones = [0xc75146, 0x3f7d74, 0xd9a441, 0x6a7fb8, 0x9a6bb8, 0x7d9a55];
            for (var i = 0; i < shown; i++) {
                var angle = (i / Math.max(1, shown)) * Math.PI * 1.5 + 0.5;
                var px = Math.cos(angle) * 58 * m.ui;
                var py = 30 * m.ui + Math.sin(angle) * 18 * m.ui;
                var person = new PIXI.Graphics();
                person.circle(px, py - 12 * m.ui, 6 * m.ui).fill(0xf0c8a0);
                person.roundRect(px - 6 * m.ui, py - 6 * m.ui,
                    12 * m.ui, 17 * m.ui, 5 * m.ui).fill(tones[i % tones.length]);
                people.addChild(person);
            }
            var badge = new PIXI.Container();
            badge.position.set(58 * m.ui, -58 * m.ui);
            var badgeText = new PIXI.Text({
                text: faDigits(place.presentCount),
                style: {
                    fontFamily: "Tahoma, 'Segoe UI', sans-serif",
                    fontSize: Math.max(20, m.labelFont * 0.78),
                    fontWeight: "bold",
                    fill: 0x2b1d08,
                    align: "center"
                }
            });
            badgeText.anchor.set(0.5);
            var badgeBg = new PIXI.Graphics()
                .circle(0, 0, Math.max(17, badgeText.width / 2 + 9))
                .fill(0xf2c14e)
                .stroke({ width: 3, color: 0xfff3cf });
            badge.addChild(badgeBg, badgeText);
            people.addChild(badge);
            labelsLayer.addChild(people);
        }
    };

    VillageMap.prototype.drawLanterns = function (layer, m) {
        var spots = ["square", "market", "bakery", "chief-house"];
        var self = this;
        spots.forEach(function (id) {
            var place = self.placeById(id);
            if (!place) return;
            var pos = self.placePos(place, m);
            var lantern = new self.PIXI.Container();
            lantern.position.set(pos.x - 62 * m.ui, pos.y - 34 * m.ui);
            lantern.eventMode = "none";
            var g = new self.PIXI.Graphics();
            g.circle(0, 0, 34 * m.ui).fill({ color: 0xffc46b, alpha: 0.20 });
            g.circle(0, 0, 17 * m.ui).fill({ color: 0xffc46b, alpha: 0.30 });
            g.roundRect(-7 * m.ui, -10 * m.ui, 14 * m.ui, 20 * m.ui, 4 * m.ui)
                .fill(0xffd98a).stroke({ width: 3, color: 0x6b4a2f });
            g.rect(-2 * m.ui, 10 * m.ui, 4 * m.ui, 34 * m.ui).fill(0x6b4a2f);
            lantern.addChild(g);
            lantern.visible = false;
            layer.addChild(lantern);
            self.lanterns.push(lantern);
        });
    };

    VillageMap.prototype.drawPlayer = function (layer, m) {
        var PIXI = this.PIXI;
        var s = m.ui * 1.08;
        var girl = this.state.playerGenderFa === "دختر";
        var container = new PIXI.Container();
        container.eventMode = "none";
        var current = this.placeById(this.state.currentId);
        var stand = this.standPos(current, m);
        container.position.set(stand.x, stand.y);

        var shadow = new PIXI.Graphics()
            .ellipse(0, 24 * s, 24 * s, 8 * s)
            .fill({ color: 0x000000, alpha: 0.25 });
        container.addChild(shadow);

        function leg(x) {
            var legBox = new PIXI.Container();
            legBox.position.set(x * s, 8 * s);
            legBox.addChild(new PIXI.Graphics()
                .moveTo(0, 0).lineTo(0, 17 * s)
                .stroke({ width: 7 * s, color: 0x4d3a28, cap: "round" }));
            return legBox;
        }
        var legL = leg(-8);
        var legR = leg(8);
        container.addChild(legL, legR);

        var body = new PIXI.Container();
        var g = new PIXI.Graphics();
        if (girl) {
            g.roundRect(-17 * s, -48 * s, 34 * s, 42 * s, 14 * s).fill(0x5d3a2a);
            g.poly([-15 * s, -22 * s, 15 * s, -22 * s, 24 * s, 14 * s,
                    -24 * s, 14 * s]).fill(0x2f7d74);
            g.rect(-15 * s, -8 * s, 30 * s, 6 * s).fill(0xd9a441);
        } else {
            g.roundRect(-16 * s, -24 * s, 32 * s, 38 * s, 9 * s).fill(0x51689c);
            g.rect(-16 * s, 2 * s, 32 * s, 6 * s).fill(0x6b4a2f);
        }
        g.moveTo(-14 * s, -16 * s).lineTo(-26 * s, 4 * s)
            .moveTo(14 * s, -16 * s).lineTo(26 * s, 4 * s)
            .stroke({ width: 7 * s, color: girl ? 0x2f7d74 : 0x51689c, cap: "round" });
        g.circle(0, -38 * s, 15 * s).fill(0xf0c8a0);
        if (girl) {
            g.roundRect(-16 * s, -55 * s, 32 * s, 13 * s, 6 * s).fill(0xc75146);
        } else {
            g.poly([-16 * s, -44 * s, 16 * s, -44 * s, 10 * s, -56 * s,
                    -10 * s, -56 * s]).fill(0x8a5a3b);
        }
        body.addChild(g);

        var tag = new PIXI.Text({
            text: "تو",
            style: {
                fontFamily: "Tahoma, 'Segoe UI', sans-serif",
                fontSize: Math.max(19, m.labelFont * 0.72),
                fontWeight: "bold",
                fill: 0xfff6df,
                stroke: { color: 0x2e251c, width: 5 },
                align: "center"
            }
        });
        tag.anchor.set(0.5);
        tag.position.set(0, -72 * s);
        body.addChild(tag);
        container.addChild(body);
        layer.addChild(container);
        return { container: container, body: body, legL: legL, legR: legR };
    };

    window.textGameVillageMap = {
        create: async function (host, dotnet, stateJson) {
            var existing = instances.get(host);
            if (existing) existing.destroy();
            var map = new VillageMap(host, dotnet, JSON.parse(stateJson));
            instances.set(host, map);
            try {
                return await map.init();
            } catch (error) {
                // WebGL/script failure degrades to fallback buttons;
                // it must not surface as Blazor's red error bar.
                map.destroy();
                instances.delete(host);
                return false;
            }
        },
        update: function (host, stateJson) {
            var map = instances.get(host);
            if (!map) return false;
            try {
                map.setState(JSON.parse(stateJson));
                return !map.failed;
            } catch (error) {
                map.fail();
                return false;
            }
        },
        destroy: function (host) {
            var map = instances.get(host);
            if (map) {
                map.destroy();
                instances.delete(host);
            }
        }
    };
})();
