// Browser objects backed by the native document.
var window = globalThis, self = window;
var __wrappers = new Map(), __listeners = new WeakMap(), __timers = new Map(), __timerId = 0;
function __call(op, id, a, b) { return __dom(op, id, a == null ? "" : String(a), b == null ? "" : String(b)); }
function __list(s) { return s ? s.split(",").map(Number).map(__wrap) : []; }
function __wrap(id) {
    id = Number(id);
    if (id < 0) return null;
    if (!__wrappers.has(id)) __wrappers.set(id, id === 0 ? new Document(id) : new Node(id));
    return __wrappers.get(id);
}
class Event {
    constructor(type, options) {
        this.type = String(type); this.bubbles = !!(options && options.bubbles);
        this.cancelable = !!(options && options.cancelable); this.defaultPrevented = false;
    }
    preventDefault() { if (this.cancelable) this.defaultPrevented = true; }
    stopPropagation() { this.__stop = true; }
}
class EventTarget {
    addEventListener(type, fn, options) {
        if (!fn) return;
        let map = __listeners.get(this);
        if (!map) __listeners.set(this, map = new Map());
        let list = map.get(type) || [];
        if (!list.some(x => x.fn === fn)) list.push({fn, once: !!(options && options.once)});
        map.set(type, list);
    }
    removeEventListener(type, fn) {
        let map = __listeners.get(this), list = map && map.get(type);
        if (list) map.set(type, list.filter(x => x.fn !== fn));
    }
    dispatchEvent(event) {
        event.target = this;
        let current = this;
        while (current) {
            event.currentTarget = current;
            let map = __listeners.get(current), list = map && map.get(event.type);
            if (list) for (let item of list.slice()) {
                if (item.once) current.removeEventListener(event.type, item.fn);
                try { if (typeof item.fn === "function") item.fn.call(current, event); else item.fn.handleEvent(event); }
                catch (e) { console.error(String(e)); }
            }
            let handler = current["on" + event.type];
            if (!handler && current instanceof Node && current.nodeType === 1) {
                let source = current.getAttribute("on" + event.type);
                if (source) {
                    try { handler = new Function("event", source); }
                    catch (e) { console.error(String(e)); }
                }
            }
            if (typeof handler === "function") {
                try { if (handler.call(current, event) === false) event.preventDefault(); }
                catch (e) { console.error(String(e)); }
            }
            if (!event.bubbles || event.__stop) break;
            current = current instanceof Document ? window : current.parentNode;
        }
        return !event.defaultPrevented;
    }
}
class Node extends EventTarget {
    constructor(id) { super(); this.__id = id; }
    get nodeType() { return Number(__call("type", this.__id)); }
    get tagName() { return __call("tag", this.__id); }
    get nodeName() { return this.nodeType === 3 ? "#text" : this.nodeType === 9 ? "#document" : this.tagName; }
    get parentNode() { return __wrap(__call("parent", this.__id)); }
    get parentElement() { let p = this.parentNode; return p && p.nodeType === 1 ? p : null; }
    get childNodes() { return __list(__call("children", this.__id)); }
    get children() { return this.childNodes.filter(n => n.nodeType === 1); }
    get firstChild() { return this.childNodes[0] || null; }
    get lastChild() { let c = this.childNodes; return c[c.length - 1] || null; }
    get firstElementChild() { return this.children[0] || null; }
    get lastElementChild() { let c = this.children; return c[c.length - 1] || null; }
    get nextElementSibling() { let n = this.nextSibling; while (n && n.nodeType !== 1) n = n.nextSibling; return n; }
    get nextSibling() {
        let c = this.parentNode && this.parentNode.childNodes;
        return c ? c[c.indexOf(this) + 1] || null : null;
    }
    get textContent() { return __call("content", this.__id); }
    set textContent(v) { __call("contentSet", this.__id, v); }
    get innerText() { return this.textContent; }
    set innerText(v) { this.textContent = v; }
    get innerHTML() { return __call("inner", this.__id); }
    set innerHTML(v) { __call("innerSet", this.__id, v); }
    getAttribute(name) { return __call("get", this.__id, name); }
    setAttribute(name, value) { __call("set", this.__id, name, value); }
    removeAttribute(name) { __call("unset", this.__id, name); }
    hasAttribute(name) { return this.getAttribute(name) !== null; }
    get id() { return this.getAttribute("id") || ""; }
    set id(v) { this.setAttribute("id", v); }
    get className() { return this.getAttribute("class") || ""; }
    set className(v) { this.setAttribute("class", v); }
    get value() { return __call("value", this.__id); }
    set value(v) { __call("valueSet", this.__id, v); }
    get checked() { return __call("checked", this.__id) === "true"; }
    set checked(v) { __call("checkedSet", this.__id, !!v); }
    get classList() {
        let el = this, read = () => el.className.split(/\s+/).filter(Boolean);
        return {
            contains: x => read().includes(x),
            add: (...xs) => { el.className = [...new Set(read().concat(xs))].join(" "); },
            remove: (...xs) => { el.className = read().filter(x => !xs.includes(x)).join(" "); },
            toggle: (x, force) => {
                let has = read().includes(x), want = force === undefined ? !has : !!force;
                if (want && !has) el.classList.add(x);
                if (!want && has) el.classList.remove(x);
                return want;
            }
        };
    }
    get dataset() {
        let el = this, attr = k => "data-" + String(k).replace(/[A-Z]/g, c => "-" + c.toLowerCase());
        return new Proxy({}, {
            get: (o, k) => el.getAttribute(attr(k)) ?? undefined,
            set: (o, k, v) => { el.setAttribute(attr(k), v); return true; },
            deleteProperty: (o, k) => { el.removeAttribute(attr(k)); return true; }
        });
    }
    get style() {
        let el = this;
        let key = s => String(s).replace(/[A-Z]/g, c => "-" + c.toLowerCase());
        let read = () => {
            let result = new Map();
            for (let part of (el.getAttribute("style") || "").split(";")) {
                let i = part.indexOf(":");
                if (i > 0) result.set(part.slice(0, i).trim().toLowerCase(), part.slice(i + 1).trim());
            }
            return result;
        };
        let set = (name, value) => {
            let m = read();
            if (value === "") m.delete(key(name)); else m.set(key(name), String(value));
            el.setAttribute("style", [...m].map(([k,v]) => k + ":" + v).join(";"));
        };
        return new Proxy({
            setProperty: set,
            getPropertyValue: name => read().get(key(name)) || "",
            removeProperty: name => { let old = read().get(key(name)) || ""; set(name, ""); return old; }
        }, {
            get: (obj, name) => name === "cssText" ? el.getAttribute("style") || "" :
                name in obj ? obj[name] : read().get(key(name)) || "",
            set: (obj, name, value) => {
                if (name === "cssText") el.setAttribute("style", value); else set(name, value);
                return true;
            }
        });
    }
    appendChild(n) { __call("insert", this.__id, n.__id, -1); return n; }
    insertBefore(n, before) { __call("insert", this.__id, n.__id, before ? before.__id : -1); return n; }
    removeChild(n) { if (n.parentNode === this) __call("remove", n.__id); return n; }
    remove() { __call("remove", this.__id); }
    focus() { __active = this; __call("focus", this.__id); }
    querySelectorAll(s) { return __query(this, s); }
    querySelector(s) { return this.querySelectorAll(s)[0] || null; }
    matches(s) { return String(s).split(",").some(part => __matches(this, part.trim())); }
    closest(s) { for (let n = this; n && n.nodeType === 1; n = n.parentElement) if (n.matches(s)) return n; return null; }
    contains(n) { for (; n; n = n.parentNode) if (n === this) return true; return false; }
    getElementsByTagName(s) { return this.querySelectorAll(s); }
    getElementsByClassName(s) { return this.querySelectorAll("." + s.trim().split(/\s+/).join(".")); }
    click() { this.dispatchEvent(new Event("click", {bubbles:true, cancelable:true})); }
}
function __matches(node, selector) {
    if (node.nodeType !== 1) return false;
    let tag = selector.match(/^(\*|[\w-]+)/);
    if (tag && tag[0] !== "*" && node.tagName !== tag[0].toUpperCase()) return false;
    let parts = selector.slice(tag ? tag[0].length : 0).match(/#[\w-]+|\.[\w-]+|\[[^\]]+\]/g) || [];
    if ((tag ? tag[0].length : 0) + parts.join("").length !== selector.length) return false;
    return parts.every(p => {
        if (p[0] === "#") return node.id === p.slice(1);
        if (p[0] === ".") return node.classList.contains(p.slice(1));
        let m = p.match(/^\[([^=\s]+)(?:\s*=\s*["']?([^"'\]]*)["']?)?\]$/);
        return m && (m[2] === undefined ? node.hasAttribute(m[1]) : node.getAttribute(m[1]) === m[2]);
    });
}
function __query(root, selector) {
    let groups = String(selector).split(",").map(s => s.trim().replace(/\s*>\s*/g, " > ").split(/\s+/)), result = [];
    function match(n, parts) {
        if (!__matches(n, parts[parts.length - 1])) return false;
        let p = n.parentElement;
        for (let i = parts.length - 2; i >= 0; i--) {
            if (parts[i] === ">") {
                if (!p || --i < 0 || !__matches(p, parts[i])) return false;
                p = p.parentElement;
                continue;
            }
            while (p && !__matches(p, parts[i])) p = p.parentElement;
            if (!p) return false;
            p = p.parentElement;
        }
        return true;
    }
    function visit(n) {
        for (let c of n.children) {
            if (groups.some(g => match(c, g))) result.push(c);
            visit(c);
        }
    }
    visit(root); return result;
}
class Document extends Node {
    get readyState() { return __readyState; }
    get activeElement() { return __active || this.body; }
    get documentElement() { return __wrap(__call("html", 0)); }
    get head() { return __wrap(__call("head", 0)); }
    get body() { return __wrap(__call("body", 0)); }
    get title() { return __call("title", 0); }
    set title(v) { __call("titleSet", 0, v); }
    createElement(tag) { return __wrap(__call("create", 0, tag)); }
    createTextNode(text) { return __wrap(__call("text", 0, text)); }
    getElementById(id) { return this.querySelectorAll("[id]").find(n => n.id === String(id)) || null; }
}
var document = __wrap(0);
var __active = null;
var __readyState = "loading";
window.document = document;
window.Event = Event;
window.addEventListener = EventTarget.prototype.addEventListener.bind(window);
window.removeEventListener = EventTarget.prototype.removeEventListener.bind(window);
window.dispatchEvent = EventTarget.prototype.dispatchEvent.bind(window);
var console = {};
for (let level of ["log", "warn", "error", "info", "debug"]) console[level] = (...args) => __log(args.map(String).join(" "));
function __timer(fn, delay, repeat, args) {
    let id = ++__timerId;
    __timers.set(id, () => typeof fn === "function" ? fn(...args) : (new Function(String(fn)))());
    __schedule(id, Math.max(1, Math.min(2147483647, Number(delay) || 0)), repeat);
    return id;
}
function setTimeout(fn, delay, ...args) { return __timer(fn, delay, false, args); }
function setInterval(fn, delay, ...args) { return __timer(fn, delay, true, args); }
function clearTimeout(id) { __timers.delete(Number(id)); __cancel(Number(id)); }
var clearInterval = clearTimeout;
function __tick(id, repeat) {
    let fn = __timers.get(id);
    if (!repeat) __timers.delete(id);
    if (fn) fn();
}
function __dispatch(id, type, bubbles, cancelable) {
    if (type === "click") __active = __wrap(id);
    return __wrap(id).dispatchEvent(new Event(type, {bubbles, cancelable}));
}
function getComputedStyle(el) {
    return new Proxy({getPropertyValue: name => __call("style", el.__id, name)}, {
        get: (obj, name) => name in obj ? obj[name] :
            __call("style", el.__id, String(name).replace(/[A-Z]/g, c => "-" + c.toLowerCase()))
    });
}
var __fetchId = 0, __fetches = new Map();
function fetch(url, options = {}) {
    return new Promise((resolve, reject) => {
        let id = ++__fetchId;
        __fetches.set(id, {resolve, reject});
        __fetch(id, String(url), String(options.method || "GET").toUpperCase(), String(options.body || ""));
    });
}
function __fetchDone(id, status, body, url) {
    let pending = __fetches.get(id);
    if (!pending) return;
    __fetches.delete(id);
    if (!status) { pending.reject(new TypeError("Network request failed")); return; }
    pending.resolve({
        status, url, ok: status >= 200 && status < 300,
        text: () => Promise.resolve(body),
        json: () => Promise.resolve().then(() => JSON.parse(body))
    });
}

// Standard browser conveniences for scripts running in the native document.
window.Node = Node;
window.Element = Node;
window.HTMLElement = Node;
window.Document = Document;
window.EventTarget = EventTarget;
window.navigator = { userAgent: "NativeBrowser/1.0", language: "en-US", languages: ["en-US"], onLine: true };
window.location = {
    href: __location,
    toString() { return this.href; }
};
function __urlParts(value) {
    let match = String(value).match(/^([a-z][a-z\d+.-]*:)(?:\/\/([^/?#]*))?([^?#]*)(\?[^#]*)?(#.*)?$/i);
    if (!match) throw new TypeError("Invalid URL");
    return {protocol: match[1], host: match[2] || "", pathname: match[3] || "/",
        search: match[4] || "", hash: match[5] || ""};
}
Object.assign(window.location, __urlParts(__location));
window.location.origin = window.location.host ? window.location.protocol + "//" + window.location.host : "null";
window.location.hostname = window.location.host.replace(/:\d+$/, "");
window.location.port = (window.location.host.match(/:(\d+)$/) || [,""])[1];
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
    append(k, v) { this.entriesList.push([String(k), String(v)]); }
    get(k) { let p = this.entriesList.find(p => p[0] === String(k)); return p ? p[1] : null; }
    getAll(k) { return this.entriesList.filter(p => p[0] === String(k)).map(p => p[1]); }
    has(k) { return this.get(k) !== null; }
    delete(k) { this.entriesList = this.entriesList.filter(p => p[0] !== String(k)); }
    set(k, v) { k = String(k); let i = this.entriesList.findIndex(p => p[0] === k);
        this.delete(k); this.entriesList.splice(i < 0 ? this.entriesList.length : i, 0, [k, String(v)]); }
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
    get searchParams() { return new URLSearchParams(this.search); }
    toString() { return this.href; }
    toJSON() { return this.href; }
}
window.URL = URL;
window.URLSearchParams = URLSearchParams;
window.performance = { now: (() => { let start = Date.now(); return () => Date.now() - start; })() };
window.requestAnimationFrame = fn => setTimeout(() => fn(performance.now()), 16);
window.cancelAnimationFrame = clearTimeout;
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
class CustomEvent extends Event {
    constructor(type, options = {}) { super(type, options); this.detail = options.detail === undefined ? null : options.detail; }
}
window.CustomEvent = CustomEvent;
var __alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
if (!window.btoa) window.btoa = function(value) {
    let s = String(value), out = "";
    for (let i = 0; i < s.length; i += 3) {
        let a = s.charCodeAt(i), b = s.charCodeAt(i + 1), c = s.charCodeAt(i + 2);
        if (a > 255 || b > 255 || c > 255) throw new TypeError("Invalid binary string");
        out += __alphabet[a >> 2] + __alphabet[((a & 3) << 4) | (b >> 4)] +
            (i + 1 < s.length ? __alphabet[((b & 15) << 2) | (c >> 6)] : "=") +
            (i + 2 < s.length ? __alphabet[c & 63] : "=");
    }
    return out;
};
if (!window.atob) window.atob = function(value) {
    let s = String(value).replace(/\s/g, "").replace(/=+$/, ""), out = "", bits = 0, count = 0;
    if (s.length % 4 === 1) throw new TypeError("Invalid base64");
    for (let c of s) {
        let n = __alphabet.indexOf(c);
        if (n < 0) throw new TypeError("Invalid base64");
        bits = (bits << 6) | n; count += 6;
        if (count >= 8) { count -= 8; out += String.fromCharCode((bits >> count) & 255); }
    }
    return out;
};
