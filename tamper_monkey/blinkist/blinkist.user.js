// ==UserScript==
// @name         Blinkist: Selectable Reader Text and Background Audio
// @namespace    http://tampermonkey.net/
// @version      2027.01.01.1
// @description  Makes the text of the blinks in the Blinkist reader (the sentence "shards", highlighted or not) selectable and copyable, and keeps the audio playing when you switch to another tab or window
// @author       You
// @match        https://www.blinkist.com/*
// @match        https://www.blinkist.com/reader/*
// @icon         https://www.google.com/s2/favicons?sz=64&domain=blinkist.com
// @grant        GM_addStyle
// @grant        unsafeWindow
// @run-at       document-start
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/blinkist
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/blinkist/blinkist.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/blinkist/blinkist.user.js
// ==/UserScript==

(function () {
    'use strict';

    // Elements whose text should be selectable. Add more selectors here if some text is still not selectable.
    // The reader renders each sentence as a span like data-test-id="unhighlighted-shard" / "highlighted-shard".
    const SELECTABLE = [
        '[data-test-id*="shard"]',
        '[data-start-char]',
    ];
    const SCOPE = SELECTABLE.join(', ');

    // The reader sets user-select: none on the text, so switch it back on for the sentences
    // and everything inside them
    const css = SELECTABLE.map(s => `${s}, ${s} *`).join(',\n') + ` {
        -webkit-user-select: text !important;
        user-select: text !important;
        -webkit-touch-callout: default !important;
        cursor: text !important;
        pointer-events: auto !important;
    }`;

    if (typeof GM_addStyle === 'function') {
        GM_addStyle(css);
    } else {
        const style = document.createElement('style');
        style.textContent = css;
        (document.head || document.documentElement).appendChild(style);
    }

    // ---- Keep audio playing in the background ----
    // The player pauses when the tab becomes hidden or loses focus. Make the page believe it is always
    // visible and focused, and swallow the events it would react to.
    const pageWin = (typeof unsafeWindow !== 'undefined' && unsafeWindow) || window;
    const realHidden = Object.getOwnPropertyDescriptor(pageWin.Document.prototype, 'hidden');
    const isReallyHidden = () => (realHidden && realHidden.get ? realHidden.get.call(document) : false);

    const fake = (obj, prop, value) => {
        try {
            Object.defineProperty(obj, prop, { get: () => value, configurable: true });
        } catch (e) { /* property not overridable, the event blocking below still applies */ }
    };
    fake(pageWin.Document.prototype, 'hidden', false);
    fake(pageWin.Document.prototype, 'webkitHidden', false);
    fake(pageWin.Document.prototype, 'visibilityState', 'visible');
    fake(pageWin.Document.prototype, 'webkitVisibilityState', 'visible');
    try { pageWin.Document.prototype.hasFocus = () => true; } catch (e) { /* ignore */ }

    ['visibilitychange', 'webkitvisibilitychange', 'blur', 'pagehide', 'freeze'].forEach(type => {
        [pageWin, document].forEach(target => {
            target.addEventListener(type, e => {
                // window blur/pagehide fire on window itself; element blurs (inputs, buttons) must still work
                if ((type === 'blur') && e.target !== pageWin && e.target !== document) return;
                e.stopImmediatePropagation();
            }, true);
        });
    });

    // Fallback: if the player still pauses the audio while the tab is really hidden, resume it
    let hiddenSince = 0;
    document.addEventListener('visibilitychange', () => {
        hiddenSince = isReallyHidden() ? Date.now() : 0;
    }, true);
    document.addEventListener('pause', e => {
        const m = e.target;
        if (!hiddenSince || !(m instanceof HTMLMediaElement) || m.ended) return;
        if (Date.now() - hiddenSince > 3000) return; // a pause long after hiding is the user's own, leave it
        m.play().catch(() => { /* autoplay policy, nothing more to do */ });
    }, true);

    const inScope = e => e.target && e.target.closest && e.target.closest(SCOPE);

    // The reader handles mouse/select events itself (click to jump the audio to a sentence, press states,
    // custom context menu), so keep them from reaching those handlers while inside the sentence text
    ['mousedown', 'mouseup', 'selectstart', 'contextmenu', 'copy', 'dragstart'].forEach(type => {
        document.addEventListener(type, e => {
            if (!inScope(e)) return;
            e.stopPropagation();
            if (type === 'dragstart') e.preventDefault();
        }, true);
    });

    // Finishing a drag selection on a sentence must not also count as a click on it (which would seek or navigate)
    document.addEventListener('click', e => {
        if (!inScope(e)) return;
        const sel = window.getSelection();
        if (sel && !sel.isCollapsed) {
            e.preventDefault();
            e.stopPropagation();
        }
    }, true);
})();
