// ==UserScript==
// @name         Cineby: Subtitle Fullscreen Fix + Popup Blocker
// @namespace    http://tampermonkey.net/
// @version      2026.12.08
// @description  Keeps subtitles visible in fullscreen on cineby.xyz, blocks ad popups / new tabs opened by clicks (e.g. on pause) and keeps arrow keys controlling the player after focus drifts
// @author       Liam
// @match        https://cineby.xyz/*
// @match        https://*.cineby.xyz/*
// @match        https://*/*
// @icon         https://www.google.com/s2/favicons?sz=64&domain=cineby.xyz
// @grant        none
// @run-at       document-start
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/cineby
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/cineby/cineby_subtitle_fullscreen_popup_block.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/cineby/cineby_subtitle_fullscreen_popup_block.user.js
// ==/UserScript==

(function () {
    'use strict';

    // DEBUG (temporary): proves the script was injected, before any early return.
    console.log('[cineby-debug] injected', location.href, 'frame:', window !== window.top, performance.now().toFixed(0) + 'ms');

    // ---- Popup / new tab blocker ----
    // Runs at document-start in every frame (the player iframe included) so the overrides
    // are in place before the page's ad code. Ads open tabs via window.open, via
    // <a target="_blank"> clicks, via synthetic anchor.click(), or via forms with a blank target.
    // Only act on cineby itself or on frames embedded in a cineby page.
    const CINEBY = /(^|\.)cineby\.[a-z]+$/i;
    const hostOf = u => { try { return new URL(u).hostname; } catch (e) { return ''; } };
    const ancestors = (location.ancestorOrigins && Array.from(location.ancestorOrigins)) || [];
    const isFrame = window !== window.top;
    // The player iframe uses referrerpolicy="no-referrer" and Firefox has no ancestorOrigins,
    // so in that case the embedding page cannot be seen. A frame with no visible parent info
    // is treated as embedded, otherwise the blockers would never run inside the player.
    const parentUnknown = isFrame && ancestors.length === 0 && !document.referrer;
    const inCineby = CINEBY.test(location.hostname) ||
        ancestors.some(o => CINEBY.test(hostOf(o))) ||
        (document.referrer && CINEBY.test(hostOf(document.referrer))) ||
        parentUnknown;
    console.log('[cineby-debug] gate', { inCineby, isFrame, ancestors, referrer: document.referrer });
    if (!inCineby) return;

    const isBlankTarget = t => {
        const v = (t || '').toLowerCase();
        return v !== '' && v !== '_self' && v !== '_top' && v !== '_parent';
    };

    const fakeWindow = () => ({
        closed: false, focus() {}, blur() {}, close() {}, postMessage() {},
        location: { href: '', assign() {}, replace() {} }, document: { write() {}, close() {} }
    });

    const patchWindow = w => {
        try {
            if (w.__tmPatched) return;
            const blocked = function () {
                return fakeWindow();
            };
            Object.defineProperty(w, 'open', { value: blocked, writable: false, configurable: false });
            Object.defineProperty(w, '__tmPatched', { value: true });
        } catch (e) { /* cross-origin or already locked */ }
    };
    patchWindow(window);

    // windows of iframes the page creates later start with a fresh window.open
    try {
        const desc = Object.getOwnPropertyDescriptor(HTMLIFrameElement.prototype, 'contentWindow');
        Object.defineProperty(HTMLIFrameElement.prototype, 'contentWindow', {
            configurable: true,
            get() {
                const w = desc.get.call(this);
                if (w) patchWindow(w);
                return w;
            }
        });
    } catch (e) { /* ignore */ }

    const origAnchorClick = HTMLAnchorElement.prototype.click;
    HTMLAnchorElement.prototype.click = function () {
        if (isBlankTarget(this.target)) {
            return;
        }
        return origAnchorClick.apply(this, arguments);
    };

    const origDispatch = EventTarget.prototype.dispatchEvent;
    EventTarget.prototype.dispatchEvent = function (ev) {
        if (ev && ev.type === 'click' && this instanceof HTMLAnchorElement && isBlankTarget(this.target)) {
            return false;
        }
        return origDispatch.apply(this, arguments);
    };

    const origSubmit = HTMLFormElement.prototype.submit;
    HTMLFormElement.prototype.submit = function () {
        if (isBlankTarget(this.target)) {
            return;
        }
        return origSubmit.apply(this, arguments);
    };

    // links that would open a new tab, trusted or not (capture phase, before the page's handlers)
    const blockLinkEvent = e => {
        const a = e.target && e.target.closest && e.target.closest('a[target]');
        if (a && isBlankTarget(a.target)) {
            e.preventDefault();
            e.stopImmediatePropagation();
        }
    };
    ['click', 'auxclick'].forEach(t => document.addEventListener(t, blockLinkEvent, true));

    // neutralise blank targets as they appear
    const fixTarget = el => {
        if (el.matches && el.matches('a[target], form[target]') && isBlankTarget(el.getAttribute('target'))) {
            el.setAttribute('target', '_self');
        }
    };
    new MutationObserver(muts => {
        for (const m of muts) m.addedNodes.forEach(n => {
            if (n.nodeType !== 1) return;
            fixTarget(n);
            n.querySelectorAll && n.querySelectorAll('a[target], form[target]').forEach(fixTarget);
        });
    }).observe(document, { childList: true, subtree: true });


    // The actual player lives in a cross-origin iframe (vidsrc style embed, domain rotates),
    // so this script has to run inside that frame. It only does anything if the frame
    // contains the player markup (#player, #subText).
    //
    // In fullscreen the player's own #subs layer gets hidden together with the controls.
    // We hide it while fullscreen and render the same text in our own overlay, attached
    // inside the fullscreen element, which stays visible regardless of the controls.

    const OVERLAY_ID = 'tm-cineby-sub-overlay';

    const style = document.createElement('style');
    style.textContent = `
        html.tm-fs #subs { visibility: hidden !important; }
        #${OVERLAY_ID} {
            position: fixed;
            left: 0;
            right: 0;
            bottom: 8%;
            padding: 0 8%;
            text-align: center;
            pointer-events: none;
            z-index: 2147483647;
            display: none;
            font-family: var(--sub-family, inherit);
            font-size: calc(clamp(18px, 2.4vw, 42px) * var(--sub-scale, 1));
            line-height: 1.35;
        }
        #${OVERLAY_ID}.tm-on { display: block; }
        #${OVERLAY_ID} span {
            display: inline;
            white-space: pre-line;
            padding: 0.05em 0.35em;
            color: var(--sub-color, #fff);
            background: var(--sub-bg, rgba(0, 0, 0, 0.75));
            text-shadow: var(--sub-edge, none);
            -webkit-box-decoration-break: clone;
            box-decoration-break: clone;
        }
    `;
    document.documentElement.appendChild(style);

    const overlay = document.createElement('div');
    overlay.id = OVERLAY_ID;
    const overlayText = document.createElement('span');
    overlay.appendChild(overlayText);

    // true fullscreen of an element in this document, or this frame filling the screen
    // because the parent page fullscreened the iframe
    const getFullscreenHost = player => {
        const fsEl = document.fullscreenElement || document.webkitFullscreenElement;
        if (fsEl && fsEl.tagName !== 'VIDEO') return fsEl;
        if (innerWidth >= screen.width - 2 && innerHeight >= screen.height - 2) return player;
        return null;
    };

    const tick = () => {
        const player = document.getElementById('player');
        const subText = document.getElementById('subText');
        if (!player || !subText) return;

        const host = getFullscreenHost(player);
        document.documentElement.classList.toggle('tm-fs', !!host);
        if (!host) {
            overlay.classList.remove('tm-on');
            return;
        }

        if (overlay.parentElement !== host) host.appendChild(overlay);

        // data-cur holds the cue text with real line breaks; fall back to rendered text
        const text = (subText.dataset.cur || subText.innerText || '').trim();
        if (overlayText.textContent !== text) overlayText.textContent = text;
        overlay.classList.toggle('tm-on', !!text);

        // inherit the user's caption style variables (set inline on #player)
        for (const v of ['--sub-scale', '--sub-family', '--sub-color', '--sub-bg', '--sub-edge']) {
            const val = player.style.getPropertyValue(v);
            if (val && overlay.style.getPropertyValue(v) !== val) overlay.style.setProperty(v, val);
        }
    };

    setInterval(tick, 150);
    document.addEventListener('fullscreenchange', tick);
    document.addEventListener('webkitfullscreenchange', tick);

    // ---- Keep keyboard control of the player ----
    // The player is in a cross-origin iframe and only the focused frame gets key presses.
    // Focus drifts to the parent page (ad overlays, blocked popups, page scripts), after which
    // arrow keys do nothing until the player is clicked. The parent copy of this script catches
    // those keys, hands focus back to the player frame and forwards the key to the copy of this
    // script running inside the frame, which replays it on the player.
    const FORWARD_KEYS = new Set(['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', ' ', 'k', 'j', 'l', 'f', 'm', 'c']);
    const MSG_TYPE = 'tm-cineby-key';

    if (window.top === window) {
        const findPlayerFrame = () => {
            let best = null;
            let bestArea = 0;
            document.querySelectorAll('iframe').forEach(f => {
                const r = f.getBoundingClientRect();
                const area = r.width * r.height;
                if (r.width > 300 && r.height > 150 && area > bestArea) {
                    best = f;
                    bestArea = area;
                }
            });
            return best;
        };

        document.addEventListener('keydown', e => {
            if (!e.isTrusted || e.ctrlKey || e.metaKey || e.altKey || !FORWARD_KEYS.has(e.key)) return;
            // only when nothing specific has focus, so typing in search boxes and buttons still work
            const t = e.target;
            if (t && t !== document.body && t !== document.documentElement) return;
            const frame = findPlayerFrame();
            if (!frame || !frame.contentWindow) return;
            e.preventDefault();
            e.stopImmediatePropagation();
            frame.contentWindow.focus();
            frame.contentWindow.postMessage({ type: MSG_TYPE, key: e.key, code: e.code, keyCode: e.keyCode }, '*');
        }, true);
    } else {
        window.addEventListener('message', e => {
            const d = e.data;
            if (e.source !== window.parent || !d || d.type !== MSG_TYPE || !FORWARD_KEYS.has(d.key)) return;
            window.focus();
            const ae = document.activeElement;
            const target = ae && ae !== document.documentElement ? ae : document.body;
            const init = { key: d.key, code: d.code, keyCode: d.keyCode, which: d.keyCode, bubbles: true, cancelable: true };
            target.dispatchEvent(new KeyboardEvent('keydown', init));
            target.dispatchEvent(new KeyboardEvent('keyup', init));
        });
    }
})();
