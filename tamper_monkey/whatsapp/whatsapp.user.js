// ==UserScript==
// @name         WhatsApp Web Keep Alive, Emoji Triple Click and Chat List Scroll Lock
// @namespace    https://web.whatsapp.com/
// @version      2026.12.31.1
// @description  Keeps WhatsApp Web connected and synced while its tab is in the background, lets a triple click anywhere on an emoji-only message select the whole message, and has an on/off button that keeps the chat list scrolled where you left it when a sent message would otherwise throw it back to the top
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

  // 6. Chat list scroll lock. Sending a message moves that chat to the top of the
  //    list and WhatsApp scrolls the list back to the top with it, losing your place.
  //    With the lock on, an upward jump that you did not cause (no wheel, click, key or
  //    scrollbar drag inside the list) is undone, even if the list was rebuilt in between.
  //    The on/off state is remembered.
  const KEEP_KEY = 'tm-wa-keep-scroll';
  let keepScroll = true;
  try { keepScroll = localStorage.getItem(KEEP_KEY) !== '0'; } catch (e) { /* ignore */ }

  let savedPane = null;
  let savedTop = 0;
  let lastUserInput = 0;
  let pointerHeld = false;

  const getPane = () => document.getElementById('pane-side');
  const inPane = (e) => {
    const pane = getPane();
    return !!(pane && e.target && e.target.nodeType && pane.contains(e.target));
  };
  const userIsScrolling = () => pointerHeld || Date.now() - lastUserInput < 700;

  const SCROLL_KEYS = new Set(['PageUp', 'PageDown', 'Home', 'End', 'ArrowUp', 'ArrowDown', ' ']);
  origAdd.call(document, 'wheel', (e) => { if (inPane(e)) lastUserInput = Date.now(); }, { capture: true, passive: true });
  origAdd.call(document, 'touchstart', (e) => { if (inPane(e)) lastUserInput = Date.now(); }, { capture: true, passive: true });
  origAdd.call(document, 'keydown', (e) => {
    if (SCROLL_KEYS.has(e.key) && inPane(e)) lastUserInput = Date.now();
  }, { capture: true, passive: true });
  origAdd.call(document, 'pointerdown', (e) => {
    if (inPane(e)) { pointerHeld = true; lastUserInput = Date.now(); }
  }, { capture: true, passive: true });
  ['pointerup', 'pointercancel', 'mouseup', 'blur'].forEach((type) => {
    // Only a press that started inside the list counts, not a click on the send button
    origAdd.call(window, type, () => {
      if (pointerHeld) lastUserInput = Date.now();
      pointerHeld = false;
    }, { capture: true, passive: true });
  });

  // WhatsApp may rebuild the list for a moment, which shrinks it and makes the browser clamp
  // the scroll position to 0. So keep putting the position back until the list is tall enough
  // to hold it again (up to 3 seconds), and give up as soon as the user scrolls themselves.
  let restoring = false;
  let restoreToken = 0;
  function restoreScroll(pane, target) {
    const token = ++restoreToken;
    const start = Date.now();
    let stable = 0;
    restoring = true;
    const finish = () => { if (token === restoreToken) restoring = false; };
    const step = () => {
      if (token !== restoreToken) return;
      if (!keepScroll || userIsScrolling() || getPane() !== pane || Date.now() - start > 3000) return finish();
      if (pane.scrollHeight - pane.clientHeight >= target - 2) {
        if (Math.abs(pane.scrollTop - target) > 2) { pane.scrollTop = target; stable = 0; } else stable++;
      }
      if (stable >= 20) return finish();
      requestAnimationFrame(step);
    };
    step();
  }

  // scroll does not bubble, so listen in the capture phase on the document
  origAdd.call(document, 'scroll', (e) => {
    const pane = e.target;
    if (!pane || pane.id !== 'pane-side' || pane !== savedPane || restoring) return;
    if (keepScroll && !userIsScrolling() && pane.scrollTop < savedTop - 100) {
      restoreScroll(pane, savedTop);
      return;
    }
    savedTop = pane.scrollTop;
  }, true);

  // Watch for the list element itself being replaced (rebuilt by WhatsApp, search closed, ...)
  setInterval(() => {
    const pane = getPane();
    if (!pane || pane === savedPane) return;
    const previous = savedTop;
    savedPane = pane;
    savedTop = pane.scrollTop;
    if (keepScroll && previous > 100 && savedTop < previous - 100 && !userIsScrolling()) {
      savedTop = previous;
      restoreScroll(pane, previous);
    }
  }, 50);

  function paintKeepButton(btn) {
    btn.textContent = keepScroll ? '📌 Keep list scroll: ON' : '📌 Keep list scroll: OFF';
    btn.style.background = keepScroll ? '#00a884' : '#667781';
  }

  function ensureKeepButton() {
    if (!document.body || document.getElementById('tm-wa-keep-scroll-btn')) return;
    const btn = document.createElement('button');
    btn.id = 'tm-wa-keep-scroll-btn';
    btn.type = 'button';
    btn.title = 'When on, sending a message does not throw the chat list back to the top';
    btn.style.cssText = 'position:fixed;left:76px;bottom:8px;z-index:2147483647;color:#fff;border:0;' +
      'padding:6px 12px;border-radius:16px;font-size:12px;font-weight:600;cursor:pointer;' +
      'box-shadow:0 2px 8px rgba(0,0,0,.35);opacity:.85;';
    paintKeepButton(btn);
    btn.addEventListener('click', (e) => {
      e.stopPropagation();
      keepScroll = !keepScroll;
      try { localStorage.setItem(KEEP_KEY, keepScroll ? '1' : '0'); } catch (err) { /* ignore */ }
      const pane = getPane();
      if (pane) savedTop = pane.scrollTop;
      paintKeepButton(btn);
    });
    document.body.appendChild(btn);
  }
  setInterval(ensureKeepButton, 1000);
  origAdd.call(document, 'DOMContentLoaded', ensureKeepButton);
})();
