class CustomEvent extends Event {
    constructor(type, options = {}) { super(type, options); this.detail = options.detail === undefined ? null : options.detail; }
    initCustomEvent(type, bubbles, cancelable, detail) { this.initEvent(type, bubbles, cancelable); this.detail = detail; }
}
window.CustomEvent = CustomEvent;
window.Image = function Image(width, height) {
    let image = document.createElement("img");
    if (width != null) image.setAttribute("width", width);
    if (height != null) image.setAttribute("height", height);
    return image;
};
class MessageEvent extends Event {
    constructor(type, options = {}) { super(type, options); this.data = options.data === undefined ? null : options.data; this.ports = options.ports || []; }
}
class MessagePort extends EventTarget {
    constructor() { super(); this.__queue = []; this.__started = false; this.__closed = false; this.__handler = null; }
    get onmessage() { return this.__handler; }
    set onmessage(fn) { this.__handler = fn; if (fn) this.start(); }
    start() { this.__started = true; this.__flush(); }
    close() { this.__closed = true; this.__queue = []; }
    postMessage(data, ports = []) {
        let peer = this.__peer;
        if (!peer || peer.__closed) return;
        peer.__queue.push(new MessageEvent("message", {data, ports})); peer.__flush();
    }
    __flush() {
        if (!this.__started || this.__closed || this.__scheduled || !this.__queue.length) return;
        this.__scheduled = true;
        setTimeout(() => {
            this.__scheduled = false;
            if (!this.__closed && this.__queue.length) this.dispatchEvent(this.__queue.shift());
            this.__flush();
        }, 0);
    }
}
class MessageChannel {
    constructor() { this.port1 = new MessagePort(); this.port2 = new MessagePort(); this.port1.__peer = this.port2; this.port2.__peer = this.port1; }
}
window.MessageEvent = MessageEvent;
window.MessagePort = MessagePort;
window.MessageChannel = MessageChannel;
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
