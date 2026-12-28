/* Dukkan — barcode labels (Products/Labels). Everything on a label is measured in millimetres and multiplied by
   the CSS variable --mm, so the large preview, the small sheets and the printed page are the same drawing. */
(function ($) {
  'use strict';

  var MOST = 1000;               // labels in one print
  var THINNEST = 0.25;           // mm; thinner bars may not scan (GS1's smallest for labels printed on demand)
  var THICKEST = 0.375;

  /* Sheets: left/top = the first sticker's corner, dx/dy = from one sticker to the next. pad = kept empty around the
     label; more on sheets without margins, because printers can't reach the edge of the paper. */
  var SIZES = {
    a21: { w: 63.5, h: 38.1, cols: 3, rows: 7, left: 7.2, top: 15.15, dx: 66.04, dy: 38.1, pad: 2 },
    a24: { w: 70, h: 37, cols: 3, rows: 8, left: 0, top: 0.5, dx: 70, dy: 37, pad: 4.5 },
    a40: { w: 52.5, h: 29.7, cols: 4, rows: 10, left: 0, top: 0, dx: 52.5, dy: 29.7, pad: 4.5 },
    a65: { w: 38.1, h: 21.17, cols: 5, rows: 13, left: 4.67, top: 10.9, dx: 40.64, dy: 21.17, pad: 1.3 },
    r60: { w: 60, h: 40, pad: 1.5 },
    r50: { w: 50, h: 30, pad: 1.5 },
    r5025: { w: 50, h: 25, pad: 1.2 },
    r40: { w: 40, h: 30, pad: 1.5 }
  };

  function esc(s) { return $('<div>').text(s == null ? '' : s).html(); }
  function mm(n) { return 'calc(var(--mm)*' + (+n.toFixed(3)) + ')'; }
  function r(n) { return +n.toFixed(3); }
  function between(low, n, high) { return Math.max(low, Math.min(n, high)); }
  function round2(n) { return Math.floor(n * 100 + 1e-6) / 100; }

  /* ---------- the bars ---------- */

  function measure(symbol) {
    var bars = 0, quiet = symbol.Type === 'EAN13' ? [11, 7] : symbol.Type === 'EAN8' ? [7, 7] : [10, 10];
    for (var i = 0; i < symbol.Widths.length; i++) bars += +symbol.Widths[i];
    return { quiet: quiet, bars: bars, total: quiet[0] + bars + quiet[1] };
  }

  // The width of the thinnest bar in mm, or 0 when the code doesn't fit. Label printers have 8 dots in a mm:
  // a bar must be a whole number of dots, or the bars come out uneven.
  function thinnest(symbol, width, roll) {
    var bar = width / measure(symbol).total;
    bar = Math.min(roll ? Math.floor(bar * 8 + 1e-6) / 8 : round2(bar), THICKEST);
    return bar >= THINNEST ? bar : 0;
  }

  /* The drawing starts at the label's own edge and is one inch wide (the bars hang out of it), because a browser moves
     a drawing to the nearest 1/96 inch: like this it doesn't move, and the bars stay on the dots of a label printer. */
  function bars(symbol, bar, height, size) {
    var left = Math.round((size.w - measure(symbol).total * bar) / 2 * 8) / 8;
    return '<svg class="bl-bars" dir="ltr" role="img" aria-label="' + esc(symbol.Text) + '" viewBox="0 0 25.4 25.4" style="left:' + mm(-size.pad) + ';width:' + mm(25.4) + ';height:' + mm(25.4) + '">' +
      '<g transform="translate(' + left + ' 0) scale(' + bar + ')">' + drawing(symbol, bar, height) + '</g></svg>';
  }

  // The bars with the code under them; one unit is the thinnest bar
  function drawing(symbol, bar, height) {
    var size = measure(symbol), high = height / bar, ean = symbol.Type !== 'CODE128', text = symbol.Text;
    var font = Math.min(2.7 / bar, ean ? 9.6 : size.total * 0.95 / (0.61 * text.length));
    var bottom = high - font * 0.95, x = size.quiet[0], path = '', places = [];
    var middle = size.quiet[0] + (size.bars - 5) / 2;

    for (var i = 0; i < symbol.Widths.length; i++) {
      var w = +symbol.Widths[i], at = x - size.quiet[0];
      if (i % 2 === 0) {
        // the EAN guard bars at both ends and in the middle reach down between the digits
        var guard = ean && (at < 3 || at >= size.bars - 3 || (x >= middle && x < middle + 5));
        path += 'M' + x + ' 0h' + w + 'v' + r(guard ? bottom + font * 0.5 : bottom) + 'h-' + w + 'z';
      }
      x += w;
    }

    if (ean) {
      var half = Math.floor(text.length / 2), first = text.length - 2 * half;
      if (first) places.push(size.quiet[0] - 5);
      for (var d = 0; d < 2 * half; d++) places.push(size.quiet[0] + 3 + 3.5 + d * 7 + (d >= half ? 5 : 0));
    }
    return '<path d="' + path + '" shape-rendering="crispEdges"/>' +
      '<text y="' + r(high - font * 0.08) + '" x="' + (ean ? places.join(' ') : size.total / 2) + '" text-anchor="middle" font-size="' + r(font) + '">' + esc(text) + '</text>';
  }

  /* ---------- the label ---------- */

  function price(value, height, width, arabic) {
    var parts = value.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).split('.');
    var font = Math.min(height * 1.05, width / (0.58 * parts[0].length + 0.62));
    return '<span class="bl-price" dir="ltr" style="font-size:' + mm(font) + ';height:' + mm(height) + '"><b>' + parts[0] + '</b><span><sup>' + parts[1] + '</sup><small>' + (arabic ? 'ج.م' : 'EGP') + '</small></span></span>';
  }

  // One or two lines, in the largest letters that fit
  function name(p, o, width, height, align) {
    var texts = o.lang === 'both' ? [['ar', p.NameAr], ['en', p.NameEn]] : [[o.lang, o.lang === 'ar' ? p.NameAr : p.NameEn]];
    var html = texts.map(function (t) {
      var room = height / texts.length, best = 0, lines = 1;
      for (var n = 1; n <= (texts.length === 1 ? 2 : 1); n++) {
        var font = Math.min(room / (n * 1.2), 5, width * (n === 1 ? 1 : 1.7) / (t[1].length * 0.56));
        if (font > best * 1.05) { best = font; lines = n; }
      }
      return '<span class="bl-name" lang="' + t[0] + '" dir="' + (t[0] === 'ar' ? 'rtl' : 'ltr') + '" style="font-size:' + mm(Math.max(best, 1.6)) + ';-webkit-line-clamp:' + lines + '">' + esc(t[1]) + '</span>';
    }).join('');
    return '<div class="bl-names" style="width:' + mm(width) + ';height:' + mm(height) + ';text-align:' + align + '">' + html + '</div>';
  }

  // The shop's signboard with its striped awning
  function awning(width, sign, cloth, shop) {
    var count = Math.round(width / 3.4 / 2) * 2 + 1, step = width / count, top = sign || 0.5, edge = 0.1, html = '';
    for (var i = 0; i < count; i++) {
      var x = edge + i * (width - 2 * edge) / count, s = (width - 2 * edge) / count, y = top + cloth * 0.4;
      html += '<path class="' + (i % 2 ? 'bl-light' : 'bl-dark') + '" d="M' + r(x) + ' ' + top + 'H' + r(x + s) + 'V' + r(y) + 'A' + r(s / 2) + ' ' + r(cloth * 0.55) + ' 0 0 1 ' + r(x) + ' ' + r(y) + 'Z"/>';
    }
    html += '<path class="bl-sign" d="M0 ' + top + 'V' + r(Math.min(top, 0.9)) + 'Q0 0 ' + r(Math.min(top, 0.9)) + ' 0H' + r(width - Math.min(top, 0.9)) + 'Q' + r(width) + ' 0 ' + r(width) + ' ' + r(Math.min(top, 0.9)) + 'V' + top + 'Z"/>';
    if (sign) html += '<text class="bl-shop" x="' + r(width / 2) + '" y="' + r(sign * 0.73) + '" text-anchor="middle" font-size="' + r(sign * 0.74) + '">' + esc(shop) + '</text>';
    return '<svg class="bl-awning" aria-hidden="true" viewBox="0 0 ' + r(width) + ' ' + r(top + cloth) + '" style="width:' + mm(width) + ';height:' + mm(top + cloth) + '">' + html + '</svg>';
  }

  function label(p, o) {
    var size = SIZES[o.size], w = size.w - 2 * size.pad, h = size.h - 2 * size.pad, bar = thinnest(p.Symbol, w, !size.cols);
    var rtl = o.lang === 'ar' || (o.lang === 'both' && T.rtl), start = rtl ? 'right' : 'left', shop = rtl ? T.shopAr : T.shopEn, html = '', left = h;
    function row(height, inside) { left -= height; return '<div class="bl-row" style="height:' + mm(height) + ';flex-direction:' + (rtl ? 'row-reverse' : 'row') + '">' + inside + '</div>'; }
    function gap(height) { left -= height; return '<div style="height:' + mm(height) + '"></div>'; }

    if (o.style === 'price') {
      var nameHigh = between(3.8, h * 0.21, 8), priceHigh = between(5.6, h * (o.name ? 0.33 : 0.42), o.name ? 13 : 16);
      if (o.name) {
        html += row(nameHigh, name(p, o, w, nameHigh, start)) + gap(0.5) + '<div class="bl-rule" style="height:' + mm(0.45) + '"></div>' + gap(0.6);
        left -= 0.45;
      }
      if (o.price || o.shop) html += row(priceHigh, (o.price ? price(p.Price, priceHigh, w * 0.66, rtl) : '') + (o.shop ? '<span class="bl-corner" style="font-size:' + mm(priceHigh * 0.36) + '">' + esc(shop) + '</span>' : '')) + gap(0.6);
    } else if (o.style === 'plain') {
      if (o.shop) html += '<div class="bl-top" style="height:' + mm(3) + ';font-size:' + mm(2.3) + '">' + esc(shop) + '</div>', left -= 3;
      var plainHigh = between(3.8, h * 0.22, 8), under = between(3.4, h * 0.17, 6);
      if (o.name) html += row(plainHigh, name(p, o, w, plainHigh, 'center')) + gap(0.6);
      if (o.price) left -= under + 0.4;
    } else {
      var small = h < 22, cloth = h < 18 ? 0 : small ? 1.7 : between(2, h * 0.085, 3), sign = o.shop && !small ? between(3.4, h * 0.145, 5.2) : 0;
      if (cloth) { html += awning(w, sign, cloth, shop); left -= (sign || 0.5) + cloth; }
      var headHigh = between(5, h * 0.27, 10), forPrice = !o.price ? 0 : o.name ? w * 0.4 : w;   // without a name the price stands in the middle
      html += gap(0.5);
      if (o.name || o.price) html += row(headHigh, (o.name ? name(p, o, w - forPrice - (forPrice ? 1 : 0), headHigh, start) : '') + (o.price ? '<span class="bl-tag" style="width:' + mm(forPrice) + ';justify-content:' + (!o.name ? 'center' : rtl ? 'flex-start' : 'flex-end') + '">' + price(p.Price, headHigh, forPrice, rtl) + '</span>' : '')) + gap(0.7);
    }

    html += '<div class="bl-code">' + (bar ? bars(p.Symbol, bar, left, size) : '') + '</div>';
    if (o.style === 'plain' && o.price) html += '<div class="bl-under" style="margin-top:' + mm(0.4) + ';height:' + mm(under) + '">' + price(p.Price, under, w, rtl) + '</div>';
    return '<div class="bl' + (o.ink === 'colour' ? ' is-colour' : '') + '" dir="ltr" style="width:' + mm(size.w) + ';height:' + mm(size.h) + ';padding:' + mm(size.pad) + '">' + html + '</div>';
  }

  var T;

  /* ---------- the page ---------- */

  window.VtsLabels = function (texts, first) {
    T = texts;
    T.rtl = document.documentElement.getAttribute('dir') === 'rtl';

    var products = [], lines = [], used = 0;   // lines: { p: product, n: labels }; used: stickers missing from the first sheet
    var options = { size: 'a21', style: 'awning', lang: T.rtl ? 'ar' : 'en', ink: 'black', name: true, price: true, shop: true, x: 0, y: 0 };
    try { $.extend(options, JSON.parse(localStorage.getItem('vts.labels'))); } catch (e) { }
    if (!SIZES[options.size]) options.size = 'a21';
    var paper = $('<div id="labelPaper" aria-hidden="true"></div>').appendTo('body');
    var pageRule = $('<style></style>').appendTo('body');   // after the app's own @page rules, so it wins

    function icon(n) { return '<i class="ph-duotone ph-' + n + '" aria-hidden="true"></i>'; }
    function text(key) { var args = arguments; return T[key].replace(/\{(\d)\}/g, function (all, i) { return args[+i + 1]; }); }
    function say(message) { $('#lbError').prop('hidden', !message).find('span').text(message || ''); }
    function size() { return SIZES[options.size]; }
    function fits(p) { return thinnest(p.Symbol, size().w - 2 * size().pad, !size().cols) > 0; }
    function printable() { return lines.filter(function (l) { return fits(l.p); }); }
    function total() { return printable().reduce(function (sum, l) { return sum + l.n; }, 0); }
    function find(id) { return lines.filter(function (l) { return l.p.Id === id; })[0]; }

    // ---------- choosing ----------

    function latin(s) { return s.replace(/[٠-٩]/g, function (c) { return c.charCodeAt(0) - 0x660; }).replace(/[۰-۹]/g, function (c) { return c.charCodeAt(0) - 0x6F0; }); }
    // some scanners send a 12-digit code with a zero in front, or the other way round
    function same(a, b) { a = a.toLowerCase(); b = b.toLowerCase(); return a === b || (/^\d{12}$/.test(a) && '0' + a === b) || (/^\d{12}$/.test(b) && '0' + b === a); }
    function byCode(code) { return products.filter(function (p) { return p.Barcode && same(p.Barcode, code); })[0]; }

    function add(p, keep) {
      var line = find(p.Id);
      if (!p.Symbol) return;
      if (!line) lines.unshift({ p: p, n: 1 }); else if (!keep) line.n = Math.min(line.n + 1, MOST);
      say('');
    }

    function search() {
      var q = $.trim($('#lbSearch').val()).toLowerCase(), code = latin(q), list = $('#lbFound');
      if (!q) { list.prop('hidden', true).empty(); return []; }
      var found = products.filter(function (p) {
        return p.NameEn.toLowerCase().indexOf(q) >= 0 || p.NameAr.toLowerCase().indexOf(q) >= 0 || (p.Barcode && p.Barcode.toLowerCase().indexOf(code) >= 0);
      });
      list.prop('hidden', false).html(found.slice(0, 8).map(function (p) {
        return '<li' + (p.Symbol ? '' : ' class="lb-off"') + '><button type="button" data-add="' + p.Id + '"' + (p.Symbol ? '' : ' disabled') + '><span>' + esc(T.rtl ? p.NameAr : p.NameEn) + '</span><span class="ac-meta">' + esc(p.Barcode || T.without) + '</span></button></li>';
      }).join('') || '<li class="lb-off">' + esc(T.noMatch) + '</li>');
      return found;
    }

    function done() { $('#lbSearch').val('').trigger('focus'); search(); draw(); }

    VtsScanner(function (code) {
      var p = byCode(code);
      if (p) add(p);
      done();
      if (!p) say(text('noCode', code));
    }, $('#lbSearch')[0]);

    $('#lbSearch').on('input', search).on('keydown', function (e) {
      if (e.key === 'Escape') { $(this).val(''); search(); }
      if (e.key !== 'Enter') return;
      e.preventDefault();
      var typed = latin($.trim($(this).val())), found = search().filter(function (p) { return p.Symbol; }), p = byCode(typed) || found[0];
      if (p && typed) { add(p); done(); }
    });
    $('#lbFound').on('click', '[data-add]', function () {
      var id = $(this).data('add');
      add(products.filter(function (p) { return p.Id === id; })[0]);
      done();
    });
    $('#lbCategory').on('change', function () {
      var id = this.value;
      products.filter(function (p) { return p.CategoryId === id; }).reverse().forEach(function (p) { add(p, true); });
      this.value = '';
      draw();
    });

    $('#lbLines').on('click', '[data-step]', function () {
      var line = find($(this).closest('li').data('id'));
      line.n = between(1, line.n + $(this).data('step'), MOST);
      draw();
    }).on('change', 'input', function () {
      find($(this).closest('li').data('id')).n = between(1, parseInt(latin(this.value), 10) || 1, MOST);
      draw();
    }).on('click', '[data-remove]', function () {
      var id = $(this).closest('li').data('id');
      lines = lines.filter(function (l) { return l.p.Id !== id; });
      draw();
    });
    $('#lbStock').on('click', function () { lines.forEach(function (l) { if (l.p.Stock > 0) l.n = Math.min(l.p.Stock, MOST); }); draw(); });
    $('#lbClear').on('click', function () { lines = []; say(''); draw(); });

    $('#lbGive').on('click', function () {
      VtsDialog.confirm({ icon: 'question', title: T.giveTitle, text: T.giveText, confirmButtonText: T.giveYes, cancelButtonText: T.cancel })
        .then(function (answer) { if (answer.isConfirmed) giveCodes(); });
    });

    function giveCodes() {
      var button = $('#lbGive').prop('disabled', true);
      $.post('/Products/GiveStoreCodes', { __RequestVerificationToken: $('input[name="__RequestVerificationToken"]').val() }).done(function (reply) {
        if (reply.success) { Swal.fire({ title: reply.message, icon: 'success', timer: 1800, showConfirmButton: false }); load(); }
        else VtsDialog.error(reply.message);
      }).fail(function () { say(T.loadFailed); }).always(function () { button.prop('disabled', false); });
    }

    // ---------- options ----------

    $('[data-opt]').on('click', '.btn', function () { options[$(this).parent().data('opt')] = $(this).data('v'); draw(); });
    $('[data-check]').on('change', function () { options[$(this).data('check')] = this.checked; draw(); });
    $('#lbSize').on('change', function () { options.size = this.value; used = 0; draw(); });
    $('[data-nudge]').on('change', function () { options[$(this).data('nudge')] = between(-10, parseFloat(this.value) || 0, 10); draw(); });
    $('#lbStart').on('change', function () { used = between(1, parseInt(this.value, 10) || 1, size().cols * size().rows) - 1; draw(); });
    $('#lbPages').on('click', '[data-start]', function () { used = $(this).data('start'); draw(); });

    // ---------- drawing ----------

    // Pages of stickers: a product, or null for one that is already gone
    function pages() {
      var all = [], onPage = size().cols ? size().cols * size().rows : 1, result = [];
      for (var i = 0; size().cols && i < used; i++) all.push(null);
      printable().forEach(function (l) { for (var n = 0; n < l.n; n++) all.push(l.p); });
      for (var from = 0; from < all.length; from += onPage) result.push(all.slice(from, from + onPage));
      return result;
    }

    function place(i) { var s = size(); return s.cols ? { x: s.left + (i % s.cols) * s.dx, y: s.top + Math.floor(i / s.cols) * s.dy } : { x: 0, y: 0 }; }

    function drawLines() {
      $('#lbLines').html(lines.map(function (l) {
        var ok = fits(l.p);
        return '<li data-id="' + l.p.Id + '"' + (ok ? '' : ' class="is-bad"') + '><div class="lb-what"><strong>' + esc(T.rtl ? l.p.NameAr : l.p.NameEn) + '</strong><small><span class="num">' + esc(l.p.Barcode) + '</span> <span>' + l.p.Stock + ' ' + esc(T.stock) + '</span></small></div>' +
          '<div class="lb-step"><button type="button" class="btn btn-light btn-icon btn-sm" data-step="-1" aria-label="' + esc(T.dec) + '">' + icon('minus') + '</button>' +
          '<input class="form-control form-control-sm" inputmode="numeric" value="' + l.n + '" aria-label="' + esc(T.qty) + '">' +
          '<button type="button" class="btn btn-light btn-icon btn-sm" data-step="1" aria-label="' + esc(T.inc) + '">' + icon('plus') + '</button>' +
          '<button type="button" class="btn btn-ghost btn-icon btn-sm act-danger" data-remove aria-label="' + esc(T.remove) + '" title="' + esc(T.remove) + '">' + icon('x') + '</button></div>' +
          (ok ? '' : '<p>' + icon('warning') + esc(T.tooLong) + '</p>') + '</li>';
      }).join('') || $('#lbEmpty').html());
      $('#lbTools').prop('hidden', !lines.length);
      $('#lbCount').text(text('chosen', lines.length));
    }

    function drawRail() {
      var s = size(), chosen = printable().slice(0, 20), sample = products.filter(function (p) { return p.Symbol && fits(p); }).slice(0, 1);
      $('#lbRail').css('--mm', r(Math.min(330 / s.w, 216 / s.h)) + 'px').toggleClass('is-sample', !chosen.length)
        .html((chosen.length ? chosen.map(function (l) { return l.p; }) : sample).map(function (p) { return label(p, options); }).join(''));
    }

    function drawSheets() {
      var s = size(), all = s.cols ? pages() : [], show = all.slice(0, 4);
      $('#lbSheets').prop('hidden', !all.length || !total());
      $('#lbStart').val(used + 1).attr('max', s.cols * s.rows);
      $('#lbPages').html(show.map(function (page, number) {
        var html = '';
        for (var i = 0; i < s.cols * s.rows; i++) {
          var at = place(i), box = 'left:' + mm(at.x) + ';top:' + mm(at.y) + ';width:' + mm(s.w) + ';height:' + mm(s.h);
          var p = page[i], inside = p ? label(p, options) : '';
          html += number === 0
            ? '<button type="button" class="lb-cell' + (i < used ? ' is-used' : '') + '" style="' + box + '" data-start="' + i + '" aria-label="' + esc(text('useFrom', i + 1)) + '">' + inside + '</button>'
            : '<div class="lb-cell" style="' + box + '">' + inside + '</div>';
        }
        return '<figure><div class="lb-page" dir="ltr">' + html + '</div><figcaption>' + esc(text('sheet', number + 1, all.length)) + '</figcaption></figure>';
      }).join('') + (all.length > show.length ? '<p class="lb-more">' + esc(text('moreSheets', all.length - show.length)) + '</p>' : ''));
    }

    function draw() {
      var count = total();
      try { localStorage.setItem('vts.labels', JSON.stringify(options)); } catch (e) { }
      $('#lbSize').val(options.size);
      $('[data-opt]').each(function () {
        var chosen = options[$(this).data('opt')];
        $(this).find('.btn').each(function () { var on = $(this).data('v') === chosen; $(this).toggleClass('active', on).attr('aria-pressed', on); });
      });
      $('[data-check]').each(function () { this.checked = options[$(this).data('check')]; });
      $('[data-nudge]').each(function () { this.value = options[$(this).data('nudge')]; });

      drawLines();
      drawRail();
      if (count <= MOST) drawSheets();
      $('#lbPrint').prop('disabled', !count || count > MOST).find('span').text(count ? text('print', count) : T.printNone);
      if (count > MOST) say(text('tooMany', MOST)); else if ($('#lbError span').text() === text('tooMany', MOST)) say('');
      pageRule.text('@page { size: ' + (size().cols ? '210mm 297mm' : size().w + 'mm ' + size().h + 'mm') + '; margin: 0; }');
    }

    // ---------- printing ----------

    // Also for the browser's own print command
    window.addEventListener('beforeprint', function () {
      var s = size(), count = total();
      if (!count || count > MOST) { paper.empty(); return; }
      paper.html(pages().map(function (page) {
        return '<div class="lb-print" dir="ltr" style="width:' + (s.cols ? 210 : s.w) + 'mm;height:' + (s.cols ? 297 : s.h) + 'mm">' + page.map(function (p, i) {
          var at = place(i);
          return p ? '<div style="position:absolute;left:' + r(at.x + options.x) + 'mm;top:' + r(at.y + options.y) + 'mm">' + label(p, options) + '</div>' : '';
        }).join('') + '</div>';
      }).join(''));
      $.post('/Products/LabelsPrinted', { labels: count, products: printable().length, __RequestVerificationToken: $('input[name="__RequestVerificationToken"]').val() });
    });
    window.addEventListener('afterprint', function () { paper.empty(); });

    $('#lbPrint').on('click', function () {
      (document.fonts ? document.fonts.ready : Promise.resolve()).then(function () { window.print(); });
    });

    // ---------- data ----------

    function load() {
      $.getJSON('/Products/LabelProducts').done(function (list) {
        products = list;
        lines = lines.map(function (l) { return { p: products.filter(function (p) { return p.Id === l.p.Id; })[0], n: l.n }; }).filter(function (l) { return l.p && l.p.Symbol; });
        var without = products.filter(function (p) { return !p.Symbol; }).length;
        $('#lbMissing').prop('hidden', !without).find('span').first().text(text('missing', without));
        if (first) { products.filter(function (p) { return p.Id === first; }).forEach(function (p) { add(p); }); first = null; }
        search();
        draw();
      }).fail(function () { say(T.loadFailed); });
    }
    load();
  };
})(jQuery);
