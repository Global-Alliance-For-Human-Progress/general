// ==UserScript==
// @name         Swisscom Data Usage Tracker - Dynamic Colors
// @namespace    http://tampermonkey.net/
// @version      2027.01.02
// @description  Colors the Swisscom cockpit data bar by burn rate and adds an ideal billing-period pace bar plus exact percentage
// @author       You
// @match        https://cockpit.swisscom.ch/cockpit/device/Postpaid*
// @grant        none
// @run-at       document-idle
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/swisscom
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/swisscom/swisscom.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/swisscom/swisscom.user.js
// ==/UserScript==

(function() {
    'use strict';

    const PACE_ID = 'swisscom-pace-tracker';

    const RENEWAL_KEY = 'swisscom-pace-renewal';

    // "Will be renewed on 01.12.26 (CET)": look in the card, then in its surroundings, then
    // the whole page; remember the last date seen (the overview page may not show it) and
    // finally assume the 1st of next month.
    function findRenewal(card) {
        const re = /renewed on\s*(\d{1,2})\.(\d{1,2})\.(\d{2,4})/i;
        let el = card;
        let m = null;
        for (let i = 0; el && i < 10 && !m; i++, el = el.parentElement) {
            m = el.textContent.replace(/\s+/g, ' ').match(re);
        }
        if (!m) m = document.body.textContent.replace(/\s+/g, ' ').match(re);
        if (m) {
            const year = m[3].length === 2 ? 2000 + parseInt(m[3], 10) : parseInt(m[3], 10);
            const d = new Date(year, parseInt(m[2], 10) - 1, parseInt(m[1], 10));
            try { localStorage.setItem(RENEWAL_KEY, d.toISOString()); } catch (e) { /* ignore */ }
            return rollForward(d);
        }
        try {
            const saved = localStorage.getItem(RENEWAL_KEY);
            if (saved) return rollForward(new Date(saved));
        } catch (e) { /* ignore */ }
        const now = new Date();
        return new Date(now.getFullYear(), now.getMonth() + 1, 1);
    }

    // a remembered date in the past means the period has renewed since: move it forward by months
    function rollForward(d) {
        const now = new Date();
        const out = new Date(d);
        while (out <= now) out.setMonth(out.getMonth() + 1);
        return out;
    }

    function parseCard(card) {
        const text = card.textContent.replace(/\s+/g, ' ');

        // "55.4 GB left of 60 GB"
        const left = text.match(/([\d.,']+)\s*GB left of\s*([\d.,']+)\s*GB/i);
        if (!left) return null;
        const remainingGb = parseFloat(left[1].replace(/[',]/g, ''));
        const totalGb = parseFloat(left[2].replace(/[',]/g, ''));
        if (!totalGb) return null;

        const renewal = findRenewal(card);
        const start = new Date(renewal);
        start.setMonth(start.getMonth() - 1);

        return { remainingGb, totalGb, usedGb: totalGb - remainingGb, start, renewal };
    }

    function colorFor(actual, ideal) {
        if (actual > ideal + 5) return '#dc2626'; // Red
        if (actual > ideal) return '#ea580c';     // Orange
        return '#16a34a';                         // Green
    }

    function injectSwisscomBars() {
        document.querySelectorAll('.bar-chart-horizontal').forEach((bar) => {
            const indicator = bar.querySelector('.bar-chart__progress .indicator');
            if (!indicator) return;

            // the smallest surrounding block that holds this bar's "34.8 GB left of 40 GB" text
            let card = bar.parentElement;
            for (let i = 0; card && i < 6 && !/GB left of/i.test(card.textContent); i++) card = card.parentElement;
            if (!card || !/GB left of/i.test(card.textContent) || card.querySelectorAll('.bar-chart-horizontal').length !== 1) return;

            const data = parseCard(card);
            if (!data) return;

            const now = new Date();
            const idealPct = Math.min(Math.max((now - data.start) / (data.renewal - data.start) * 100, 0), 100);
            const actualPct = Math.min(Math.max(data.usedGb / data.totalGb * 100, 0), 100);
            const idealGb = data.totalGb * idealPct / 100;
            const color = colorFor(actualPct, idealPct);

            // Recolor Swisscom's own bar (it shows remaining, we color by burn rate)
            indicator.style.backgroundColor = color;

            if (!card.dataset.scId) card.dataset.scId = String(Math.random()).slice(2, 8);
            const id = `${PACE_ID}-${card.dataset.scId}`;
            let container = document.getElementById(id);

            if (!container) {
                container = document.createElement('div');
                container.id = id;
                container.style.cssText = 'margin: 12px 0 8px; width: 100%; font-family: inherit;';
                bar.parentNode.insertBefore(container, bar.nextSibling);
            }

            const html = `
                <div style="display: flex; justify-content: space-between; align-items: baseline; font-size: 13px; margin-bottom: 4px;">
                    <span style="font-weight: 600;">Used: ${data.usedGb.toFixed(1)} GB</span>
                    <span style="font-weight: 700; font-size: 16px; color: ${color};">${actualPct.toFixed(1)}%</span>
                </div>
                <div style="position: relative; overflow: hidden; border-radius: 3px; background-color: ${color}33; height: 6px; width: 100%;">
                    <div style="height: 100%; background-color: ${color}; width: ${actualPct}%; transition: width 0.5s ease-in-out;"></div>
                </div>
                <div style="display: flex; justify-content: space-between; align-items: baseline; font-size: 13px; margin: 10px 0 4px; opacity: 0.8;">
                    <span>Ideal pace: ${idealGb.toFixed(1)} GB / ${data.totalGb} GB</span>
                    <span style="font-weight: 700;">${idealPct.toFixed(1)}%</span>
                </div>
                <div style="position: relative; overflow: hidden; border-radius: 3px; background-color: rgba(128, 128, 128, 0.25); height: 4px; width: 100%;">
                    <div style="height: 100%; background-color: #1781e3; width: ${idealPct}%; transition: width 0.5s ease-in-out;"></div>
                </div>
            `;
            if (container.dataset.html !== html) {
                container.innerHTML = html;
                container.dataset.html = html;
            }
        });
    }

    setInterval(injectSwisscomBars, 1000);
})();
