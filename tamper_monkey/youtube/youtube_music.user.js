// ==UserScript==
// @name         YouTube Music: Background Playback, Selectable Lyrics and Volume Memory
// @namespace    http://tampermonkey.net/
// @version      2026.12.05
// @description  Keeps YouTube Music playing in background tabs (keeps the tab awake, resumes after stalls, advances the queue, dismisses idle prompts), makes lyrics selectable and copyable, and remembers the volume across reloads
// @author       You
// @match        https://music.youtube.com/*
// @icon         https://www.google.com/s2/favicons?sz=64&domain=music.youtube.com
// @grant        GM_xmlhttpRequest
// @grant        GM_addStyle
// @grant        unsafeWindow
// @connect      localhost
// @connect      127.0.0.1
// @run-at       document-start
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/youtube
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/youtube/youtube_music.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/youtube/youtube_music.user.js
// ==/UserScript==

(function () {
    'use strict';

    // Logs go to the DevTools console (filter by "[YTM-fix]") and, if the listener
    // (ytm_log_listener.ps1) is running, to ytm-fix.log next to this script
    const DEBUG = false;
    const LOG_URL = 'http://localhost:8765/';
    const log = (...a) => {
        if (!DEBUG) return;
        console.log('[YTM-fix]', ...a);
        try {
            GM_xmlhttpRequest({
                method: 'POST',
                url: LOG_URL,
                data: a.map(x => typeof x === 'string' ? x : JSON.stringify(x)).join(' '),
                onerror: () => {},
            });
        } catch (e) {}
    };
    const vstate = v => v ? 't=' + v.currentTime.toFixed(1) + '/' + (v.duration || 0).toFixed(1) +
        ' paused=' + v.paused + ' ended=' + v.ended + ' ready=' + v.readyState + ' hidden=' + document.hidden : 'no video';

    // 1. Make the page believe it is always visible and focused
    try {
        Object.defineProperty(document, 'hidden', { get: () => false, configurable: true });
        Object.defineProperty(document, 'visibilityState', { get: () => 'visible', configurable: true });
        Object.defineProperty(document, 'webkitHidden', { get: () => false, configurable: true });
        Object.defineProperty(document, 'webkitVisibilityState', { get: () => 'visible', configurable: true });
        document.hasFocus = () => true;
    } catch (e) {}

    ['visibilitychange', 'webkitvisibilitychange', 'blur', 'pagehide'].forEach(type => {
        window.addEventListener(type, e => e.stopImmediatePropagation(), true);
        document.addEventListener(type, e => e.stopImmediatePropagation(), true);
    });

    // 2. Track user intent: once the user pauses, stay paused until they play or change track
    let userPaused = false;
    const PLAYPAUSE_SEL = '#play-pause-button, .play-pause-button';
    const NEXT_SEL = '.next-button, ytmusic-player-bar [aria-label="Next"], [aria-label="Next song"], tp-yt-paper-icon-button.next-button';

    const getVideo = () => document.querySelector('video');

    document.addEventListener('click', e => {
        const t = e.target;
        if (!t || !t.closest) return;
        if (t.closest(PLAYPAUSE_SEL)) {
            const v = getVideo();
            // Clicking while playing means the user pauses; clicking while paused means they resume
            userPaused = !!(v && !v.paused);
            log('user click play/pause, userPaused =', userPaused);
        } else if (t.closest(NEXT_SEL) || t.closest('.previous-button')) {
            userPaused = false;
        }
    }, true);
    document.addEventListener('keydown', e => {
        if ((e.key === ' ' || e.key === 'k') && !/INPUT|TEXTAREA/.test(e.target.tagName)) {
            const v = getVideo();
            userPaused = !!(v && !v.paused);
            log('user key play/pause, userPaused =', userPaused);
        }
    }, true);
    try {
        // Media keys / OS media controls go through the Media Session actions
        const ms = unsafeWindow.navigator.mediaSession;
        const origSet = ms.setActionHandler.bind(ms);
        ms.setActionHandler = (action, handler) => {
            if (handler && action === 'pause') {
                return origSet(action, (...args) => { userPaused = true; log('media key pause'); return handler(...args); });
            }
            if (handler && (action === 'play' || action === 'nexttrack' || action === 'previoustrack')) {
                return origSet(action, (...args) => { userPaused = false; return handler(...args); });
            }
            return origSet(action, handler);
        };
    } catch (e) {}

    // 3. Prevent the "Are you still listening?" idle timeout by faking user activity
    setInterval(() => { unsafeWindow._lact = Date.now(); }, 30000);

    function dismissPrompt() {
        const dialog = document.querySelector('ytmusic-you-there-renderer');
        if (!dialog) return false;
        const btn = dialog.querySelector('button, #button, paper-button, yt-button-renderer');
        if (btn && btn.offsetWidth > 0) {
            log('dismissing idle prompt');
            btn.click();
            return true;
        }
        return false;
    }

    // Keep the tab counted as "playing audio" between tracks. When a track ends the audio stops,
    // and a background tab that is silent for a while gets frozen by the browser (no timers, no
    // events) until the user visits it. A near-inaudible tone keeps it active.
    const KEEP_AWAKE_TONE = true;
    let toneCtx = null;
    function keepAwake() {
        if (!KEEP_AWAKE_TONE) return;
        try {
            if (!toneCtx) {
                const AC = window.AudioContext || window.webkitAudioContext;
                toneCtx = new AC();
                const osc = toneCtx.createOscillator();
                const gain = toneCtx.createGain();
                osc.frequency.value = 30;
                gain.gain.value = 0.002;
                osc.connect(gain);
                gain.connect(toneCtx.destination);
                osc.start();
                log('keep-awake tone started, state =', toneCtx.state);
            }
            if (toneCtx.state === 'suspended') toneCtx.resume();
        } catch (e) { log('keep-awake tone failed', String(e)); }
    }
    ['playing', 'click', 'keydown'].forEach(t => document.addEventListener(t, keepAwake, true));

    // 4. Resume when the player pauses or stops without the user asking for it
    let lastEndedSrc = null;

    // Background tabs that stop playing audio get their timers throttled to about once a minute,
    // which stalls both this script and YouTube Music's own next-track logic. MessageChannel
    // ticks are not throttled, so use them instead of setTimeout for the time-critical waits
    const sleep = ms => new Promise(resolve => {
        const end = performance.now() + ms;
        const ch = new MessageChannel();
        ch.port1.onmessage = () => {
            if (performance.now() >= end) { ch.port1.close(); resolve(); }
            else ch.port2.postMessage(0);
        };
        ch.port2.postMessage(0);
    });

    function resumeIfStalled(reason) {
        const video = getVideo();
        if (!video) return;
        if (dismissPrompt()) return;
        if (userPaused) return;

        if (video.ended) {
            // YouTube Music normally advances by itself; only step in if it did not
            const src = video.currentSrc || video.src;
            if (lastEndedSrc === src) return;
            lastEndedSrc = src;
            log('track ended, waiting for the player to advance');
            sleep(2000).then(() => {
                const v = getVideo();
                if (!v || userPaused || !v.ended) { log('player advanced on its own or user paused'); return; }
                const next = document.querySelector(NEXT_SEL);
                log('track ended and player did not advance, clicking next', !!next);
                if (next) next.click();
            });
            return;
        }

        if (video.paused) {
            log('paused without user intent (' + reason + '), playing');
            video.play().catch(() => {
                // Autoplay was refused: click the player bar button instead
                const pp = document.querySelector('#play-pause-button');
                if (pp && video.paused) pp.click();
            });
        }
    }

    // Media events do not bubble, but capture-phase listeners on document still see them,
    // and keep working if YouTube Music replaces the <video> element
    // Any pause that is not part of a track change or the track ending is the user's doing,
    // whichever control (player bar, video click, media key, other tab) triggered it
    let lastTrackChange = 0;
    ['ended', 'pause', 'stalled', 'waiting', 'suspend', 'emptied'].forEach(t => {
        document.addEventListener(t, e => {
            const v = e.target;
            if (!v || v.tagName !== 'VIDEO') return;
            log('video event:', t, vstate(v));
            if (t === 'ended' || t === 'emptied') lastTrackChange = Date.now();
            if (t === 'pause') {
                const nearEnd = v.duration && v.duration - v.currentTime < 1.5;
                const changing = Date.now() - lastTrackChange < 3000;
                if (!v.ended && !v.seeking && !nearEnd && !changing) {
                    userPaused = true;
                    log('pause treated as user pause');
                }
            }
            sleep(1000).then(() => resumeIfStalled(t));
        }, true);
    });
    document.addEventListener('playing', e => {
        if (e.target && e.target.tagName === 'VIDEO') userPaused = false;
    }, true);
    document.addEventListener('loadstart', e => {
        if (e.target && e.target.tagName === 'VIDEO') { lastEndedSrc = null; lastTrackChange = Date.now(); log('new track loading', vstate(e.target)); }
    }, true);

    // Backup loop in case an event is missed
    setInterval(() => resumeIfStalled('timer'), 3000);

    // Heartbeat so the log shows the tab was alive (and not frozen) between events
    setInterval(() => log('heartbeat', vstate(getVideo()), 'tone=' + (toneCtx ? toneCtx.state : 'none')), 15000);

    log('loaded');
})();

// Selectable lyrics
(function () {
    'use strict';

    const css = `
        ytmusic-description-shelf-renderer,
        ytmusic-description-shelf-renderer yt-formatted-string,
        ytmusic-description-shelf-renderer #description,
        ytmusic-description-shelf-renderer .description {
            -webkit-user-select: text !important;
            user-select: text !important;
            -webkit-touch-callout: default !important;
            cursor: text !important;
            pointer-events: auto !important;
        }
    `;

    if (typeof GM_addStyle === 'function') {
        GM_addStyle(css);
    } else {
        const style = document.createElement('style');
        style.textContent = css;
        (document.head || document.documentElement).appendChild(style);
    }

    // The player page swallows mouse/select events for its own handlers, so stop them
    // from reaching those handlers while inside the lyrics
    const stop = (e) => {
        if (e.target && e.target.closest && e.target.closest('ytmusic-description-shelf-renderer')) {
            e.stopPropagation();
        }
    };
    ['mousedown', 'selectstart', 'dragstart', 'contextmenu', 'copy'].forEach((type) => {
        document.addEventListener(type, stop, true);
    });
})();

// Remember volume across reloads (YouTube Music resets it on load; drive its real slider so its own state follows)
(function () {
    'use strict';

    const KEY = 'ytm-fix-volume';
    const DEBUG_VOLUME = false; // true: log volume restore to the console and the log listener
    const vlog = (...a) => {
        if (!DEBUG_VOLUME) return;
        const msg = a.map(x => typeof x === 'string' ? x : JSON.stringify(x)).join(' ');
        console.log('[YTM-fix][vol]', msg);
        try { GM_xmlhttpRequest({ method: 'POST', url: 'http://localhost:8765/', data: '[vol] ' + msg, onerror: () => {} }); } catch (e) {}
    };
    const snap = () => {
        const b = bar(), s = document.querySelector('input[aria-label="Volume"], #volume-slider'), v = document.querySelector('video');
        return { slider: sliderValue(), sliderAria: s && s.getAttribute('aria-valuenow'), sliderValueProp: s && s.value,
            video: v ? +(v.volume * 100).toFixed(1) : null, muted: v ? v.muted : null,
            bar: !!b, playerApi: !!(b && b.playerApi), apiVol: b && b.playerApi && b.playerApi.getVolume ? b.playerApi.getVolume() : null };
    };
    const read = () => { try { const n = parseFloat(localStorage.getItem(KEY)); return n >= 0 && n <= 100 ? n : null; } catch (e) { return null; } };
    const write = n => { try { localStorage.setItem(KEY, String(n)); } catch (e) { /* ignore */ } };
    const bar = () => document.querySelector('ytmusic-player-bar');
    const sliderValue = () => {
        const s = document.querySelector('input[aria-label="Volume"], #volume-slider');
        const n = s && parseFloat(s.getAttribute('aria-valuenow') ?? s.value);
        if (Number.isFinite(n)) return n;
        const v = document.querySelector('video');
        return v ? Math.round(v.volume * 100) : null; // slider not found: use the element itself
    };

    const saved = read();
    vlog('init saved =', saved, 'raw =', (() => { try { return localStorage.getItem(KEY); } catch (e) { return 'ERR ' + e; } })(), 'url =', location.href);
    let restored = saved === null; // nothing to restore: start saving right away

    function apply() {
        // Drive the real slider so YouTube Music's own state follows (video.volume alone gets overwritten)
        const s = document.querySelector('input[aria-label="Volume"]');
        if (s) {
            const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set;
            setter.call(s, String(saved));
            s.dispatchEvent(new Event('input', { bubbles: true }));
            s.dispatchEvent(new Event('change', { bubbles: true }));
            vlog('apply via slider input', saved, snap());
            return true;
        }
        const v = document.querySelector('video');
        if (v) { v.volume = saved / 100; vlog('apply via video.volume', saved, snap()); return true; }
        vlog('apply: nothing to apply to', snap());
        return false;
    }

    if (!restored) {
        const t0 = Date.now();
        const timer = setInterval(() => {
            const cur = sliderValue();
            vlog('tick', Date.now() - t0 + 'ms', snap());
            if (cur !== null && Math.abs(cur - saved) < 1) { vlog('restored OK'); restored = true; clearInterval(timer); return; }
            if (document.querySelector('video')) apply();
            if (Date.now() - t0 > 15000) { vlog('gave up after 15s', snap()); restored = true; clearInterval(timer); }
        }, 500);
    }

    // Save only user changes, never the reset that happens while restoring
    document.addEventListener('volumechange', () => {
        const cur = sliderValue();
        vlog('volumechange restored=' + restored, snap(), restored && cur !== null ? '-> saving ' + cur : '-> not saving');
        if (!restored) return;
        if (cur !== null) write(cur);
    }, true);
})();
