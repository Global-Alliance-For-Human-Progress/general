// ==UserScript==
// @name         Outlook Junk Folder Block Sender Button
// @namespace    http://tampermonkey.net/
// @version      2026.12.13
// @description  Adds a button to the Outlook Junk Email folder that opens the 3 dots menu of the selected (or first) email and clicks Block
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
    const MORE_ACTIONS_RE = /more actions|more options|weitere aktionen|weitere optionen|mehr/i;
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

    const findMoreButton = (message) => {
        const buttons = [...message.querySelectorAll('button, [role="button"]')];
        const labelled = buttons.find((b) => MORE_ACTIONS_RE.test(
            `${b.getAttribute('aria-label') || ''} ${b.getAttribute('title') || ''}`
        ));
        if (labelled) return labelled;
        // Fallback: the last icon-only button of the row is the 3 dots
        const iconOnly = buttons.filter((b) => b.querySelector('i[data-fui-icon], svg') && !b.textContent.trim());
        return iconOnly[iconOnly.length - 1] || null;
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
            hover(message);

            const more = await waitFor(() => findMoreButton(message));
            if (!more) {
                console.warn('[Outlook Block] 3 dots button not found');
                return;
            }
            realClick(more);

            const blockItem = await waitFor(findBlockItem);
            if (!blockItem) {
                console.warn('[Outlook Block] Block menu item not found');
                return;
            }
            realClick(blockItem);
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
        button.title = 'Open the 3 dots menu of the selected (or first) email and click Block';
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
