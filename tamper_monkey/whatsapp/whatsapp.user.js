// ==UserScript==
// @name         WhatsApp Web Keep Alive, Emoji Triple Click, Chat List Scroll Lock and Hidden Chats Search
// @namespace    https://web.whatsapp.com/
// @version      2026.12.31.10
// @description  Keeps WhatsApp Web connected and synced while its tab is in the background, lets a triple click anywhere on an emoji-only message select the whole message, and has an on/off button that keeps the chat list scrolled where you left it when a sent message would otherwise throw it back to the top, and a second on/off button that hides all chats and search results until you press Enter in the search bar. Both buttons show just an emoji (the text appears on hover), can be dragged anywhere and remember their position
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

  // 7. Hidden chats search. With the option on, the chat list is hidden and so are the search
  //    results while you type; they only appear once you press Enter in the search bar, and
  //    hide again as soon as the search text changes or is cleared.
  // New key name so choices saved while this option still defaulted to OFF do not count
  const PRIVATE_KEY = 'tm-wa-private-search-v2';
  // On by default; the button remembers the choice once it has been clicked
  let privateSearch = true;
  try { privateSearch = localStorage.getItem(PRIVATE_KEY) !== '0'; } catch (e) { /* ignore */ }

  // data-tab="3" is the search box's own marker, as a fallback if the container test id differs
  const SEARCH_INPUT = '[data-testid="chat-list-search-container"] input, input[data-tab="3"]';
  let revealed = false;
  let lastSearchValue = '';

  // opacity 0 (not display or visibility) keeps the list laid out so search and Enter still work
  // underneath, and it also hides children that set their own visibility: visible
  const hideStyle = document.createElement('style');
  // Children set pointer-events: auto themselves (the chat list does), which beats the parent's
  // none, so the rules also cover every descendant or the hidden chats could still be clicked
  const HIDE_ROOTS = 'html.tm-wa-hide-chats #pane-side, html.tm-wa-hide-chats [data-testid="chat-list-search-container"] ~ *';
  hideStyle.textContent = HIDE_ROOTS + ' { opacity: 0 !important; }' +
    HIDE_ROOTS.split(', ').map((r) => r + ', ' + r + ' *').join(', ') + ' { pointer-events: none !important; }';
  document.documentElement.appendChild(hideStyle);

  const getSearchInput = () => document.querySelector(SEARCH_INPUT);
  const isSearchInput = (el) => !!(el && el.matches && el.matches(SEARCH_INPUT));

  function applyHideChats() {
    document.documentElement.classList.toggle('tm-wa-hide-chats', privateSearch && !revealed);
  }

  function onSearchChanged(value) {
    if (value !== lastSearchValue) { lastSearchValue = value; revealed = false; }
    applyHideChats();
  }

  origAdd.call(document, 'input', (e) => {
    if (isSearchInput(e.target)) onSearchChanged(e.target.value);
  }, true);
  // The Enter that reveals the results must not reach WhatsApp, which would open the first
  // result. It is swallowed in the capture phase, before WhatsApp's own handlers see it.
  function revealOnEnter(e) {
    if (e.key !== 'Enter' || !isSearchInput(e.target)) return;
    if (!privateSearch || revealed || e.target.value === '') return;
    e.preventDefault();
    e.stopImmediatePropagation();
    if (e.type !== 'keydown') return;
    lastSearchValue = e.target.value;
    revealed = true;
    revealedByEnterAt = Date.now();
    applyHideChats();
  }
  let revealedByEnterAt = 0;
  origAdd.call(document, 'keydown', revealOnEnter, true);
  // keypress and keyup of that same Enter are swallowed too
  ['keypress', 'keyup'].forEach((type) => {
    origAdd.call(document, type, (e) => {
      if (e.key !== 'Enter' || !isSearchInput(e.target) || Date.now() - revealedByEnterAt > 500) return;
      e.preventDefault();
      e.stopImmediatePropagation();
    }, true);
  });
  // Also catches the search being cleared by the x button or Escape, which fire no input event
  setInterval(() => {
    const input = getSearchInput();
    onSearchChanged(input ? input.value : '');
  }, 100);

  // Positions the user dragged the buttons to, remembered per button
  const POS_KEY = 'tm-wa-button-positions';
  function loadPositions() {
    try { return JSON.parse(localStorage.getItem(POS_KEY)) || {}; } catch (e) { return {}; }
  }
  function savePosition(id, left, top) {
    try {
      const all = loadPositions();
      all[id] = { left, top };
      localStorage.setItem(POS_KEY, JSON.stringify(all));
    } catch (e) { /* ignore */ }
  }
  function placeButton(btn, left, top) {
    const maxLeft = Math.max(0, window.innerWidth - btn.offsetWidth);
    const maxTop = Math.max(0, window.innerHeight - btn.offsetHeight);
    btn.style.left = Math.min(Math.max(0, left), maxLeft) + 'px';
    btn.style.top = Math.min(Math.max(0, top), maxTop) + 'px';
    btn.style.bottom = 'auto';
  }

  // Drag a button anywhere; a press that barely moves still counts as a click
  function makeDraggable(btn, id) {
    let startX, startY, startLeft, startTop, pressed = false, dragging = false;
    btn.addEventListener('pointerdown', (e) => {
      if (e.button !== 0) return;
      const r = btn.getBoundingClientRect();
      startX = e.clientX; startY = e.clientY; startLeft = r.left; startTop = r.top;
      pressed = true; dragging = false;
      btn.setPointerCapture(e.pointerId);
    });
    btn.addEventListener('pointermove', (e) => {
      if (!pressed) return;
      const dx = e.clientX - startX;
      const dy = e.clientY - startY;
      if (!dragging && Math.hypot(dx, dy) < 5) return;
      dragging = true;
      btn.style.cursor = 'grabbing';
      placeButton(btn, startLeft + dx, startTop + dy);
    });
    const end = (e) => {
      if (!pressed) return;
      pressed = false;
      btn.style.cursor = 'pointer';
      if (btn.hasPointerCapture(e.pointerId)) btn.releasePointerCapture(e.pointerId);
      if (dragging) {
        const r = btn.getBoundingClientRect();
        savePosition(id, r.left, r.top);
        // swallow the click that follows a drag so it does not toggle the option
        btn.dataset.justDragged = '1';
        setTimeout(() => { delete btn.dataset.justDragged; }, 0);
      }
    };
    btn.addEventListener('pointerup', end);
    btn.addEventListener('pointercancel', end);
  }

  // keep dragged buttons on screen if the window shrinks
  origAdd.call(window, 'resize', () => {
    document.querySelectorAll('.tm-wa-btn').forEach((btn) => {
      const r = btn.getBoundingClientRect();
      placeButton(btn, r.left, r.top);
    });
  });

  // Diagnostics for a browser where the option does not seem to work
  console.log('[WhatsApp helper] running, version 2026.12.31.10, hide chats until Enter:', privateSearch ? 'ON' : 'OFF');
  setTimeout(() => {
    if (!getSearchInput()) console.warn('[WhatsApp helper] search box not found, hide chats until Enter cannot work here');
    if (!getPane()) console.warn('[WhatsApp helper] chat list (#pane-side) not found');
  }, 15000);

  function makeToggleButton(id, top, title, labelOn, labelOff, isOn, setOn) {
    if (!document.body || document.getElementById(id)) return;
    const btn = document.createElement('button');
    btn.id = id;
    btn.className = 'tm-wa-btn';
    btn.type = 'button';
    btn.style.cssText = 'position:fixed;left:8px;top:' + top + 'px;z-index:2147483647;color:#fff;border:0;' +
      'padding:6px 10px;border-radius:16px;font-size:16px;line-height:1;cursor:pointer;' +
      'box-shadow:0 2px 8px rgba(0,0,0,.35);opacity:.85;touch-action:none;user-select:none;';
    // Only the emoji is shown; the text, with the current state, appears on hover
    const icon = labelOn.split(' ')[0];
    const paint = () => {
      const text = (isOn() ? labelOn : labelOff).slice(icon.length).trim();
      btn.textContent = icon;
      btn.title = text + '\n' + title;
      btn.style.background = isOn() ? '#00a884' : '#667781';
    };
    paint();
    makeDraggable(btn, id);
    btn.addEventListener('click', (e) => {
      e.stopPropagation();
      if (btn.dataset.justDragged) return;
      setOn(!isOn());
      paint();
    });
    document.body.appendChild(btn);
    const saved = loadPositions()[id];
    if (saved) placeButton(btn, saved.left, saved.top);
  }

  function ensureButtons() {
    // Default place: in the left nav rail, under its icons (a dragged position overrides it)
    makeToggleButton('tm-wa-keep-scroll-btn', 432,
      'When on, sending a message does not throw the chat list back to the top',
      '📌 Keep list scroll: ON', '📌 Keep list scroll: OFF',
      () => keepScroll,
      (on) => {
        keepScroll = on;
        try { localStorage.setItem(KEEP_KEY, on ? '1' : '0'); } catch (err) { /* ignore */ }
        const pane = getPane();
        if (pane) savedTop = pane.scrollTop;
      });
    makeToggleButton('tm-wa-private-search-btn', 486,
      'When on, chats and search results stay hidden until you press Enter in the search bar',
      '🙈 Hide chats until Enter: ON', '🙈 Hide chats until Enter: OFF',
      () => privateSearch,
      (on) => {
        privateSearch = on;
        try { localStorage.setItem(PRIVATE_KEY, on ? '1' : '0'); } catch (err) { /* ignore */ }
        revealed = false;
        applyHideChats();
      });
  }
  setInterval(ensureButtons, 1000);
  origAdd.call(document, 'DOMContentLoaded', ensureButtons);
  applyHideChats();
})();
