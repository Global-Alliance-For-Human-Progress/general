// ==UserScript==
// @name         Spotify: Selectable Episode Titles and Descriptions
// @namespace    http://tampermonkey.net/
// @version      2026.12.14
// @description  Makes episode titles, show/playlist titles and episode descriptions on open.spotify.com selectable and copyable
// @author       You
// @match        https://open.spotify.com/*
// @icon         https://www.google.com/s2/favicons?sz=64&domain=open.spotify.com
// @grant        GM_addStyle
// @run-at       document-start
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/spotify
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/spotify/spotify_selectable_text.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/spotify/spotify_selectable_text.user.js
// ==/UserScript==

(function () {
    'use strict';

    // Elements whose text should be selectable. Add more selectors here if a title is still not selectable.
    const SELECTABLE = [
        '[data-testid="episodeTitle"]',
        '[data-testid="episode-title"]',
        '[data-testid="entityTitle"]',
        '[data-testid*="escription"]',
        '[data-testid="show-description"]',
        'main h1',
    ];
    const SCOPE = SELECTABLE.join(', ');

    // Spotify sets user-select: none on most of the UI, so switch it back on for the chosen elements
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

    // The page swallows mouse/select events for its own handlers (press states, drag and drop,
    // custom context menu), so keep them from reaching those handlers while inside the selectable text
    ['mousedown', 'mouseup', 'selectstart', 'contextmenu', 'copy'].forEach(type => {
        document.addEventListener(type, e => { if (inScope(e)) e.stopPropagation(); }, true);
    });

    // A title that is a link would start dragging the link instead of selecting its text
    document.addEventListener('dragstart', e => {
        if (inScope(e)) { e.preventDefault(); e.stopPropagation(); }
    }, true);

    // Finishing a drag selection on a linked title must not also follow the link
    document.addEventListener('click', e => {
        if (!inScope(e)) return;
        const sel = window.getSelection();
        if (sel && !sel.isCollapsed && e.target.closest('a')) {
            e.preventDefault();
            e.stopPropagation();
        }
    }, true);
})();
