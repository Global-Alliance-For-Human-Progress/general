// ==UserScript==
// @name         Revolut Chart Max Value
// @namespace    https://app.revolut.com/
// @version      2027.01.02
// @description  Marks the highest point of the Revolut analytics line charts (e.g. Total wealth) and shows its amount, calculated from the y axis labels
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

  function mark(svg) {
    const old = svg.querySelector('#' + MARK_ID);
    if (old) old.remove();

    const path = svg.querySelector('path.recharts-line-curve');
    const scale = yScale(svg);
    if (!path || !scale) return;
    const pts = pathPoints(path.getAttribute('d') || '');
    if (pts.length < 2) return;

    const best = pts.reduce((a, b) => (b.y < a.y ? b : a));
    const label = 'Max \u2248 ' + format(scale.prefix, scale.at(best.y));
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
  }

  let timer = null;
  function run() {
    observer.disconnect();
    try {
      document.querySelectorAll('svg.recharts-surface').forEach((svg) => {
        if (svg.querySelector('path.recharts-line-curve')) mark(svg);
      });
    } finally {
      observer.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['d'] });
    }
  }

  const observer = new MutationObserver(() => {
    clearTimeout(timer);
    timer = setTimeout(run, 300);
  });

  run();
})();
