// ==UserScript==
// @name         Yahoo Mail Delete All Emails In Folder
// @namespace    http://tampermonkey.net/
// @version      2026.12.29
// @description  Adds a button to Yahoo Mail folder pages that deletes every email in the open folder in one go (select all, "select all N conversations", Delete, confirm), repeating until the folder is empty. Yahoo has no setting for more than ~100 emails per page, so this replaces paging
// @author       Liam
// @match        https://mail.yahoo.com/*
// @icon         https://www.google.com/s2/favicons?sz=64&domain=mail.yahoo.com
// @grant        none
// @run-at       document-idle
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/yahoo
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/yahoo/yahoo_mail_delete_all.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/yahoo/yahoo_mail_delete_all.user.js
// ==/UserScript==

(function () {
    'use strict';

    const BUTTON_ID = 'tm-yahoo-delete-all-btn';
    const MAX_ROUNDS = 500;

    // Labels (English and German UI)
    const SELECT_ALL_RE = /^\s*(select all|alle auswählen|alle auswaehlen)\s*$/i;
    const SELECT_ALL_N_RE = /(select all|alle).*(conversations?|messages?|emails?|unterhaltungen|nachrichten|e-mails?)|(conversations?|messages?|emails?|unterhaltungen|nachrichten|e-mails?).*(select all|alle .*auswählen)/i;
    const DELETE_RE = /^\s*(delete|löschen|loeschen)\s*$/i;
    const CONFIRM_RE = /^\s*(delete|ok|yes|löschen|ja|confirm|bestätigen)\s*$/i;

    const ROW_SELECTORS = [
        '[data-test-id="message-list-item"]',
        '[data-test-id="virtual-list-item"]',
        'ul[data-test-id="message-list"] > li',
        '[role="listbox"] [role="option"]',
        '[data-test-id="message-group-wrapper"] li'
    ];

    let running = false;
    let stopRequested = false;

    const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

    const waitFor = async (finder, timeout = 4000, interval = 100) => {
        const end = Date.now() + timeout;
        while (Date.now() < end) {
            const found = finder();
            if (found) return found;
            await sleep(interval);
        }
        return null;
    };

    const visible = (el) => !!(el && el.offsetParent !== null && el.getBoundingClientRect().width > 0);

    const labelOf = (el) => (
        el.getAttribute('aria-label') || el.getAttribute('title') || el.getAttribute('data-test-id') || el.textContent || ''
    ).trim();

    const click = (el) => {
        el.scrollIntoView({ block: 'nearest' });
        ['pointerdown', 'mousedown', 'pointerup', 'mouseup', 'click'].forEach((type) => {
            el.dispatchEvent(new MouseEvent(type, { bubbles: true, cancelable: true, view: window }));
        });
    };

    const rowCount = () => {
        for (const sel of ROW_SELECTORS) {
            const n = [...document.querySelectorAll(sel)].filter(visible).length;
            if (n > 0) return n;
        }
        return 0;
    };

    const clickables = () => [...document.querySelectorAll('button, [role="button"], [role="checkbox"], input[type="checkbox"], a, span[class*="select"], label')].filter(visible);

    // The checkbox in the toolbar above the list (not the ones inside a message row)
    const findSelectAllCheckbox = () => {
        const all = clickables();
        const byLabel = all.find((el) => SELECT_ALL_RE.test(labelOf(el)) && !el.closest(ROW_SELECTORS.join(',')));
        if (byLabel) return byLabel;
        const boxes = all.filter((el) => (el.matches('[role="checkbox"], input[type="checkbox"]') || /checkbox/i.test(el.getAttribute('data-test-id') || '')) && !el.closest(ROW_SELECTORS.join(',')));
        boxes.sort((a, b) => a.getBoundingClientRect().top - b.getBoundingClientRect().top);
        return boxes[0] || null;
    };

    // Yahoo offers "Select all N conversations" after the visible page has been selected
    const findSelectAllInFolder = () => clickables().find((el) => {
        const text = labelOf(el);
        return text.length < 120 && SELECT_ALL_N_RE.test(text) && !SELECT_ALL_RE.test(text) && !el.closest(ROW_SELECTORS.join(','));
    });

    const findDelete = () => {
        const all = clickables();
        return all.find((el) => /toolbar-delete|delete-btn/i.test(el.getAttribute('data-test-id') || ''))
            || all.find((el) => DELETE_RE.test(labelOf(el)) && !el.closest(ROW_SELECTORS.join(',')));
    };

    const findConfirm = () => {
        const dialogs = [...document.querySelectorAll('[role="dialog"], [role="alertdialog"], [class*="modal"], [data-test-id*="dialog"]')].filter(visible);
        for (const d of dialogs) {
            const btn = [...d.querySelectorAll('button, [role="button"]')].filter(visible).find((b) => CONFIRM_RE.test(labelOf(b)));
            if (btn) return btn;
        }
        return null;
    };

    const setStatus = (text) => {
        const btn = document.getElementById(BUTTON_ID);
        if (btn) btn.textContent = text;
    };

    const idleLabel = 'Delete ALL emails in this folder';

    const deleteRound = async () => {
        const before = rowCount();
        if (before === 0) return 'empty';

        const box = await waitFor(findSelectAllCheckbox, 3000);
        if (!box) return 'no-select-all';
        click(box);
        await sleep(500);

        const everything = await waitFor(findSelectAllInFolder, 1500);
        if (everything) { click(everything); await sleep(500); }

        const del = await waitFor(findDelete, 3000);
        if (!del) return 'no-delete';
        click(del);

        const confirm = await waitFor(findConfirm, 1500);
        if (confirm) click(confirm);

        // Wait for the list to change (or empty out)
        const changed = await waitFor(() => rowCount() !== before || rowCount() === 0, 15000, 250);
        await sleep(800);
        return changed ? 'ok' : 'stuck';
    };

    const run = async () => {
        if (running) { stopRequested = true; setStatus('Stopping...'); return; }
        const folder = decodeURIComponent((location.pathname.match(/folders\/([^/?]+)/) || [, 'this folder'])[1]);
        if (!confirm('Permanently delete ALL emails in the open Yahoo folder (' + folder + ')?\n\nThis repeats until the folder is empty. Click the button again to stop.')) return;
        running = true; stopRequested = false;
        let rounds = 0, result = 'ok';
        while (!stopRequested && rounds < MAX_ROUNDS) {
            rounds++;
            setStatus('Deleting... round ' + rounds + ' (click to stop)');
            result = await deleteRound();
            if (result !== 'ok') break;
        }
        running = false;
        const msg = stopRequested ? 'Stopped after ' + rounds + ' rounds'
            : result === 'empty' ? 'Folder is empty'
            : result === 'ok' ? 'Stopped at the round limit'
            : result === 'no-select-all' ? 'Could not find the select all checkbox'
            : result === 'no-delete' ? 'Could not find the Delete button'
            : 'Deleting seems stuck, check the page';
        setStatus(msg);
        setTimeout(() => setStatus(idleLabel), 6000);
    };

    const ensureButton = () => {
        const onFolder = /^\/n\/(folders|list)\//.test(location.pathname);
        let btn = document.getElementById(BUTTON_ID);
        if (!onFolder) { if (btn) btn.style.display = 'none'; return; }
        if (!btn) {
            btn = document.createElement('button');
            btn.id = BUTTON_ID;
            btn.type = 'button';
            btn.textContent = idleLabel;
            btn.style.cssText = 'position:fixed;right:18px;bottom:18px;z-index:2147483647;padding:10px 14px;border:0;border-radius:6px;background:#d93025;color:#fff;font:600 13px/1.2 system-ui,sans-serif;cursor:pointer;box-shadow:0 2px 8px rgba(0,0,0,.35)';
            btn.addEventListener('click', run);
            document.body.appendChild(btn);
        }
        btn.style.display = '';
    };

    setInterval(ensureButton, 1000);
    ensureButton();
})();
