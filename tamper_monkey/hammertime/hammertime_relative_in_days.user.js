// ==UserScript==
// @name         Hammertime Relative Time In Days
// @namespace    http://tampermonkey.net/
// @version      2026.12.27
// @description  On hammertime.cyou, shows the relative timestamp row (R, e.g. "4 months ago") in days (e.g. "112 days ago") instead of months or years
// @author       You
// @match        https://hammertime.cyou/*
// @icon         https://www.google.com/s2/favicons?sz=64&domain=hammertime.cyou
// @grant        none
// @run-at       document-idle
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/hammertime
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/hammertime/hammertime_relative_in_days.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/hammertime/hammertime_relative_in_days.user.js
// ==/UserScript==

(function () {
    'use strict';

    const DAY_MS = 24 * 60 * 60 * 1000;
    const SELECTOR = 'tr[data-testid="timestamp-row-R"] time[datetime]';

    // Same wording as Discord's relative format, but always counted in days.
    // Under one day we leave Discord's own text alone (hours/minutes/seconds).
    function formatDays(target) {
        const diff = target - Date.now();
        const days = Math.floor(Math.abs(diff) / DAY_MS);
        if (days < 1) return null;
        const unit = days === 1 ? 'day' : 'days';
        return diff < 0 ? `${days} ${unit} ago` : `in ${days} ${unit}`;
    }

    function fix(time) {
        const target = new Date(time.getAttribute('datetime')).getTime();
        if (Number.isNaN(target)) return;
        const text = formatDays(target);
        if (text === null) return;
        // Edit the existing text node in place so the page's own framework keeps its reference to it.
        const node = time.firstChild;
        if (node && node.nodeType === Node.TEXT_NODE) {
            if (node.nodeValue !== text) node.nodeValue = text;
        } else if (time.textContent !== text) {
            time.textContent = text;
        }
    }

    function run() {
        document.querySelectorAll(SELECTOR).forEach(fix);
    }

    // The page re-renders this row when the date changes and refreshes its relative text on a timer,
    // so re-apply on every DOM change (batched to one run per frame; our own edit is a no-op the second time).
    let scheduled = false;
    new MutationObserver(() => {
        if (scheduled) return;
        scheduled = true;
        requestAnimationFrame(() => {
            scheduled = false;
            run();
        });
    }).observe(document.body, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['datetime'] });

    run();
})();
