window.navigator = { userAgent: __userAgent, appVersion: __userAgent.replace(/^Mozilla\//, ""), platform: "Win32", language: "en-US", languages: ["en-US"], onLine: true };
window.screen = { width: __screenWidth, height: __screenHeight,
    availWidth: __screenAvailWidth, availHeight: __screenAvailHeight,
    availLeft: __screenAvailLeft, availTop: __screenAvailTop, colorDepth: 24, pixelDepth: 24,
    orientation: { type: "landscape-primary", angle: 0 } };
Object.defineProperties(window, {
    screenX: {get: () => __screenX(), configurable: true}, screenY: {get: () => __screenY(), configurable: true},
    screenLeft: {get: () => window.screenX, configurable: true}, screenTop: {get: () => window.screenY, configurable: true}
});
function __urlParts(value) {
    let match = String(value).match(/^([a-z][a-z\d+.-]*:)(?:\/\/([^/?#]*))?([^?#]*)(\?[^#]*)?(#.*)?$/i);
    if (!match) throw new TypeError("Invalid URL");
    return {protocol: match[1], host: match[2] || "", pathname: match[3] || "/",
        search: match[4] || "", hash: match[5] || ""};
}
class URLSearchParams {
    constructor(input = "") {
        this.entriesList = [];
        if (typeof input === "string") {
            for (let pair of input.replace(/^\?/, "").split("&")) {
                if (!pair) continue;
                let i = pair.indexOf("="), decode = x => decodeURIComponent(x.replace(/\+/g, " "));
                this.entriesList.push([decode(i < 0 ? pair : pair.slice(0, i)), decode(i < 0 ? "" : pair.slice(i + 1))]);
            }
        } else if (input && typeof input[Symbol.iterator] === "function") {
            for (let pair of input) this.append(pair[0], pair[1]);
        } else if (input) for (let k of Object.keys(input)) this.append(k, input[k]);
    }
    append(k, v) { this.entriesList.push([String(k), String(v)]); if (this.changed) this.changed(); }
    get(k) { let p = this.entriesList.find(p => p[0] === String(k)); return p ? p[1] : null; }
    getAll(k) { return this.entriesList.filter(p => p[0] === String(k)).map(p => p[1]); }
    has(k) { return this.get(k) !== null; }
    delete(k) { this.entriesList = this.entriesList.filter(p => p[0] !== String(k)); if (this.changed) this.changed(); }
    set(k, v) { k = String(k); let i = this.entriesList.findIndex(p => p[0] === k);
        this.entriesList = this.entriesList.filter(p => p[0] !== k);
        this.entriesList.splice(i < 0 ? this.entriesList.length : i, 0, [k, String(v)]); if (this.changed) this.changed(); }
    entries() { return this.entriesList[Symbol.iterator](); }
    keys() { return this.entriesList.map(p => p[0])[Symbol.iterator](); }
    values() { return this.entriesList.map(p => p[1])[Symbol.iterator](); }
    forEach(fn, self) { for (let [k,v] of this.entriesList) fn.call(self, v, k, this); }
    [Symbol.iterator]() { return this.entries(); }
    toString() { let enc = s => encodeURIComponent(s).replace(/%20/g, "+").replace(/[!'()~]/g, c => "%" + c.charCodeAt(0).toString(16).toUpperCase());
        return this.entriesList.map(([k,v]) => enc(k) + "=" + enc(v)).join("&"); }
}
class URL {
    constructor(input, base) {
        let href = __url(String(input), base == null ? "" : String(base));
        if (!href) throw new TypeError("Invalid URL");
        this.href = href;
    }
    get href() { return this.__href; }
    set href(v) { let href = __url(String(v), ""); if (!href) throw new TypeError("Invalid URL"); this.__href = href; }
    get protocol() { return __urlParts(this.href).protocol; }
    get host() { return __urlParts(this.href).host; }
    get hostname() { return this.host.replace(/:\d+$/, ""); }
    get port() { return (this.host.match(/:(\d+)$/) || [,""])[1]; }
    get pathname() { return __urlParts(this.href).pathname; }
    get search() { return __urlParts(this.href).search; }
    set search(v) { let p = __urlParts(this.href); this.href = p.protocol + (p.host ? "//" + p.host : "") + p.pathname + (v ? "?" + String(v).replace(/^\?/, "") : "") + p.hash; }
    get hash() { return __urlParts(this.href).hash; }
    get origin() { return this.host ? this.protocol + "//" + this.host : "null"; }
    get searchParams() {
        let params = new URLSearchParams(this.search);
        params.changed = () => { this.search = params.toString(); };
        return params;
    }
    toString() { return this.href; }
    toJSON() { return this.href; }
}
window.URL = URL;
window.URLSearchParams = URLSearchParams;
window.location = {
    get href() { return __location; },
    set href(value) { __navigate(String(value)); },
    assign(value) { this.href = value; },
    replace(value) { this.href = value; },
    reload() { __navigate(__location); },
    toString() { return this.href; }
};
var __historyEntries = [{ state: null, url: __location }], __historyIndex = 0;
window.history = {
    get length() { return __historyEntries.length; },
    get state() { return __historyEntries[__historyIndex].state; },
    pushState(state, unused, url) {
        let next = url == null ? __location : new URL(String(url), __location).href;
        if (new URL(next).origin !== new URL(__location).origin) throw new DOMException("History state URL must be same-origin", "SecurityError");
        __historyEntries.splice(++__historyIndex);
        __historyEntries.push({ state, url: next });
        __location = next;
    },
    replaceState(state, unused, url) {
        let next = url == null ? __location : new URL(String(url), __location).href;
        if (new URL(next).origin !== new URL(__location).origin) throw new DOMException("History state URL must be same-origin", "SecurityError");
        __historyEntries[__historyIndex] = { state, url: next };
        __location = next;
    },
    go(delta) { let index = Math.max(0, Math.min(__historyEntries.length - 1, __historyIndex + (Number(delta) || 0))); if (index !== __historyIndex) { __historyIndex = index; __location = __historyEntries[index].url; window.dispatchEvent(new Event("popstate")); } },
    back() { this.go(-1); }, forward() { this.go(1); }
};
for (let key of ["protocol", "host", "hostname", "port", "pathname", "search", "hash", "origin"])
    Object.defineProperty(window.location, key, {get() { return new URL(__location)[key]; }});
Object.defineProperty(document, "URL", {get() { return __location; }});
Object.defineProperty(document, "baseURI", {get() { return __location; }});
window.localStorage = {
    get length() { return Number(__storage("length", "", "")); },
    key(i) { return __storage("key", String(i), ""); },
    getItem(k) { return __storage("get", String(k), ""); },
    setItem(k, v) { __storage("set", String(k), String(v)); },
    removeItem(k) { __storage("remove", String(k), ""); },
    clear() { __storage("clear", "", ""); }
};
var __performanceStart = Date.now();
var __navigationEntry = { name: __location, entryType: "navigation", type: "navigate", startTime: 0,
    responseStart: 0, responseEnd: 0, domInteractive: 0, domContentLoadedEventEnd: 0, loadEventEnd: 0, duration: 0 };
window.performance = {
    timeOrigin: __performanceStart, now: () => Date.now() - __performanceStart,
    getEntriesByType: type => type === "navigation" ? [__navigationEntry] : [],
    getEntriesByName: name => name === __location ? [__navigationEntry] : [],
    getEntries: () => [__navigationEntry],
    timing: { navigationStart: __performanceStart, responseStart: __performanceStart, responseEnd: __performanceStart }
};
window.performance.getEntriesByType("navigation");
Object.defineProperty(window, "performance", {configurable:true, writable:true, value:window.performance});
Object.defineProperties(window, {
    innerWidth: {get: () => __viewport("width")}, innerHeight: {get: () => __viewport("height")},
    devicePixelRatio: {value: 1, configurable: true}
});
var __mediaQueries = new Set();
function __matchesMedia(query) {
    return query.toLowerCase().split(",").some(part => {
        let negate = /^\s*not\s/.test(part);
        part = part.replace(/^\s*(?:not|only)\s+/, "");
        let ok = part.split(/\s+and\s+/).every(feature => {
            feature = feature.trim();
            if (feature === "all" || feature === "screen") return true;
            let m = feature.match(/^\(\s*([\w-]+)\s*:\s*([^)]*)\)$/);
            if (!m) return false;
            let key = m[1], val = m[2].trim();
            if (key === "orientation") return val === (innerWidth > innerHeight ? "landscape" : "portrait");
            if (key === "prefers-color-scheme") return val === "light";
            if (key === "prefers-reduced-motion") return val === "no-preference";
            let dim = key.match(/^(?:(min|max)-)?(width|height)$/), n = val.match(/^([\d.]+)(px|em|rem)$/);
            if (!dim || !n) return false;
            let actual = dim[2] === "width" ? innerWidth : innerHeight, limit = Number(n[1]) * (n[2] === "px" ? 1 : 16);
            return dim[1] === "min" ? actual >= limit : dim[1] === "max" ? actual <= limit : actual === limit;
        });
        return negate ? !ok : ok;
    });
}
class MediaQueryList extends EventTarget {
    constructor(query) { super(); this.media = String(query); this.matches = __matchesMedia(this.media); __mediaQueries.add(this); }
    addListener(fn) { this.addEventListener("change", fn); }
    removeListener(fn) { this.removeEventListener("change", fn); }
}
window.matchMedia = query => new MediaQueryList(query);
function __resize() {
    for (let query of __mediaQueries) {
        let matches = __matchesMedia(query.media);
        if (matches !== query.matches) { query.matches = matches; let e = new Event("change"); e.matches = matches; e.media = query.media; query.dispatchEvent(e); }
    }
    window.dispatchEvent(new Event("resize"));
}
window.requestAnimationFrame = fn => setTimeout(() => fn(performance.now()), 16);
window.cancelAnimationFrame = clearTimeout;
var __windowAddEventListener = window.addEventListener;
var __windowRemoveEventListener = window.removeEventListener;
var __windowDispatchEvent = window.dispatchEvent;
window.addEventListener = function() { return __windowAddEventListener.apply(window, arguments); };
window.removeEventListener = function() { return __windowRemoveEventListener.apply(window, arguments); };
window.dispatchEvent = function() { return __windowDispatchEvent.apply(window, arguments); };
class PopupWindowProxy {
    constructor(id) { this.__popupId = id; this.location = {
        replace: url => __popupAction(id, "navigate", String(__url(String(url), location.href))),
        assign: url => __popupAction(id, "navigate", String(__url(String(url), location.href)))
    }; }
    get closed() { return __popupAction(this.__popupId, "closed", "") === "true"; }
    close() { __popupAction(this.__popupId, "close", ""); }
    focus() { __popupAction(this.__popupId, "focus", ""); }
    blur() { __popupAction(this.__popupId, "blur", ""); }
    moveTo(x, y) { __popupAction(this.__popupId, "move", Math.round(Number(x)) + "," + Math.round(Number(y))); }
    moveBy(x, y) { this.moveTo(window.screenX + Number(x), window.screenY + Number(y)); }
    resizeTo(width, height) { __popupAction(this.__popupId, "resize", Math.round(Number(width)) + "," + Math.round(Number(height))); }
    resizeBy(width, height) { this.resizeTo(innerWidth + Number(width), innerHeight + Number(height)); }
    postMessage(data, targetOrigin) { __postMessage(this.__popupId, JSON.stringify(data), targetOrigin == null ? "*" : String(targetOrigin)); }
}
window.open = function(url, name, features) {
    let id = __popupOpen(String(url == null || url === "" ? location.href : __url(String(url), location.href)),
        String(name || ""), String(features || ""));
    return id ? new PopupWindowProxy(id) : null;
};
window.focus = function() { __popupAction(__windowId, "focus", ""); };
window.blur = function() { __popupAction(__windowId, "blur", ""); };
Object.defineProperty(window, "opener", {configurable: true, get: () => __openerId ? new PopupWindowProxy(__openerId) : null});
Object.defineProperty(window, "closed", {configurable: true, get: () => __popupAction(__windowId, "closed", "") === "true"});
window.__receiveMessage = function(json, origin) {
    let data;
    try { data = JSON.parse(String(json)); } catch (e) { data = null; }
    let event = new MessageEvent("message", {data, origin: String(origin || "null"), source: window.opener});
    window.dispatchEvent(event);
};
if (!window.queueMicrotask) window.queueMicrotask = fn => Promise.resolve().then(fn);
if (!Array.prototype.at) Object.defineProperty(Array.prototype, "at", {value: function(i) {
    i = Math.trunc(Number(i)) || 0; if (i < 0) i += this.length; return this[i];
}, configurable:true, writable:true});
if (!String.prototype.startsWith) String.prototype.startsWith = function(s, i) { return this.slice(i || 0, (i || 0) + String(s).length) === String(s); };
if (!String.prototype.endsWith) String.prototype.endsWith = function(s) { return this.slice(-String(s).length) === String(s); };
class TextEncoder {
    get encoding() { return "utf-8"; }
    encode(value = "") {
        let binary = unescape(encodeURIComponent(String(value)));
        return Uint8Array.from(binary, c => c.charCodeAt(0));
    }
}
class TextDecoder {
    constructor(label = "utf-8") {
        if (!/^(utf-8|utf8)$/i.test(label)) throw new RangeError("Unsupported encoding");
    }
    get encoding() { return "utf-8"; }
    decode(bytes = new Uint8Array()) {
        let encoded = "";
        for (let b of bytes) encoded += "%" + b.toString(16).padStart(2, "0");
        return decodeURIComponent(encoded);
    }
}
window.TextEncoder = TextEncoder;
window.TextDecoder = TextDecoder;
if (!String.prototype.includes) String.prototype.includes = function(s, i) { return this.indexOf(s, i) !== -1; };
if (!Array.prototype.includes) Array.prototype.includes = function(v, i) { return this.indexOf(v, i) !== -1; };
if (!Object.entries) Object.entries = o => Object.keys(o).map(k => [k, o[k]]);
if (!Object.fromEntries) Object.fromEntries = entries => { let o = {}; for (let [k,v] of entries) o[k] = v; return o; };
