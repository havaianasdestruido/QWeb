// Browser objects backed by the native document.
var window = globalThis, self = window;
var __wrappers = new Map(), __listeners = new WeakMap(), __timers = new Map(), __timerId = 0;
function __call(op, id, a, b) { return __dom(op, id, a == null ? "" : String(a), b == null ? "" : String(b)); }
function __list(s) { return s ? s.split(",").map(Number).map(__wrap) : []; }
function __wrap(id) {
    id = Number(id);
    if (id < 0) return null;
    if (!__wrappers.has(id)) {
        let type = __call("type", id);
        __wrappers.set(id, type === "9" || id === 0 ? new Document(id) : type === "11" && __call("tag", id) === "#shadow-root" ? new ShadowRoot(id) : type === "11" ? new DocumentFragment(id) : type === "3" ? new Text(id) :
            type === "8" ? new Comment(id) : type === "4" ? new CDATASection(id) : type === "7" ? new ProcessingInstruction(id) :
            __call("namespace", id) === "svg" ? new SVGElement(id) : __call("tag", id) === "TEMPLATE" ? new HTMLTemplateElement(id) : new Node(id));
    }
    return __wrappers.get(id);
}
class Event {
    constructor(type, options) {
        this.type = String(type); this.bubbles = !!(options && options.bubbles);
        this.cancelable = !!(options && options.cancelable); this.composed = !!(options && options.composed);
        this.defaultPrevented = false; this.isTrusted = false; this.timeStamp = performance.now();
    }
    preventDefault() { if (this.cancelable && !this.__passive) this.defaultPrevented = true; }
    stopPropagation() { this.__stop = true; }
    stopImmediatePropagation() { this.__stop = this.__immediate = true; }
    composedPath() { return (this.__path || []).slice(); }
    initEvent(type, bubbles = false, cancelable = false) { this.type = String(type); this.bubbles = !!bubbles; this.cancelable = !!cancelable; this.defaultPrevented = false; }
}
class EventTarget {
    addEventListener(type, fn, options) {
        if (!fn) return;
        let map = __listeners.get(this);
        if (!map) __listeners.set(this, map = new Map());
        let list = map.get(type) || [];
        let capture = typeof options === "boolean" ? options : !!(options && options.capture);
        if (!list.some(x => x.fn === fn && x.capture === capture)) {
            let item = {fn, capture, once: !!(options && options.once), passive: !!(options && options.passive), signal: options && options.signal};
            if (item.signal && item.signal.aborted) return;
            list.push(item);
            if (item.signal) item.abort = () => this.removeEventListener(type, fn, capture);
            if (item.signal) item.signal.addEventListener("abort", item.abort, {once:true});
        }
        map.set(type, list);
    }
    removeEventListener(type, fn, options) {
        let map = __listeners.get(this), list = map && map.get(type);
        let capture = typeof options === "boolean" ? options : !!(options && options.capture);
        if (list) {
            for (let item of list) if (item.fn === fn && item.capture === capture && item.abort) item.signal.removeEventListener("abort", item.abort);
            map.set(type, list.filter(x => x.fn !== fn || x.capture !== capture));
        }
    }
    dispatchEvent(event) {
        event.target = this;
        let path = [this], current = this;
        while (current instanceof Node && current.parentNode) { current = current.parentNode; path.push(current); }
        if (current instanceof Document) path.push(window);
        event.__path = path.slice();
        function invoke(current, capture, phase) {
            event.currentTarget = current;
            event.eventPhase = phase;
            let map = __listeners.get(current), list = map && map.get(event.type);
            if (list) for (let item of list.slice()) {
                if (item.capture !== capture) continue;
                if (item.once) current.removeEventListener(event.type, item.fn, capture);
                event.__passive = item.passive;
                try { if (typeof item.fn === "function") item.fn.call(current, event); else item.fn.handleEvent(event); }
                catch (e) { console.error(String(e)); }
                event.__passive = false;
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
        event.__path = null;
        return !event.defaultPrevented;
    }
}
class EventListener {
    constructor(type, listener, options = {}) { this.type = type; this.listener = listener; this.capture = !!options.capture; }
    handleEvent(event) { return typeof this.listener === "function" ? this.listener.call(event.currentTarget, event) : this.listener.handleEvent(event); }
}
class DOMException extends Error {
    constructor(message = "", name = "Error") { super(message); this.name = name; this.code = 0; }
}
class UIEvent extends Event {
    constructor(type, options = {}) { super(type, options); this.view = options.view || null; this.detail = options.detail || 0; }
    initUIEvent(type, bubbles, cancelable, view, detail) { this.initEvent(type, bubbles, cancelable); this.view = view; this.detail = detail; }
}
class MouseEvent extends UIEvent {
    constructor(type, options = {}) {
        super(type, options);
        for (let key of ["screenX","screenY","clientX","clientY","button","buttons","movementX","movementY"]) this[key] = options[key] || 0;
        for (let key of ["ctrlKey","shiftKey","altKey","metaKey"]) this[key] = !!options[key];
        this.relatedTarget = options.relatedTarget || null;
    }
    get x() { return this.clientX; } get y() { return this.clientY; }
    getModifierState(key) { return !!this[{Control:"ctrlKey", Shift:"shiftKey", Alt:"altKey", Meta:"metaKey"}[key]]; }
}
class KeyboardEvent extends UIEvent {
    constructor(type, options = {}) { super(type, options); this.key = options.key || ""; this.code = options.code || ""; this.keyCode = options.keyCode || 0; }
}
class FocusEvent extends UIEvent { constructor(type, options = {}) { super(type, options); this.relatedTarget = options.relatedTarget || null; } }
class PointerEvent extends MouseEvent { constructor(type, options = {}) { super(type, options); this.pointerId = options.pointerId || 0; this.pointerType = options.pointerType || ""; } }
class InputEvent extends UIEvent { constructor(type, options = {}) { super(type, options); this.data = options.data || null; this.inputType = options.inputType || ""; } }
Object.assign(window, {Event, EventListener, DOMException, UIEvent, MouseEvent, KeyboardEvent, FocusEvent, PointerEvent, InputEvent});
var __constructing = null;
class Node extends EventTarget {
    constructor(id) { super(); if (__constructing) { let el = __constructing; __constructing = null; return el; } this.__id = id; }
    get nodeType() { return Number(__call("type", this.__id)); }
    get tagName() { return __call("tag", this.__id); }
    get nodeName() { return this.nodeType === 3 ? "#text" : this.nodeType === 9 ? "#document" : this.nodeType === 11 ? "#document-fragment" : this.tagName; }
    get parentNode() { return __wrap(__call("parent", this.__id)); }
    get parentElement() { let p = this.parentNode; return p && p.nodeType === 1 ? p : null; }
    get ownerDocument() { return this.nodeType === 9 ? null : this.getRootNode() instanceof Document ? this.getRootNode() : document; }
    get isConnected() { for (let n = this; n; n = n.parentNode) if (n === document) return true; return false; }
    get shadowRoot() { return null; }
    get childNodes() { return __list(__call("children", this.__id)); }
    get children() { return this.childNodes.filter(n => n.nodeType === 1); }
    get firstChild() { return this.childNodes[0] || null; }
    get lastChild() { let c = this.childNodes; return c[c.length - 1] || null; }
    get firstElementChild() { return this.children[0] || null; }
    get lastElementChild() { let c = this.children; return c[c.length - 1] || null; }
    get nextElementSibling() { let n = this.nextSibling; while (n && n.nodeType !== 1) n = n.nextSibling; return n; }
    get previousElementSibling() { let n = this.previousSibling; while (n && n.nodeType !== 1) n = n.previousSibling; return n; }
    get childElementCount() { return this.children.length; }
    getBoundingClientRect() {
        let [x, y, width, height] = __call("rect", this.__id).split(",").map(Number);
        return new DOMRect(x || 0, y || 0, width || 0, height || 0);
    }
    getClientRects() { let r = this.getBoundingClientRect(); return r.width || r.height ? [r] : []; }
    get offsetWidth() { return this.getBoundingClientRect().width; }
    get offsetHeight() { return this.getBoundingClientRect().height; }
    get clientWidth() { return this.offsetWidth; }
    get clientHeight() { return this.offsetHeight; }
    get offsetLeft() { let r = this.getBoundingClientRect(), p = this.offsetParent; return r.left - (p ? p.getBoundingClientRect().left : 0); }
    get offsetTop() { let r = this.getBoundingClientRect(), p = this.offsetParent; return r.top - (p ? p.getBoundingClientRect().top : 0); }
    get offsetParent() { for (let p = this.parentElement; p; p = p.parentElement) if (p.tagName === "BODY" || (p.style.position && p.style.position !== "static")) return p; return null; }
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
    set nodeValue(v) { if (this.nodeType === 3 || this.nodeType === 8) this.textContent = v == null ? "" : v; }
    get data() { return this.nodeValue; }
    set data(v) { this.nodeValue = v; }
    get length() { return this.textContent.length; }
    substringData(offset, count) { return this.textContent.slice(offset, offset + count); }
    appendData(data) { this.textContent += String(data); }
    insertData(offset, data) { this.textContent = this.textContent.slice(0, offset) + data + this.textContent.slice(offset); }
    deleteData(offset, count) { this.textContent = this.textContent.slice(0, offset) + this.textContent.slice(offset + count); }
    replaceData(offset, count, data) { this.deleteData(offset, count); this.insertData(offset, data); }
    before(...nodes) { let p = this.parentNode; if (p) for (let n of nodes) p.insertBefore(n instanceof Node ? n : document.createTextNode(n), this); }
    after(...nodes) { let p = this.parentNode, next = this.nextSibling; if (p) for (let n of nodes) p.insertBefore(n instanceof Node ? n : document.createTextNode(n), next); }
    replaceWith(...nodes) { if (this.parentNode) { this.before(...nodes); if (!nodes.includes(this)) this.remove(); } }
    replaceChild(node, old) { if (old.parentNode === this && node !== old) { this.insertBefore(node, old); this.removeChild(old); } return old; }
    get textContent() { return __call("content", this.__id); }
    set textContent(v) {
        let old = this.textContent, removed = this.childNodes;
        __call("contentSet", this.__id, v);
        __mutation(this, this.nodeType === 3 ? "characterData" : "childList", null, old, this.childNodes, removed);
        if (this.isConnected && this.tagName === "SCRIPT") __dynamicScript(this);
    }
    get innerText() { return this.textContent; }
    set innerText(v) { this.textContent = v; }
    get innerHTML() { return __call("inner", this.__id); }
    set innerHTML(v) {
        let removed = this.childNodes; __call("innerSet", this.__id, v);
        if (this.isConnected) {
            for (let child of removed) __lifecycle(child, "disconnectedCallback");
            for (let child of this.childNodes) { __upgradeTree(child); __lifecycle(child, "connectedCallback"); }
        }
        __mutation(this, "childList", null, null, this.childNodes, removed);
    }
    getAttribute(name) { return __call("get", this.__id, name); }
    setAttribute(name, value) {
        name = String(name).toLowerCase(); let old = this.getAttribute(name); __call("set", this.__id, name, value);
        __mutation(this, "attributes", name, old); __attributeChanged(this, name, old, String(value));
    }
    removeAttribute(name) {
        name = String(name).toLowerCase(); let old = this.getAttribute(name); __call("unset", this.__id, name);
        if (old !== null) { __mutation(this, "attributes", name, old); __attributeChanged(this, name, old, null); }
    }
    hasAttribute(name) { return this.getAttribute(name) !== null; }
    get id() { return this.getAttribute("id") || ""; }
    set id(v) { this.setAttribute("id", v); }
    get className() { return this.getAttribute("class") || ""; }
    set className(v) { this.setAttribute("class", v); }
    get src() { let v = this.getAttribute("src"); return v ? __url(v, __location) : ""; }
    set src(v) { this.setAttribute("src", v); if (this.isConnected) __dynamicScript(this); }
    get href() { let v = this.getAttribute("href"); return v ? __url(v, __location) : ""; }
    set href(v) { this.setAttribute("href", v); }
    get type() { return this.getAttribute("type") || ""; }
    set type(v) { this.setAttribute("type", v); }
    get name() { return this.getAttribute("name") || ""; }
    set name(v) { this.setAttribute("name", v); }
    get namespaceURI() { return this.__namespace || "http://www.w3.org/1999/xhtml"; }
    get width() { let v = this.getAttribute("width"); return v == null ? (this.tagName === "CANVAS" ? 300 : 0) : Number(v); }
    set width(v) { this.setAttribute("width", v); }
    get height() { let v = this.getAttribute("height"); return v == null ? (this.tagName === "CANVAS" ? 150 : 0) : Number(v); }
    set height(v) { this.setAttribute("height", v); }
    getContext(type) {
        if (this.tagName !== "CANVAS" || type !== "2d") return null;
        return this.__context || (this.__context = new CanvasRenderingContext2D(this));
    }
    toDataURL() { return this.tagName === "CANVAS" ? __call("canvas", this.__id, "data") : ""; }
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
    appendChild(n) { return this.insertBefore(n, null); }
    insertBefore(n, before) {
        if (n === before) return n;
        let parent = n.parentNode, wasConnected = n.isConnected, added = n.nodeType === 11 ? n.childNodes : [n];
        __call("insert", this.__id, n.__id, before ? before.__id : -1);
        if (wasConnected) __lifecycle(n, "disconnectedCallback");
        if (this.isConnected) for (let item of added) { __upgradeTree(item); __lifecycle(item, "connectedCallback"); }
        if (this.isConnected) for (let item of added) __dynamicScriptTree(item);
        if (parent && n.parentNode !== parent) __mutation(parent, "childList", null, null, [], [n]);
        if (n.nodeType === 11 && added.length) __mutation(n, "childList", null, null, [], added);
        if (added.length) __mutation(this, "childList", null, null, added, []);
        return n;
    }
    removeChild(n) { if (n.parentNode === this) { let connected = n.isConnected; __call("remove", n.__id); if (connected) __lifecycle(n, "disconnectedCallback"); __mutation(this, "childList", null, null, [], [n]); } return n; }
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
    remove() { if (this.parentNode) this.parentNode.removeChild(this); }
    focus() { __active = this; __call("focus", this.__id); }
    querySelectorAll(s) { return __list(__call("query", this.__id, s)); }
    querySelector(s) { return this.querySelectorAll(s)[0] || null; }
    matches(s) { return __call("matches", this.__id, s) === "true"; }
    closest(s) { for (let n = this; n && n.nodeType === 1; n = n.parentElement) if (n.matches(s)) return n; return null; }
    contains(n) { for (; n; n = n.parentNode) if (n === this) return true; return false; }
    getElementsByTagName(s) { return this.querySelectorAll(s); }
    getElementsByClassName(s) { return this.querySelectorAll("." + s.trim().split(/\s+/).join(".")); }
    click() { this.dispatchEvent(new Event("click", {bubbles:true, cancelable:true})); }
    attachShadow(init) {
        if (this.nodeType !== 1) throw new DOMException("Shadow roots require an element host", "NotSupportedError");
        if (this.__shadowAttached) throw new DOMException("Shadow root already attached", "NotSupportedError");
        let mode = init && init.mode === "closed" ? "closed" : "open";
        let root = __wrap(__call("shadowRoot", this.__id, "", mode));
        this.__shadowAttached = root; return root;
    }
}
class Document extends Node {
    get defaultView() { return this.__id === 0 ? window : null; }
    get currentScript() { return this.__id === 0 ? __currentScript : null; }
    get readyState() { return __readyState; }
    get activeElement() { return __active || this.body; }
    get scripts() { return this.getElementsByTagName("script"); }
    get documentElement() { return __wrap(__call(this.__id === 0 ? "html" : "docHtml", this.__id)); }
    get head() { return __wrap(__call(this.__id === 0 ? "head" : "docHead", this.__id)); }
    get body() { return __wrap(__call(this.__id === 0 ? "body" : "docBody", this.__id)); }
    get implementation() { return {createHTMLDocument: title => __wrap(__call("newDocument", 0, title))}; }
    createTreeWalker(root, whatToShow = 0xffffffff, filter = null) { return new TreeWalker(root, whatToShow, filter); }
    get title() { return __call("title", 0); }
    set title(v) { __call("titleSet", 0, v); }
    createElement(tag) { let el = __wrap(__call("create", 0, tag)); __upgrade(el); return el; }
    createElementNS(namespace, tag) {
        let el = this.createElement(tag); el.__namespace = namespace;
        if (namespace === "http://www.w3.org/2000/svg") Object.setPrototypeOf(el, SVGElement.prototype);
        return el;
    }
    createEvent(type) {
        if (/^(customevent)$/i.test(type)) return new CustomEvent("");
        return new Event("");
    }
    createTextNode(text) { return __wrap(__call("text", 0, text)); }
    createComment(text) { return __wrap(__call("comment", 0, text)); }
    createDocumentFragment() { return __wrap(__call("fragment", 0)); }
    getElementById(id) { return __wrap(__call("byId", 0, id)); }
}
class DOMRect {
    constructor(x = 0, y = 0, width = 0, height = 0) { this.x = x; this.y = y; this.width = width; this.height = height; }
    get left() { return Math.min(this.x, this.x + this.width); }
    get right() { return Math.max(this.x, this.x + this.width); }
    get top() { return Math.min(this.y, this.y + this.height); }
    get bottom() { return Math.max(this.y, this.y + this.height); }
    toJSON() { return {x:this.x, y:this.y, width:this.width, height:this.height, top:this.top, right:this.right, bottom:this.bottom, left:this.left}; }
}
window.DOMRect = DOMRect;
class CanvasRenderingContext2D {
    constructor(canvas) { this.canvas = canvas; this.font = "10px sans-serif"; this.fillStyle = this.strokeStyle = "#000000"; this.lineWidth = 1; }
    __send(op, args) { return __call("canvas", this.canvas.__id, op, args.map(v => encodeURIComponent(String(v))).join("|")); }
    measureText(text) {
        let width = Number(__call("canvas", this.canvas.__id, "measure", [this.font, String(text)].map(v => encodeURIComponent(v)).join("|")));
        let size = Number((this.font.match(/[\d.]+(?=px)/) || [10])[0]);
        return {width, actualBoundingBoxLeft:0, actualBoundingBoxRight:width, actualBoundingBoxAscent:size * .8, actualBoundingBoxDescent:size * .2};
    }
    fillRect(x,y,w,h) { this.__send("fillRect", [this.fillStyle,x,y,w,h]); }
    strokeRect(x,y,w,h) { this.__send("strokeRect", [this.strokeStyle,x,y,w,h]); }
    clearRect(x,y,w,h) { this.__send("clearRect", ["transparent",x,y,w,h]); }
    fillText(text,x,y) { this.__send("fillText", [this.fillStyle,x,y,0,0,text,this.font]); }
}
window.CanvasRenderingContext2D = CanvasRenderingContext2D;
var __observers = new Set(), __mutationQueued = false;
class MutationObserver {
    constructor(callback) { this.callback = callback; this.targets = new Map(); this.records = []; }
    observe(target, options = {}) {
        let opts = Object.assign({}, options);
        if (opts.attributes === undefined && (opts.attributeOldValue || opts.attributeFilter)) opts.attributes = true;
        if (opts.characterData === undefined && opts.characterDataOldValue) opts.characterData = true;
        if (!opts.attributes && !opts.characterData && !opts.childList) throw new TypeError("No mutation types selected");
        this.targets.set(target, opts); __observers.add(this);
    }
    disconnect() { this.targets.clear(); this.records = []; __observers.delete(this); }
    takeRecords() { let records = this.records; this.records = []; return records; }
}
function __mutation(target, type, name, old, added = [], removed = []) {
    for (let observer of __observers) {
        for (let [root, options] of observer.targets) {
            if (root !== target && !(options.subtree && root.contains(target))) continue;
            if (!options[type] || (type === "attributes" && options.attributeFilter && !options.attributeFilter.includes(name))) continue;
            observer.records.push({type, target, attributeName:name, attributeNamespace:null,
                oldValue: type === "attributes" ? (options.attributeOldValue ? old : null) : type === "characterData" && options.characterDataOldValue ? old : null,
                addedNodes:added, removedNodes:removed, previousSibling:null, nextSibling:null});
            break;
        }
    }
    if (__mutationQueued || !Array.from(__observers).some(o => o.records.length)) return;
    __mutationQueued = true;
    Promise.resolve().then(() => {
        __mutationQueued = false;
        for (let observer of Array.from(__observers)) {
            let records = observer.takeRecords();
            if (records.length) try { observer.callback(records, observer); } catch (e) { console.error(String(e)); }
        }
    });
}
window.MutationObserver = MutationObserver;
var __definitions = new Map(), __definitionWaiters = new Map();
function __upgrade(el) {
    if (!el || el.nodeType !== 1) return;
    let ctor = __definitions.get(el.tagName.toLowerCase());
    if (!ctor || el instanceof ctor) return;
    Object.setPrototypeOf(el, ctor.prototype);
    __constructing = el;
    try {
        Reflect.construct(ctor, []);
        for (let name of (ctor.observedAttributes || [])) {
            let value = el.getAttribute(name);
            if (value !== null) __attributeChanged(el, name, null, value);
        }
    } catch (e) { console.error(String(e)); }
    finally { __constructing = null; }
}
function __upgradeTree(el) { __upgrade(el); for (let child of el.children) __upgradeTree(child); }
function __lifecycle(el, name) {
    if (typeof el[name] === "function") try { el[name](); } catch (e) { console.error(String(e)); }
    for (let child of el.children) __lifecycle(child, name);
}
function __attributeChanged(el, name, oldValue, newValue) {
    let ctor = el.constructor;
    if (typeof el.attributeChangedCallback === "function" && (ctor.observedAttributes || []).includes(name))
        try { el.attributeChangedCallback(name, oldValue, newValue); } catch (e) { console.error(String(e)); }
}
window.customElements = {
    define(name, ctor) {
        name = String(name);
        if (!/^[a-z][a-z0-9._-]*-[a-z0-9._-]*$/.test(name) || __definitions.has(name) || typeof ctor !== "function")
            throw new Error("Invalid custom element definition");
        __definitions.set(name, ctor);
        for (let el of document.querySelectorAll(name)) {
            __upgrade(el);
            if (typeof el.connectedCallback === "function") try { el.connectedCallback(); } catch (e) { console.error(String(e)); }
        }
        if (__definitionWaiters.has(name)) {
            for (let resolve of __definitionWaiters.get(name)) resolve(ctor);
            __definitionWaiters.delete(name);
        }
    },
    get(name) { return __definitions.get(String(name)); },
    whenDefined(name) {
        name = String(name);
        if (__definitions.has(name)) return Promise.resolve(__definitions.get(name));
        return new Promise(resolve => { if (!__definitionWaiters.has(name)) __definitionWaiters.set(name, []); __definitionWaiters.get(name).push(resolve); });
    },
    upgrade(root) { __upgradeTree(root); }
};
class CharacterData extends Node {}
class Text extends CharacterData {}
class Comment extends CharacterData {}
class CDATASection extends Text {}
class ProcessingInstruction extends CharacterData {}
class DocumentType extends Node {}
class SVGElement extends Node {}
class HTMLTemplateElement extends Node {
    get content() {
        if (!this.__content) {
            this.__content = document.createDocumentFragment();
            for (let child of this.childNodes) this.__content.appendChild(child);
        }
        return this.__content;
    }
}
class DocumentFragment extends Node {}
class ShadowRoot extends DocumentFragment {
    get host() { return __wrap(__call("shadowHost", this.__id)); }
    get mode() { return __call("shadowMode", this.__id); }
    get nodeName() { return "#document-fragment"; }
}
Object.defineProperty(Node.prototype, "shadowRoot", { get() { let root = this.__shadowAttached || (this.nodeType === 1 ? __wrap(__call("shadowRoot", this.__id)) : null); return root && root.mode === "open" ? root : null; } });
window.CharacterData = CharacterData;
Object.assign(window, {Comment, CDATASection, ProcessingInstruction, DocumentType, HTMLTemplateElement});
window.SVGElement = SVGElement;
window.Text = Text;
window.DocumentFragment = DocumentFragment;
var __startedScripts = new WeakSet();
var __currentScript = null;
function __dynamicScript(node) {
    if (node.tagName !== "SCRIPT" || __startedScripts.has(node)) return;
    let type = (node.getAttribute("type") || "").toLowerCase();
    if (type && type !== "module" && type !== "text/javascript" && type !== "application/javascript") return;
    let src = node.getAttribute("src") || "", source = node.textContent;
    if (!src && !source) return;
    __startedScripts.add(node);
    __loadScript(node.__id, src, source, type === "module");
}
function __dynamicScriptTree(node) {
    __dynamicScript(node);
    for (let child of node.children) __dynamicScriptTree(child);
}
function __scriptDone(id, success) { let node = __wrap(id); if (node) node.dispatchEvent(new Event(success ? "load" : "error")); }
function __scriptStart(id) { __currentScript = __wrap(id); }
function __scriptEnd() { __currentScript = null; }
class TreeWalker {
    constructor(root, whatToShow, filter) { this.root = root; this.currentNode = root; this.whatToShow = whatToShow; this.filter = filter; }
    __accept(node) {
        if (!(this.whatToShow & (1 << (node.nodeType - 1)))) return 3;
        return this.filter ? (typeof this.filter === "function" ? this.filter(node) : this.filter.acceptNode(node)) : 1;
    }
    nextNode() {
        let node = this.currentNode;
        for (;;) {
            let decision = node === this.currentNode ? 1 : this.__accept(node);
            if (node !== this.currentNode && decision === 1) { this.currentNode = node; return node; }
            if (decision !== 2 && node.firstChild) { node = node.firstChild; continue; }
            while (node && node !== this.root && !node.nextSibling) node = node.parentNode;
            if (!node || node === this.root) return null;
            node = node.nextSibling;
        }
    }
    parentNode() {
        let n = this.currentNode;
        while (n !== this.root && (n = n.parentNode)) if (this.__accept(n) === 1) { this.currentNode = n; return n; }
        return null;
    }
    firstChild() {
        let n = this.currentNode.firstChild;
        while (n) { if (this.__accept(n) === 1) { this.currentNode = n; return n; } n = n.nextSibling; }
        return null;
    }
}
window.TreeWalker = TreeWalker;
window.NodeFilter = {FILTER_ACCEPT:1, FILTER_REJECT:2, FILTER_SKIP:3, SHOW_ALL:0xffffffff, SHOW_ELEMENT:1,
    SHOW_TEXT:4, SHOW_COMMENT:128, SHOW_DOCUMENT:256, SHOW_DOCUMENT_FRAGMENT:1024};
var document = __wrap(0);
var __active = null;
var __readyState = "loading";
// These global event-handler names are exposed as bindings by browsers as well as window properties.
var onload = null, onerror = null, onresize = null, onscroll = null, onunload = null, onbeforeunload = null;
window.document = document;
window.onload = onload; window.onerror = onerror; window.onresize = onresize;
window.onscroll = onscroll; window.onunload = onunload; window.onbeforeunload = onbeforeunload;
window.Event = Event;
class Window {}
Object.setPrototypeOf(Window.prototype, Object.getPrototypeOf(window));
for (let key of ["addEventListener", "removeEventListener", "dispatchEvent"])
    Window.prototype[key] = EventTarget.prototype[key];
Object.setPrototypeOf(window, Window.prototype);
window.Window = Window;
window.onunhandledrejection = null;
window.__keyboard = function(type, key, code, keyCode, altKey, ctrlKey, shiftKey) {
    let event = new KeyboardEvent(type, {bubbles:true, cancelable:true, key, code, keyCode, altKey, ctrlKey, shiftKey});
    window.dispatchEvent(event);
    return event.defaultPrevented;
};
window.onrejectionhandled = null;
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
window.getComputedStyle = function(el) {
    return new Proxy({getPropertyValue: name => __call("style", el.__id, name)}, {
        get: (obj, name) => name in obj ? obj[name] :
            __call("style", el.__id, String(name).replace(/[A-Z]/g, c => "-" + c.toLowerCase()))
    });
};
(function(){
    var notificationId = 0;
    function permission() {
        try { return __notificationPermission(String(location.origin || "")); }
        catch (e) { return "denied"; }
    }
    class Notification extends EventTarget {
        constructor(title, options) {
            super();
            options = options || {};
            this.__title = String(title == null ? "" : title);
            this.__body = String(options.body == null ? "" : options.body);
            this.__tag = String(options.tag == null ? "" : options.tag);
            this.__icon = String(options.icon == null ? "" : options.icon);
            this.__data = options.data;
            this.onclick = null; this.onclose = null; this.onerror = null; this.onshow = null;
            this.__closed = false;
            var self = this;
            var p = permission();
            if (p !== "granted") {
                setTimeout(function(){ var ev = new Event("error"); self.dispatchEvent(ev); if (typeof self.onerror === "function") self.onerror(ev); }, 0);
                return;
            }
            notificationId++;
            this.__nid = notificationId;
            try { __notificationShow(this.__nid, this.__title, this.__body, this.__tag); } catch (e) {}
            setTimeout(function(){
                if (self.__closed) return;
                var ev = new Event("show"); self.dispatchEvent(ev); if (typeof self.onshow === "function") self.onshow(ev);
            }, 0);
        }
        close() {
            if (this.__closed) return;
            this.__closed = true;
            try { if (this.__nid) __notificationClose(this.__nid); } catch (e) {}
            var ev = new Event("close"); this.dispatchEvent(ev); if (typeof this.onclose === "function") this.onclose(ev);
        }
        static get permission() { return permission(); }
        static requestPermission(cb) {
            var p = "denied";
            try { p = __requestNotificationPermission(String(location.origin || "")); } catch (e) { p = "denied"; }
            try { if (typeof cb === "function") cb(p); } catch (e) {}
            return Promise.resolve(p);
        }
    }
    Notification.maxActions = 0;
    window.Notification = Notification;

    window.__pollNotifications = function() {
        try { window.dispatchEvent(new Event("qweb:notificationpoll")); } catch (e) {}
    };
})();
