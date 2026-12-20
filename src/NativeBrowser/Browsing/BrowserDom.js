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
    let groups = String(selector).split(",").map(s => s.trim().split(/\s+/)), result = [];
    function match(n, parts) {
        if (!__matches(n, parts[parts.length - 1])) return false;
        let p = n.parentElement;
        for (let i = parts.length - 2; i >= 0; i--) {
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
