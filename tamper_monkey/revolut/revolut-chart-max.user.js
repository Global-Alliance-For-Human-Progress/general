// ==UserScript==
// @name         Revolut Chart Max Value
// @namespace    https://app.revolut.com/
// @version      2027.01.02.1
// @description  Marks the highest point of the Revolut analytics line charts (e.g. Total wealth) and shows its exact amount, read from the chart's own hover tooltip (estimate from the y axis labels as fallback)
// @match        https://app.revolut.com/*
// @run-at       document-idle
// @grant        none
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/revolut
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/revolut/revolut-chart-max.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/revolut/revolut-chart-max.user.js
// ==/UserScript==

(function () {
  'use strict';

  const SVG_NS = 'http://www.w3.org/2000/svg';
  const MARK_ID = 'tm-revolut-max-marker';
  const COLOR = '#ff9f0a';
  const AMOUNT_RE = /(?:[A-Z]{3}|[\u20ac$\u00a3])[\s\u00a0]*[-\u2212]?\d[\d',.\u2019]*/;
  const state = new WeakMap(); // svg -> { key, exact, probing, tried }

  // "CHF 4.50K" -> { prefix: 'CHF', value: 4500 }; "CHF 55.91" -> { prefix: 'CHF', value: 55.91 }
  function parseAmount(text) {
    const t = text.replace(/\u00a0/g, ' ').trim();
    const m = t.match(/^(.*?)(-|\u2212)?\s*([\d][\d'\u2019,. ]*)\s*([KMB])?\s*(.*)$/i);
    if (!m) return null;
    let num = parseFloat(m[3].replace(/['\u2019, ]/g, ''));
    if (Number.isNaN(num)) return null;
    const mult = { K: 1e3, M: 1e6, B: 1e9 }[(m[4] || '').toUpperCase()] || 1;
    num *= mult;
    if (m[2]) num = -num;
    return { prefix: m[1].trim() || m[5].trim(), value: num };
  }

  // Anchor points of a recharts bezier path: M x,y then C c1x,c1y,c2x,c2y,x,y ...
  function pathPoints(d) {
    const pts = [];
    d.split(/(?=[MCL])/).forEach((seg) => {
      const nums = (seg.slice(1).match(/-?\d*\.?\d+(?:e-?\d+)?/gi) || []).map(Number);
      if (nums.length >= 2) pts.push({ x: nums[nums.length - 2], y: nums[nums.length - 1] });
    });
    return pts;
  }

  // Linear pixel -> amount mapping from the y axis labels (labels are rounded, so only an estimate)
  function yScale(svg) {
    const ticks = [];
    svg.querySelectorAll('.recharts-yAxis-tick-labels text').forEach((t) => {
      const y = parseFloat(t.getAttribute('y'));
      const a = parseAmount(t.textContent);
      if (!Number.isNaN(y) && a) ticks.push({ y, value: a.value, prefix: a.prefix });
    });
    if (ticks.length < 2) return null;
    ticks.sort((a, b) => a.y - b.y);
    const top = ticks[0];
    const bottom = ticks[ticks.length - 1];
    if (top.y === bottom.y || top.value === bottom.value) return null;
    const perPx = (top.value - bottom.value) / (bottom.y - top.y);
    return { prefix: top.prefix, at: (y) => bottom.value + (bottom.y - y) * perPx };
  }

  function format(prefix, v) {
    const n = Math.abs(v) >= 1000 ? Math.round(v) : Math.round(v * 100) / 100;
    return (prefix ? prefix + '\u00a0' : '') + n.toLocaleString('de-CH');
  }

  function el(name, attrs) {
    const e = document.createElementNS(SVG_NS, name);
    Object.keys(attrs).forEach((k) => e.setAttribute(k, attrs[k]));
    return e;
  }

  // ---- exact value: hover the max point programmatically and read the chart's own tooltip ----

  function injectStyle() {
    if (document.getElementById('tm-revolut-max-style')) return;
    const st = document.createElement('style');
    st.id = 'tm-revolut-max-style';
    st.textContent = '.tm-revolut-probing .recharts-tooltip-wrapper, .tm-revolut-probing .recharts-tooltip-cursor { visibility: hidden !important; }';
    document.head.appendChild(st);
  }

  function findTooltipText(svg) {
    const scopes = [svg.closest('.recharts-wrapper') || svg.parentElement, document];
    for (const scope of scopes) {
      if (!scope) continue;
      const nodes = scope.querySelectorAll('.recharts-tooltip-wrapper, [role="tooltip"], [class*="ooltip"]');
      for (const n of nodes) {
        const t = (n.textContent || '').replace(/\u00a0/g, ' ').trim();
        if (AMOUNT_RE.test(t)) return t;
      }
    }
    return null;
  }

  function fire(svg, type, x, y, extra) {
    svg.dispatchEvent(new MouseEvent(type, Object.assign({ bubbles: true, cancelable: true, view: window, clientX: x, clientY: y }, extra || {})));
  }

  function probe(svg, best, estimate, key) {
    const st = state.get(svg);
    if (!st || st.key !== key || st.probing || st.tried || st.exact) return;
    if (svg.matches(':hover')) { // do not fight the real mouse, try again shortly
      setTimeout(() => probe(svg, best, estimate, key), 1500);
      return;
    }
    st.probing = true;
    injectStyle();
    const rect = svg.getBoundingClientRect();
    const vb = svg.viewBox.baseVal;
    const x = rect.left + best.x * (rect.width / (vb && vb.width ? vb.width : rect.width));
    const y = rect.top + best.y * (rect.height / (vb && vb.height ? vb.height : rect.height));
    document.documentElement.classList.add('tm-revolut-probing');
    fire(svg, 'mouseover', x, y);
    fire(svg, 'mousemove', x, y);

    let tries = 0;
    const finish = (text) => {
      fire(svg, 'mouseout', x, y, { relatedTarget: document.body });
      fire(svg, 'mouseleave', x, y, { bubbles: false });
      document.documentElement.classList.remove('tm-revolut-probing');
      st.probing = false;
      st.tried = true;
      if (!text) {
        console.warn('[revolut-chart-max] tooltip not found, showing the estimate');
        return;
      }
      const m = text.match(AMOUNT_RE);
      const a = m && parseAmount(m[0]);
      // sanity check against the axis based estimate (axis labels are rounded, so allow 10%)
      if (!a || Math.abs(a.value - estimate) > Math.abs(estimate) * 0.1 + 1) {
        console.warn('[revolut-chart-max] tooltip value rejected:', text, 'estimate', estimate);
        return;
      }
      if (st.key !== key) return;
      st.exact = { amount: m[0].replace(/\s+/g, ' '), date: text.slice(0, m.index).trim() };
      run(true);
    };
    const poll = () => {
      const text = findTooltipText(svg);
      if (text || ++tries > 12) return finish(text);
      setTimeout(poll, 60);
    };
    setTimeout(poll, 60);
  }

  // ---- marker ----

  function mark(svg, force) {
    const path = svg.querySelector('path.recharts-line-curve');
    const scale = yScale(svg);
    if (!path || !scale) return;
    const d = path.getAttribute('d') || '';
    const ticks = Array.from(svg.querySelectorAll('.recharts-yAxis-tick-labels text')).map((t) => t.textContent).join('|');
    const key = d + '#' + ticks;

    let st = state.get(svg);
    const old = svg.querySelector('#' + MARK_ID);
    if (st && st.key === key && old && !force) return;
    if (!st || st.key !== key) {
      st = { key, exact: null, probing: false, tried: false };
      state.set(svg, st);
    }
    if (old) old.remove();

    const pts = pathPoints(d);
    if (pts.length < 2) return;
    const best = pts.reduce((a, b) => (b.y < a.y ? b : a));
    const estimate = scale.at(best.y);
    const label = st.exact
      ? 'Max ' + st.exact.amount + (st.exact.date ? ' (' + st.exact.date + ')' : '')
      : 'Max \u2248 ' + format(scale.prefix, estimate);
    const width = svg.viewBox.baseVal && svg.viewBox.baseVal.width ? svg.viewBox.baseVal.width : 1000;
    const onRight = best.x > width / 2;

    const g = el('g', { id: MARK_ID, 'pointer-events': 'none' });
    g.appendChild(el('line', {
      x1: 12, x2: best.x, y1: best.y, y2: best.y,
      stroke: COLOR, 'stroke-width': 1, 'stroke-dasharray': '4 3', opacity: 0.8,
    }));
    g.appendChild(el('circle', { cx: best.x, cy: best.y, r: 4.5, fill: COLOR, stroke: '#fff', 'stroke-width': 1.5 }));
    const text = el('text', {
      x: onRight ? best.x - 10 : best.x + 10,
      y: best.y + 15,
      'text-anchor': onRight ? 'end' : 'start',
      fill: COLOR,
      stroke: 'var(--rui-color-background, #fff)',
      'stroke-width': 3,
      'paint-order': 'stroke',
      'font-size': 13,
      'font-weight': 600,
      'font-family': 'var(--rui-font-brand, sans-serif)',
    });
    text.textContent = label;
    g.appendChild(text);
    svg.appendChild(g);

    if (!st.exact && !st.tried) setTimeout(() => probe(svg, best, estimate, key), 400);
  }

  let timer = null;
  function run(force) {
    observer.disconnect();
    try {
      document.querySelectorAll('svg.recharts-surface').forEach((svg) => {
        if (svg.querySelector('path.recharts-line-curve')) mark(svg, force === true);
      });
    } finally {
      observer.takeRecords();
      observer.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['d'] });
    }
  }

  const observer = new MutationObserver(() => {
    clearTimeout(timer);
    timer = setTimeout(run, 300);
  });

  run();
})();
