// ==UserScript==
// @name         Outlook Junk Folder Block Sender Button
// @namespace    http://tampermonkey.net/
// @version      2026.12.13.7
// @description  Adds a button to the Outlook Junk Email folder that opens the 3 dots menu of the selected (or first) email and hovers Block so its submenu opens
// @author       Liam
// @match        https://outlook.live.com/mail/*
// @icon         https://www.google.com/s2/favicons?sz=64&domain=outlook.live.com
// @grant        none
// @run-at       document-idle
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/outlook
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/outlook/outlook_junk_block_sender.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/outlook/outlook_junk_block_sender.user.js
// ==/UserScript==

(function () {
    'use strict';

    const BUTTON_ID = 'tm-outlook-block-sender-btn';
    const JUNK_PATH = '/mail/junkemail';

    // Labels of the 3 dots button and the Block menu item (English and German UI)
    // Real aria-label is "More message actions"
    const MORE_ACTIONS_RE = /more\s+(\w+\s+)?(actions|options)|weitere\s+\w*(aktionen|optionen)/i;
    const BLOCK_RE = /^\s*(block|blockieren|sperren)\s*$/i;

    // TEMPORARY DEBUG (remove again): traces what happens so console_log_forwarder can write it to a file
    const dbg = (...a) => console.log('[Outlook Block DEBUG]', ...a);
    const short = (el) => (el && el.outerHTML ? el.outerHTML.slice(0, 500) : String(el));

    const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

    const waitFor = async (finder, timeout = 3000, interval = 50) => {
        const end = Date.now() + timeout;
        while (Date.now() < end) {
            const found = finder();
            if (found) return found;
            await sleep(interval);
        }
        return null;
    };

    const fire = (el, types) => {
        for (const type of types) {
            const Ctor = type.startsWith('pointer') ? PointerEvent : MouseEvent;
            el.dispatchEvent(new Ctor(type, { bubbles: true, cancelable: true, composed: true, view: window }));
        }
    };

    // Outlook only renders the hover actions (3 dots) while the pointer is over the row
    const hover = (el) => fire(el, ['pointerover', 'pointerenter', 'mouseover', 'mouseenter', 'mousemove']);

    const realClick = (el) => {
        fire(el, ['pointerdown', 'mousedown', 'pointerup', 'mouseup']);
        el.click();
    };

    const getTargetMessage = () => {
        const options = [...document.querySelectorAll('[role="listbox"] [role="option"]')]
            .filter((el) => el.offsetParent !== null);
        return options.find((el) => el.getAttribute('aria-selected') === 'true') || options[0] || null;
    };

    // Font icons put a glyph into the <i>, so "icon only" means: no text outside the icon elements
    const hasOnlyIcon = (b) => {
        if (!b.querySelector('i[data-fui-icon], svg')) return false;
        const clone = b.cloneNode(true);
        clone.querySelectorAll('i, svg').forEach((n) => n.remove());
        return !clone.textContent.trim();
    };

    // Never click anything that could delete, move or otherwise change the email
    const DANGEROUS_RE = /delete|remove|archive|move|junk|spam|report|phish|l(ö|oe)schen|entfernen|archivieren|verschieben|melden/i;
    const labelOf = (b) => `${b.getAttribute('aria-label') || ''} ${b.getAttribute('title') || ''}`;

    const isVisible = (el) => el.getClientRects().length > 0;

    const pickMoreButton = (root) => {
        const buttons = [...root.querySelectorAll('button, [role="button"]')]
            .filter((b) => isVisible(b) && !DANGEROUS_RE.test(labelOf(b)));
        const labelled = buttons.find((b) => MORE_ACTIONS_RE.test(labelOf(b)));
        if (labelled) return labelled;
        // The 3 dots button opens a menu, the delete/pin/flag buttons do not
        const menuTriggers = buttons.filter((b) => hasOnlyIcon(b) && b.getAttribute('aria-haspopup') === 'menu');
        return menuTriggers[menuTriggers.length - 1] || null;
    };

    // The 3 dots is either on the list row (hover actions) or in the header of the reading pane
    const findMoreButton = (message) => {
        const inRow = pickMoreButton(message);
        if (inRow) return inRow;
        if (message.getAttribute('aria-selected') !== 'true') return null;
        const outside = [...document.querySelectorAll('button, [role="button"]')]
            .filter((b) => !b.closest('[role="listbox"]') && isVisible(b) && !DANGEROUS_RE.test(labelOf(b)))
            .find((b) => MORE_ACTIONS_RE.test(labelOf(b)));
        return outside || null;
    };

    // Outlook shows the row actions on hover or keyboard focus, so trigger both
    const revealActions = (message) => {
        hover(message);
        try { message.focus({ preventScroll: true }); } catch (e) {}
        message.dispatchEvent(new FocusEvent('focusin', { bubbles: true }));
    };

    const findBlockItem = () => {
        const items = document.querySelectorAll('.fui-MenuItem, [role="menuitem"]');
        return [...items].find((el) => {
            const content = el.querySelector('.fui-MenuItem__content');
            return BLOCK_RE.test((content || el).textContent);
        }) || null;
    };

    let running = false;

    const blockSelectedSender = async (button) => {
        if (running) return;
        running = true;
        button.disabled = true;
        try {
            const message = getTargetMessage();
            if (!message) {
                console.warn('[Outlook Block] no email found in the list');
                return;
            }
            message.scrollIntoView({ block: 'nearest' });
            if (message.getAttribute('aria-selected') !== 'true') {
                realClick(message);
                await sleep(400);
            }
            const more = await waitFor(() => {
                revealActions(message);
                return findMoreButton(message);
            }, 3000, 150);
            if (!more) {
                console.warn('[Outlook Block] 3 dots button not found. Buttons mentioning "more" or "mehr":',
                    [...document.querySelectorAll('button, [role="button"]')]
                        .filter((b) => /more|mehr|weitere/i.test(labelOf(b)))
                        .map((b) => `${labelOf(b).trim()} | visible=${isVisible(b)} | inList=${!!b.closest('[role="listbox"]')}`));
                return;
            }
            dbg('target row:', short(message).slice(0, 300));
            dbg('clicking candidate, inRow=' + message.contains(more) + ' inListbox=' + !!more.closest('[role="listbox"]') + ':', short(more));
            dbg('candidate ancestors:', (() => { const a = []; for (let e = more.parentElement; e && a.length < 8; e = e.parentElement) a.push(e.tagName + (e.getAttribute('role') ? '[role=' + e.getAttribute('role') + ']' : '') + (e.getAttribute('aria-label') ? '[aria-label=' + e.getAttribute('aria-label') + ']' : '')); return a.join(' < '); })());
            dbg('all visible buttons matching MORE:', [...document.querySelectorAll('button, [role="button"]')].filter((b) => isVisible(b) && MORE_ACTIONS_RE.test(labelOf(b))).map((b) => labelOf(b).trim()).join(' || '));
            realClick(more);

            const blockItem = await waitFor(findBlockItem);
            if (!blockItem) {
                console.warn('[Outlook Block] Block menu item not found');
                dbg('open menu items:', [...document.querySelectorAll('.fui-MenuItem, [role="menuitem"]')].map((el) => el.textContent.trim()).join(' | '));
                return;
            }
            // Only hover: this opens the Block submenu, the final choice stays with the user
            hover(blockItem);
            blockItem.focus({ preventScroll: true });
        } finally {
            button.disabled = false;
            running = false;
        }
    };

    const addButton = () => {
        const onJunk = location.pathname.toLowerCase().startsWith(JUNK_PATH);
        const existing = document.getElementById(BUTTON_ID);
        if (!onJunk) {
            if (existing) existing.remove();
            return;
        }
        if (existing || !document.body) return;

        const button = document.createElement('button');
        button.id = BUTTON_ID;
        button.type = 'button';
        button.textContent = 'Block sender';
        button.title = 'Open the 3 dots menu of the selected (or first) email and hover Block';
        Object.assign(button.style, {
            position: 'fixed',
            bottom: '20px',
            right: '20px',
            zIndex: '2147483647',
            padding: '10px 16px',
            background: '#c50f1f',
            color: '#fff',
            border: 'none',
            borderRadius: '6px',
            font: '600 14px Segoe UI, sans-serif',
            cursor: 'pointer',
            boxShadow: '0 2px 8px rgba(0,0,0,.35)'
        });
        button.addEventListener('click', () => blockSelectedSender(button));
        document.body.appendChild(button);
    };

    // Outlook is a single page app: re-check on every DOM change (cheap) so the button follows folder navigation
    new MutationObserver(addButton).observe(document.documentElement, { childList: true, subtree: true });
    addButton();
})();
