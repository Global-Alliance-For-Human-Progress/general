// ==UserScript==
// @name         Blinkist: Selectable Reader Text
// @namespace    http://tampermonkey.net/
// @version      2026.12.27
// @description  Makes the text of the blinks in the Blinkist reader (the sentence "shards", highlighted or not) selectable and copyable
// @author       You
// @match        https://www.blinkist.com/*
// @match        https://www.blinkist.com/reader/*
// @icon         https://www.google.com/s2/favicons?sz=64&domain=blinkist.com
// @grant        GM_addStyle
// @run-at       document-start
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/blinkist
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/blinkist/blinkist_selectable_text.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/blinkist/blinkist_selectable_text.user.js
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
