// ==UserScript==
// @name         Outlook Junk Folder Block Sender Button
// @namespace    http://tampermonkey.net/
// @version      2026.12.13.10
// @description  Adds a button to the Outlook Junk Email folder that opens the 3 dots menu of the selected (or first) email, hovers Block, clicks the first option of its submenu and confirms the Block dialog with OK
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
    // Real aria-label is "More message actions"; must stay strict, the ribbon has "Expand to see more New options" etc.
    const MORE_ACTIONS_RE = /more message actions|weitere nachrichtenaktionen|weitere nachrichtenoptionen/i;
    const BLOCK_RE = /^\s*(block|blockieren|sperren)\s*$/i;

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

    const allMenuItems = () => [...document.querySelectorAll('.fui-MenuItem, [role="menuitem"]')];

    // First visible menu item that was not in the menu before the Block submenu opened
    const findFirstNewItem = (before) => allMenuItems().find((el) => !before.has(el) && isVisible(el)) || null;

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
            realClick(more);

            const blockItem = await waitFor(findBlockItem);
            if (!blockItem) {
                console.warn('[Outlook Block] Block menu item not found');
                return;
            }
            // Hover opens the Block submenu, then click its first option
            const before = new Set(allMenuItems());
            hover(blockItem);
            blockItem.focus({ preventScroll: true });
            let firstOption = await waitFor(() => findFirstNewItem(before), 1500);
            if (!firstOption) {
                // Keyboard fallback: Right Arrow opens a submenu
                blockItem.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', code: 'ArrowRight', keyCode: 39, which: 39, bubbles: true, cancelable: true }));
                firstOption = await waitFor(() => findFirstNewItem(before), 1500);
            }
            if (!firstOption) {
                console.warn('[Outlook Block] Block submenu did not open');
                return;
            }
            realClick(firstOption);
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
        button.title = 'Open the 3 dots menu of the selected (or first) email, hover Block and click its first option';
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

    // Confirms the "Block <sender>?" dialog that appears after choosing Block sender in the submenu.
    // Only dialogs whose title starts with Block (or Blockieren) are confirmed, never other dialogs like delete.
    const BLOCK_DIALOG_TITLE_RE = /^\s*(block|blockieren)\b/i;
    const OK_RE = /^\s*(ok)\s*$/i;
    const confirmedDialogs = new WeakSet();

    const confirmBlockDialog = () => {
        if (!location.pathname.toLowerCase().startsWith(JUNK_PATH)) return;
        for (const dialog of document.querySelectorAll('[role="dialog"]')) {
            if (confirmedDialogs.has(dialog)) continue;
            const title = dialog.querySelector('[id^="dialog-title"], .fui-DialogTitle');
            if (!title || !BLOCK_DIALOG_TITLE_RE.test(title.textContent)) continue;
            const ok = [...dialog.querySelectorAll('button')].find((b) => OK_RE.test(b.textContent));
            if (!ok) continue;
            confirmedDialogs.add(dialog);
            realClick(ok);
        }
    };

    // Outlook is a single page app: re-check on every DOM change (cheap) so the button follows folder navigation
    new MutationObserver(() => {
        addButton();
        confirmBlockDialog();
    }).observe(document.documentElement, { childList: true, subtree: true });
    addButton();
})();
