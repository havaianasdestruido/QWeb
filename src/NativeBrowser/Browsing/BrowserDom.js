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
    stopImmediatePropagation() { this.__stop = this.__immediate = true; }
}
class EventTarget {
    addEventListener(type, fn, options) {
        if (!fn) return;
        let map = __listeners.get(this);
        if (!map) __listeners.set(this, map = new Map());
        let list = map.get(type) || [];
        let capture = typeof options === "boolean" ? options : !!(options && options.capture);
        if (!list.some(x => x.fn === fn && x.capture === capture))
            list.push({fn, capture, once: !!(options && options.once)});
        map.set(type, list);
    }
    removeEventListener(type, fn, options) {
        let map = __listeners.get(this), list = map && map.get(type);
        let capture = typeof options === "boolean" ? options : !!(options && options.capture);
        if (list) map.set(type, list.filter(x => x.fn !== fn || x.capture !== capture));
    }
    dispatchEvent(event) {
        event.target = this;
        let path = [this], current = this;
        while (current instanceof Node && current.parentNode) { current = current.parentNode; path.push(current); }
        if (current instanceof Document) path.push(window);
        function invoke(current, capture, phase) {
            event.currentTarget = current;
            event.eventPhase = phase;
            let map = __listeners.get(current), list = map && map.get(event.type);
            if (list) for (let item of list.slice()) {
                if (item.capture !== capture) continue;
                if (item.once) current.removeEventListener(event.type, item.fn, capture);
                try { if (typeof item.fn === "function") item.fn.call(current, event); else item.fn.handleEvent(event); }
                catch (e) { console.error(String(e)); }
                if (event.__immediate) return;
            }
            if (capture) return;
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
        }
        for (let i = path.length - 1; i > 0 && !event.__stop; i--) invoke(path[i], true, 1);
        if (!event.__stop) {
            invoke(this, true, 2);
            if (!event.__immediate) invoke(this, false, 2);
        }
        if (event.bubbles)
            for (let i = 1; i < path.length && !event.__stop; i++) invoke(path[i], false, 3);
        event.currentTarget = null;
        event.eventPhase = 0;
        return !event.defaultPrevented;
    }
}
class Node extends EventTarget {
    constructor(id) { super(); this.__id = id; }
    get nodeType() { return Number(__call("type", this.__id)); }
    get tagName() { return __call("tag", this.__id); }
    get nodeName() { return this.nodeType === 3 ? "#text" : this.nodeType === 9 ? "#document" : this.nodeType === 11 ? "#document-fragment" : this.tagName; }
    get parentNode() { return __wrap(__call("parent", this.__id)); }
    get parentElement() { let p = this.parentNode; return p && p.nodeType === 1 ? p : null; }
    get ownerDocument() { return this.nodeType === 9 ? null : document; }
    get isConnected() { for (let n = this; n; n = n.parentNode) if (n === document) return true; return false; }
    get childNodes() { return __list(__call("children", this.__id)); }
    get children() { return this.childNodes.filter(n => n.nodeType === 1); }
    get firstChild() { return this.childNodes[0] || null; }
    get lastChild() { let c = this.childNodes; return c[c.length - 1] || null; }
    get firstElementChild() { return this.children[0] || null; }
    get lastElementChild() { let c = this.children; return c[c.length - 1] || null; }
    get nextElementSibling() { let n = this.nextSibling; while (n && n.nodeType !== 1) n = n.nextSibling; return n; }
    get previousElementSibling() { let n = this.previousSibling; while (n && n.nodeType !== 1) n = n.previousSibling; return n; }
    get childElementCount() { return this.children.length; }
    hasChildNodes() { return this.childNodes.length !== 0; }
    getRootNode() { let n = this; while (n.parentNode) n = n.parentNode; return n; }
    get nextSibling() {
        let c = this.parentNode && this.parentNode.childNodes;
        return c ? c[c.indexOf(this) + 1] || null : null;
    }
    get previousSibling() {
        let c = this.parentNode && this.parentNode.childNodes;
        return c ? c[c.indexOf(this) - 1] || null : null;
    }
    get nodeValue() { return this.nodeType === 3 ? this.textContent : null; }
    set nodeValue(v) { if (this.nodeType === 3) this.textContent = v == null ? "" : v; }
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
    get selectedIndex() { return Number(__call("selectedIndex", this.__id)); }
    set selectedIndex(v) { __call("selectedIndexSet", this.__id, v); }
    cloneNode(deep = false) { return __wrap(__call("clone", this.__id, !!deep)); }
    append(...nodes) { for (let n of nodes) this.appendChild(n instanceof Node ? n : document.createTextNode(n)); }
    prepend(...nodes) {
        let before = this.firstChild;
        for (let n of nodes) this.insertBefore(n instanceof Node ? n : document.createTextNode(n), before);
    }
    replaceChildren(...nodes) {
        for (let n of this.childNodes) this.removeChild(n);
        this.append(...nodes);
    }
    get classList() {
        let el = this, read = () => el.className.split(/\s+/).filter(Boolean);
        return {
            get length() { return read().length; },
            get value() { return el.className; },
            set value(v) { el.className = v; },
            item: i => read()[i] || null,
            [Symbol.iterator]: () => read()[Symbol.iterator](),
            forEach: (fn, self) => read().forEach((v, i) => fn.call(self, v, i, el.classList)),
            replace: (old, next) => {
                if (!read().includes(old)) return false;
                el.className = [...new Set(read().map(x => x === old ? next : x))].join(" "); return true;
            },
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
    replaceChild(n, old) { if (old.parentNode === this && n !== old) { this.insertBefore(n, old); this.removeChild(old); } return old; }
    before(...nodes) { let p = this.parentNode; if (p) for (let n of nodes) p.insertBefore(n instanceof Node ? n : document.createTextNode(n), this); }
    after(...nodes) { let p = this.parentNode, next = this.nextSibling; if (p) for (let n of nodes) p.insertBefore(n instanceof Node ? n : document.createTextNode(n), next); }
    replaceWith(...nodes) { if (this.parentNode) { this.before(...nodes); if (!nodes.includes(this)) this.remove(); } }
    getAttributeNames() { let s = __call("attrs", this.__id); return s ? s.split(",") : []; }
    toggleAttribute(name, force) {
        let has = this.hasAttribute(name), want = force === undefined ? !has : !!force;
        if (want && !has) this.setAttribute(name, ""); else if (!want && has) this.removeAttribute(name);
        return want;
    }
    remove() { __call("remove", this.__id); }
    focus() { __active = this; __call("focus", this.__id); }
    querySelectorAll(s) { return __list(__call("query", this.__id, s)); }
    querySelector(s) { return this.querySelectorAll(s)[0] || null; }
    matches(s) { return __call("matches", this.__id, s) === "true"; }
    closest(s) { for (let n = this; n && n.nodeType === 1; n = n.parentElement) if (n.matches(s)) return n; return null; }
    contains(n) { for (; n; n = n.parentNode) if (n === this) return true; return false; }
    getElementsByTagName(s) { return this.querySelectorAll(s); }
    getElementsByClassName(s) { return this.querySelectorAll("." + s.trim().split(/\s+/).join(".")); }
    click() { this.dispatchEvent(new Event("click", {bubbles:true, cancelable:true})); }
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
    createDocumentFragment() { return __wrap(__call("fragment", 0)); }
    getElementById(id) { return __wrap(__call("byId", 0, id)); }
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
        status, url, body, ok: status >= 200 && status < 300,
        text: () => Promise.resolve(body),
        json: () => Promise.resolve().then(() => JSON.parse(body))
    });
}
function __fetchBinaryDone(id, status, body, url) {
    let pending = __fetches.get(id);
    if (!pending) return;
    __fetches.delete(id);
    if (!status) { pending.reject(new TypeError("Network request failed")); return; }
    let bytes = Uint8Array.from(atob(body), c => c.charCodeAt(0));
    pending.resolve({status, url, bytes});
}

class Blob {
    constructor(parts = [], options = {}) {
        let chunks = parts.map(p => p instanceof Blob ? p.__bytes : ArrayBuffer.isView(p) ?
            new Uint8Array(p.buffer, p.byteOffset, p.byteLength) : p instanceof ArrayBuffer ? new Uint8Array(p) : new TextEncoder().encode(String(p)));
        this.size = chunks.reduce((n, c) => n + c.length, 0);
        this.type = String(options.type || "").toLowerCase();
        this.__bytes = new Uint8Array(this.size);
        let offset = 0;
        for (let chunk of chunks) { this.__bytes.set(chunk, offset); offset += chunk.length; }
    }
    arrayBuffer() { return Promise.resolve(this.__bytes.slice().buffer); }
    text() { return Promise.resolve(new TextDecoder().decode(this.__bytes)); }
    slice(start = 0, end = this.size, type = "") { return new Blob([this.__bytes.slice(start, end)], {type}); }
}
class ProgressEvent extends Event {
    constructor(type, options = {}) {
        super(type, options); this.loaded = options.loaded || 0; this.total = options.total || 0;
        this.lengthComputable = !!options.lengthComputable;
    }
}
window.Blob = Blob;
window.ProgressEvent = ProgressEvent;
var __xhrActive = new Map();
function __xhrProgress(id, loaded, total, status) {
    let xhr = __xhrActive.get(id);
    if (!xhr || xhr.__aborted || loaded === xhr.__loaded) return;
    xhr.status = status;
    if (xhr.readyState < 2) xhr.__state(2);
    if (xhr.readyState < 3) xhr.__state(3);
    xhr.__loaded = loaded;
    xhr.dispatchEvent(new ProgressEvent("progress", {loaded, total: Math.max(0, total), lengthComputable: total >= 0}));
}

class XMLHttpRequest extends EventTarget {
    constructor() {
        super(); this.readyState = 0; this.status = 0; this.responseType = "";
        this.response = null; this.responseText = ""; this.responseURL = "";
        this.timeout = 0; this.withCredentials = false; this.upload = new EventTarget();
        this.onreadystatechange = this.onprogress = this.onload = this.onerror = this.onabort = this.ontimeout = this.onloadend = this.onloadstart = null;
        this.upload.onprogress = this.upload.onload = this.upload.onerror = null;
    }
    __event(type) { this.dispatchEvent(new Event(type)); }
    __state(state) { this.readyState = state; this.__event("readystatechange"); }
    open(method, url, async = true) {
        if (!async) throw new Error("Synchronous requests are unsupported");
        if (this.__requestId) { __xhrActive.delete(this.__requestId); __abortFetch(this.__requestId); }
        if (this.__timeoutId) clearTimeout(this.__timeoutId);
        this.__requestId = this.__timeoutId = 0;
        this.status = 0; this.response = null; this.responseText = ""; this.responseURL = "";
        this.__method = String(method).toUpperCase(); this.__url = String(url);
        this.__aborted = false; this.__state(1);
    }
    setRequestHeader(name, value) { if (this.readyState !== 1) throw new Error("Request is not open"); }
    getResponseHeader(name) { return null; }
    getAllResponseHeaders() { return ""; }
    overrideMimeType(type) { this.__mime = String(type); }
    abort() {
        this.__aborted = true;
        if (this.__requestId) __abortFetch(this.__requestId);
        if (this.__timeoutId) clearTimeout(this.__timeoutId);
        this.readyState = 0; this.status = 0; this.__event("abort"); this.__event("loadend");
    }
    send(body = null) {
        if (this.readyState !== 1) throw new Error("Request is not open");
        this.__event("loadstart");
        let binary = this.responseType === "arraybuffer" || this.responseType === "blob";
        let id = ++__fetchId;
        this.__requestId = id;
        if (this.timeout > 0) this.__timeoutId = setTimeout(() => {
            this.__aborted = true; __abortFetch(id); this.status = 0; this.__state(4);
            this.__event("timeout"); this.__event("loadend");
        }, this.timeout);
        this.__loaded = 0;
        if (binary) __xhrActive.set(id, this);
        new Promise((resolve, reject) => {
            __fetches.set(id, {resolve, reject});
            (binary ? __fetchBinary : __fetch)(id, this.__url, this.__method, body == null ? "" : String(body));
        }).then(result => {
            __xhrActive.delete(id);
            if (this.__requestId !== id) return;
            if (this.__timeoutId) clearTimeout(this.__timeoutId);
            if (this.__aborted) return;
            this.status = result.status; this.responseURL = result.url;
            if (this.readyState < 2) this.__state(2);
            if (this.readyState < 3) this.__state(3);
            if (binary) {
                this.response = this.responseType === "blob" ? new Blob([result.bytes]) : result.bytes.buffer;
                if (this.__loaded !== result.bytes.length)
                    this.dispatchEvent(new ProgressEvent("progress", {loaded: result.bytes.length, total: result.bytes.length, lengthComputable: true}));
            }
            else {
                this.responseText = result.body;
                if (this.responseType === "json") { try { this.response = JSON.parse(result.body); } catch (_) { this.response = null; } }
                else this.response = result.body;
            }
            this.__state(4); this.__event("load"); this.__event("loadend");
        }, () => {
            __xhrActive.delete(id);
            if (this.__requestId !== id) return;
            if (this.__timeoutId) clearTimeout(this.__timeoutId);
            if (this.__aborted) return;
            this.__state(4); this.__event("error"); this.__event("loadend");
        });
    }
}
for (let [name, value] of Object.entries({UNSENT:0, OPENED:1, HEADERS_RECEIVED:2, LOADING:3, DONE:4})) {
    XMLHttpRequest[name] = value; XMLHttpRequest.prototype[name] = value;
}
window.XMLHttpRequest = XMLHttpRequest;

// Standard browser conveniences for scripts running in the native document.
window.Node = Node;
for (let [name, value] of Object.entries({ELEMENT_NODE:1, TEXT_NODE:3, DOCUMENT_NODE:9, DOCUMENT_FRAGMENT_NODE:11})) {
    Object.defineProperty(Node, name, {value});
    Object.defineProperty(Node.prototype, name, {value});
}
window.Element = Node;
window.HTMLElement = Node;
window.Document = Document;
window.EventTarget = EventTarget;
window.navigator = { userAgent: "NativeBrowser/1.0", appVersion: "1.0", language: "en-US", languages: ["en-US"], onLine: true };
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
