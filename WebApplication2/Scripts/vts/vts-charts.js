/* Dukkan — Chart.js 3.9.1 theme. Reads colours from tokens.css so light/dark both work.
   Include after chart.min.js. Then build charts with VtsCharts.line / bar / doughnut.
   Charts are rebuilt with the new colours when the theme changes (the "vts:themechange" event). */
(function () {
  'use strict';
  function v(name) { return getComputedStyle(document.documentElement).getPropertyValue(name).trim(); }
  function palette() { return [1, 2, 3, 4, 5, 6, 7, 8].map(function (i) { return v('--chart-' + i); }); }
  var isRtl = document.documentElement.getAttribute('dir') === 'rtl';
  var locale = isRtl ? 'ar-EG' : 'en-EG';

  var egp = new Intl.NumberFormat(locale, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  function money(n) { return (isRtl ? '' : 'EGP ') + egp.format(n) + (isRtl ? ' ج.م' : ''); }
  function compact(n) { return new Intl.NumberFormat(locale, { notation: 'compact', maximumFractionDigits: 1 }).format(n); }

  Chart.defaults.font.family = '"IBM Plex Sans Arabic", "IBM Plex Sans", sans-serif';
  Chart.defaults.font.size = 12;
  Chart.defaults.maintainAspectRatio = false;
  Chart.defaults.locale = locale;
  Chart.defaults.plugins.legend.rtl = isRtl;
  Chart.defaults.plugins.legend.labels.usePointStyle = true;
  Chart.defaults.plugins.legend.labels.pointStyle = 'rectRounded';
  Chart.defaults.plugins.legend.labels.boxWidth = 10;
  Chart.defaults.plugins.legend.labels.padding = 16;
  var tt = Chart.defaults.plugins.tooltip;
  tt.rtl = isRtl;
  tt.titleFont = { family: '"IBM Plex Sans Arabic", sans-serif', weight: '600', size: 12 };
  tt.bodyFont = { family: '"IBM Plex Mono", monospace', size: 12 };
  tt.padding = 10; tt.cornerRadius = 6; tt.displayColors = true; tt.boxPadding = 4;
  tt.caretSize = 6;

  // Colours that depend on the theme
  function applyThemeDefaults() {
    var dark = document.documentElement.getAttribute('data-theme') === 'dark';
    Chart.defaults.color = v('--chart-axis');
    Chart.defaults.borderColor = v('--chart-grid');
    tt.backgroundColor = dark ? '#2F2A23' : '#1C1915';
    tt.borderColor = dark ? '#57503F' : 'transparent';
    tt.borderWidth = dark ? 1 : 0;
    tt.titleColor = '#FFC21A';
    tt.bodyColor = '#FFFDF8';
  }
  applyThemeDefaults();

  function axes(horizontal) {
    var valueAxis = { beginAtZero: true, grid: { color: v('--chart-grid'), drawBorder: false, borderDash: [3, 3] },
      ticks: { callback: function (n) { return compact(n); }, font: { family: '"IBM Plex Mono", monospace', size: 11 }, padding: 6 } };
    var catAxis = { grid: { display: false, drawBorder: false }, ticks: { maxRotation: 0, autoSkipPadding: 12, padding: 6 } };
    var x = horizontal ? valueAxis : catAxis, y = horizontal ? catAxis : valueAxis;
    if (isRtl) x.reverse = true; /* Arabic: time and values run right-to-left */
    return { x: x, y: y };
  }
  function moneyTooltip() { return { callbacks: { label: function (c) { return ' ' + (c.dataset.label ? c.dataset.label + ': ' : '') + money(c.parsed.y !== undefined && c.chart.config.options.indexAxis !== 'y' ? c.parsed.y : c.parsed.x); } } }; }

  // Every chart remembers how it was built, so it can be built again in the new theme
  var built = [];
  function make(el, build) {
    var chart = new Chart(el, build());
    built.push({ el: el, build: build, chart: chart });
    return chart;
  }

  document.addEventListener('vts:themechange', function () {
    applyThemeDefaults();
    built.forEach(function (b) { b.chart.destroy(); b.chart = new Chart(b.el, b.build()); });
  });

  window.VtsCharts = {
    money: money,
    token: v,
    line: function (el, labels, data, label) {
      return make(el, function () {
        var p = palette(), dark = document.documentElement.getAttribute('data-theme') === 'dark';
        var g = el.getContext('2d').createLinearGradient(0, 0, 0, el.clientHeight || 280);
        g.addColorStop(0, dark ? 'rgba(255,194,26,.22)' : 'rgba(255,194,26,.35)'); g.addColorStop(1, 'rgba(255,194,26,0)');
        return { type: 'line',
          data: { labels: labels, datasets: [{ label: label, data: data, borderColor: p[0], backgroundColor: g, fill: true,
            borderWidth: 2.5, tension: .35, pointRadius: 0, pointHoverRadius: 5, pointHoverBackgroundColor: p[1], pointHoverBorderColor: p[0], pointHoverBorderWidth: 2 }] },
          options: { interaction: { mode: 'index', intersect: false }, scales: axes(false), plugins: { legend: { display: false }, tooltip: moneyTooltip() } } };
      });
    },
    /* opts: horizontal, count (non-money tooltip), color(value, index, token) for custom bar colours */
    bar: function (el, labels, data, label, opts) {
      opts = opts || {};
      var horizontal = !!opts.horizontal;
      return make(el, function () {
        var p = palette();
        var colors = data.map(function (d, i) {
          var c = opts.color ? opts.color(d, i, v) : null;
          return c || (i === 0 ? p[1] : p[0]);
        });
        return { type: 'bar',
          data: { labels: labels, datasets: [{ label: label, data: data, backgroundColor: colors,
            hoverBackgroundColor: p[2], borderRadius: 4, borderSkipped: false, maxBarThickness: 28 }] },
          options: { indexAxis: horizontal ? 'y' : 'x', scales: axes(horizontal), plugins: { legend: { display: false }, tooltip: opts.count ? {} : moneyTooltip() } } };
      });
    },
    /* counts stacked by series: [{ Label, Data }] */
    stacked: function (el, labels, series) {
      return make(el, function () {
        var p = palette(), scales = axes(false);
        scales.x.stacked = true; scales.y.stacked = true;
        scales.y.ticks.precision = 0;
        return { type: 'bar',
          data: { labels: labels, datasets: series.map(function (s, i) { return { label: s.Label, data: s.Data, backgroundColor: p[i % p.length], maxBarThickness: 34 }; }) },
          options: { interaction: { mode: 'index', intersect: false }, scales: scales,
            plugins: { legend: { position: 'bottom' }, tooltip: { filter: function (c) { return c.parsed.y > 0; } } } } };
      });
    },
    doughnut: function (el, labels, data) {
      return make(el, function () {
        return { type: 'doughnut',
          data: { labels: labels, datasets: [{ data: data, backgroundColor: palette(), borderColor: v('--color-surface'), borderWidth: 3, hoverOffset: 6 }] },
          options: { cutout: '64%', plugins: { legend: { position: 'bottom' },
            tooltip: { callbacks: { label: function (c) { return ' ' + c.label + ': ' + money(c.parsed); } } } } } };
      });
    }
  };
})();
