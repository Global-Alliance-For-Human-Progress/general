// ==UserScript==
// @name         rexx Keep Session Alive
// @namespace    https://energie360.rexx-systems.com/
// @version      2026.12.07
// @description  Keeps the rexx portal session alive (periodic authenticated request plus simulated activity) so you are not logged out while the tab is open
// @match        https://energie360.rexx-systems.com/portal/*
// @run-at       document-idle
// @grant        none
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/rexx
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/rexx/rexx_keep_session_alive.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/rexx/rexx_keep_session_alive.user.js
// ==/UserScript==

(function () {
  'use strict';

  const PING_URL = '/portal/rx/?targetRealm=portal&menu=1&script=my_workday/my_workday.php';
  const INTERVAL_MS = 4 * 60 * 1000; // well below typical 15-30 min idle timeouts
  const TAG = '[rexx keep-alive]';

  // Simulate user activity so client-side idle timers reset.
  function simulateActivity() {
    ['mousemove', 'keydown'].forEach((type) => {
      try {
        const ev = type === 'mousemove'
          ? new MouseEvent(type, { bubbles: true, clientX: 1, clientY: 1 })
          : new KeyboardEvent(type, { bubbles: true, key: 'Shift' });
        document.dispatchEvent(ev);
      } catch (e) { /* ignore */ }
    });
  }

  // Authenticated request that refreshes the server-side session.
  async function ping() {
    simulateActivity();
    try {
      const res = await fetch(PING_URL, { credentials: 'same-origin', cache: 'no-store' });
      const text = await res.text();
      const loggedOut = /type=["']password["']/i.test(text) || /[?&]login/i.test(res.url);
      if (loggedOut) {
        console.warn(TAG, 'session already expired, a login is required');
      } else {
        console.debug(TAG, 'session refreshed', new Date().toLocaleTimeString());
      }
    } catch (e) {
      console.warn(TAG, 'ping failed', e);
    }
  }

  // Worker timer: not throttled in background tabs like setInterval is.
  function schedule() {
    try {
      const src = 'setInterval(function(){postMessage(1)},' + INTERVAL_MS + ')';
      const worker = new Worker(URL.createObjectURL(new Blob([src], { type: 'text/javascript' })));
      worker.onmessage = ping;
    } catch (e) {
      setInterval(ping, INTERVAL_MS);
    }
  }

  schedule();

  // Refresh right away when you return to the tab after a long absence.
  document.addEventListener('visibilitychange', () => {
    if (!document.hidden) ping();
  });
})();
