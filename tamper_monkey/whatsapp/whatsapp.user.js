// ==UserScript==
// @name         WhatsApp Web Keep Alive and Emoji Triple Click
// @namespace    https://web.whatsapp.com/
// @version      2026.12.29
// @description  Keeps WhatsApp Web connected and synced while its tab is in the background, and lets a triple click anywhere on an emoji-only message select the whole message
// @match        https://web.whatsapp.com/*
// @run-at       document-start
// @grant        none
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/whatsapp
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/whatsapp/whatsapp.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/whatsapp/whatsapp.user.js
// ==/UserScript==

(function () {
  'use strict';

  // 1. Pretend the tab is always visible and focused, so WhatsApp keeps its
  //    socket, timers and sync loop running as if you were looking at it.
  function define(target, prop, getter) {
    try {
      Object.defineProperty(target, prop, { get: getter, configurable: true });
    } catch (e) { /* ignore */ }
  }
  define(Document.prototype, 'hidden', () => false);
  define(Document.prototype, 'webkitHidden', () => false);
  define(Document.prototype, 'visibilityState', () => 'visible');
  define(Document.prototype, 'webkitVisibilityState', () => 'visible');
  try { Document.prototype.hasFocus = () => true; } catch (e) { /* ignore */ }

  const blocked = new Set(['visibilitychange', 'webkitvisibilitychange', 'blur', 'pagehide', 'freeze']);
  const origAdd = EventTarget.prototype.addEventListener;
  EventTarget.prototype.addEventListener = function (type, listener, options) {
    if (blocked.has(type) && (this === document || this === window)) return;
    return origAdd.call(this, type, listener, options);
  };
  // Block handlers set via on<event> properties too.
  ['onvisibilitychange', 'onblur', 'onpagehide', 'onfreeze'].forEach((p) => {
    [Document.prototype, Window.prototype].forEach((proto) => {
      try { Object.defineProperty(proto, p, { get: () => null, set: () => {}, configurable: true }); } catch (e) { /* ignore */ }
    });
  });

  // 2. Hold a Web Lock for the life of the tab. Chrome does not freeze or
  //    discard background tabs that hold a lock.
  try {
    if (navigator.locks) {
      navigator.locks.request('whatsapp-keep-alive', () => new Promise(() => {}));
    }
  } catch (e) { /* ignore */ }

  // 3. Heartbeat from a Web Worker. Worker timers are not throttled to once
  //    per minute like page timers in background tabs, so this keeps the
  //    page's event loop and socket handlers ticking.
  function startHeartbeat() {
    try {
      const src = 'setInterval(function(){postMessage(1)},4000)';
      const worker = new Worker(URL.createObjectURL(new Blob([src], { type: 'text/javascript' })));
      worker.onmessage = function () {
        // Touching the network state and the DOM keeps WhatsApp's own
        // connectivity checks running while the tab is in the background.
        void navigator.onLine;
        void document.body;
      };
    } catch (e) { /* worker blocked by CSP, locks and spoofing still apply */ }
  }
  startHeartbeat();

  // 4. When you come back to the tab, nudge WhatsApp to re-check the
  //    connection in case the browser still paused it for a moment.
  origAdd.call(window, 'focus', () => {
    try { window.dispatchEvent(new Event('online')); } catch (e) { /* ignore */ }
  });

  // 5. Triple click on an emoji-only message selects the whole message.
  //    Emojis are <img> elements, so a native triple click only works on the
  //    tiny gap at the end of the line, not between or on the emojis.
  origAdd.call(document, 'mousedown', function (e) {
    if (e.detail !== 3 || e.button !== 0) return;
    const t = e.target;
    if (!t || !t.closest) return;
    const text = t.closest('span.selectable-text');
    if (!text || !text.querySelector('img.emoji')) return;
    if (text.textContent.trim() !== '') return; // mixed text and emoji: native behaviour works
    const sel = window.getSelection();
    if (!sel) return;
    const range = document.createRange();
    range.selectNodeContents(text);
    sel.removeAllRanges();
    sel.addRange(range);
    e.preventDefault();
  }, true);
})();
