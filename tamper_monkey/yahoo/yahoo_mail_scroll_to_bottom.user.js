// ==UserScript==
// @name         Yahoo Mail Scroll To Bottom
// @namespace    http://tampermonkey.net/
// @version      2026.12.29.1
// @description  Adds a button to Yahoo Mail folder pages that scrolls the message list to the very bottom, and keeps going while Yahoo loads more emails, until the end of the folder is reached
// @author       Liam
// @match        https://mail.yahoo.com/*
// @icon         https://www.google.com/s2/favicons?sz=64&domain=mail.yahoo.com
// @grant        none
// @run-at       document-idle
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/yahoo
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/yahoo/yahoo_mail_scroll_to_bottom.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/yahoo/yahoo_mail_scroll_to_bottom.user.js
// ==/UserScript==

(function () {
    'use strict';

    const BUTTON_ID = 'tm-yahoo-scroll-bottom-btn';
    const IDLE_LABEL = 'Scroll to bottom';
    const SETTLE_CHECKS = 5;      // list height unchanged this many checks in a row = end of the folder
    const CHECK_MS = 500;

    let running = false;
    let stopRequested = false;

    const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

    // The element that actually scrolls: the nearest scrollable ancestor of the virtual list (the list itself has height:auto)
    const findScroller = () => {
        const list = document.querySelector('[data-test-id="virtual-list"]');
        if (!list) return null;
        for (let el = list; el && el !== document.documentElement; el = el.parentElement) {
            const overflowY = getComputedStyle(el).overflowY;
            if (/(auto|scroll|overlay)/.test(overflowY) && el.scrollHeight > el.clientHeight + 1) return el;
        }
        return document.scrollingElement || document.documentElement;
    };

    const listHeight = () => {
        const ul = document.querySelector('[data-test-id="virtual-list"] > ul');
        return ul ? ul.offsetHeight : 0;
    };

    const setStatus = (text) => {
        const btn = document.getElementById(BUTTON_ID);
        if (btn) btn.textContent = text;
    };

    const run = async () => {
        if (running) { stopRequested = true; return; }
        running = true; stopRequested = false;
        let same = 0, last = -1;
        while (!stopRequested && same < SETTLE_CHECKS) {
            const scroller = findScroller();
            if (!scroller) { setStatus('No message list found'); break; }
            scroller.scrollTop = scroller.scrollHeight;
            // also bring the last rendered email into view, which makes Yahoo load the next chunk
            const items = document.querySelectorAll('[data-test-id="message-list-item"]');
            if (items.length) items[items.length - 1].scrollIntoView({ block: 'end' });
            await sleep(CHECK_MS);
            const h = listHeight();
            same = h === last ? same + 1 : 0;
            last = h;
            setStatus('Scrolling... ' + Math.round(h / 44) + ' emails loaded (click to stop)');
        }
        const done = !stopRequested && same >= SETTLE_CHECKS;
        setStatus(done ? 'Bottom reached, ' + Math.round(last / 44) + ' emails' : stopRequested ? 'Stopped' : IDLE_LABEL);
        running = false;
        setTimeout(() => setStatus(IDLE_LABEL), 5000);
    };

    const ensureButton = () => {
        const onFolder = /^\/n\/(folders|list)\//.test(location.pathname);
        let btn = document.getElementById(BUTTON_ID);
        if (!onFolder) { if (btn) btn.style.display = 'none'; return; }
        if (!btn) {
            btn = document.createElement('button');
            btn.id = BUTTON_ID;
            btn.type = 'button';
            btn.textContent = IDLE_LABEL;
            btn.style.cssText = 'position:fixed;right:18px;bottom:18px;z-index:2147483647;padding:10px 14px;border:0;border-radius:6px;background:#6001d2;color:#fff;font:600 13px/1.2 system-ui,sans-serif;cursor:pointer;box-shadow:0 2px 8px rgba(0,0,0,.35)';
            btn.addEventListener('click', run);
            document.body.appendChild(btn);
        }
        btn.style.display = '';
    };

    setInterval(ensureButton, 1000);
    ensureButton();
})();
