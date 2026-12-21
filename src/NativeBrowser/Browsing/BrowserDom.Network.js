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
class PromiseRejectionEvent extends Event {
    constructor(type, options = {}) { super(type, options); this.promise = options.promise || null; this.reason = options.reason; }
}
window.PromiseRejectionEvent = PromiseRejectionEvent;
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
