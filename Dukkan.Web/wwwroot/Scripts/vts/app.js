/* Dukkan — shell behaviour (jQuery, Bootstrap 4.6, SweetAlert2). Small on purpose. */
(function ($) {
  'use strict';
  var root = document.documentElement;
  var isRtl = root.getAttribute('dir') === 'rtl';
  var mqTablet = window.matchMedia('(max-width: 1023.98px)');

  /* Sidebar: collapse on desktop, slide-over on tablet/phone. State kept per browser. */
  try { if (localStorage.getItem('vts.sidebar') === 'collapsed') document.body.classList.add('sidebar-collapsed'); } catch (e) {}
  $(document).on('click', '[data-toggle="sidebar"]', function () {
    if (mqTablet.matches) { document.body.classList.toggle('sidebar-open'); return; }
    var c = document.body.classList.toggle('sidebar-collapsed');
    try { localStorage.setItem('vts.sidebar', c ? 'collapsed' : 'open'); } catch (e) {}
  });
  $(document).on('click', '.sidebar-backdrop', function () { document.body.classList.remove('sidebar-open'); });

  /* Toggle chips (single-select inside a .chips[data-single]) */
  $(document).on('click', '.chips[data-single] .chip', function () {
    $(this).closest('.chips').find('.chip').removeClass('active').attr('aria-pressed', 'false');
    $(this).addClass('active').attr('aria-pressed', 'true');
  });
  $(document).on('click', '.seg .btn', function () { $(this).addClass('active').siblings().removeClass('active'); });

  /* POS keys and full screen live in Views/Pos/Index.cshtml (they need the cart state). */

  /* Flash messages: dismissible via Bootstrap .alert .close — auto-hide success after 6s */
  setTimeout(function () { $('.flash-stack .alert-success').fadeOut(300); }, 6000);

  /* Barcode scanner. To the computer it is a keyboard that types the code much faster than a person and presses
     Enter (or Tab), so it needs no driver. A scan is noticed wherever the cursor is: the box it was typed into gets
     its old text back, and onScan(code) is called. Letters and digits typed outside any box go to `home`, if given. */
  window.VtsScanner = function (onScan, home) {
    var LONGEST_GAP = 100, AVERAGE_GAP = 50;   // milliseconds between two keys
    var code = '', first = 0, last = 0, box = null, before = '';

    // The character on the key. With an Arabic keyboard layout a scanned "A" arrives as "ش", so letters and digits are read from the key itself.
    function character(e) {
      var key = e.key || '', signs = { Minus: '-', Period: '.', Slash: '/' };
      if (/^[A-Za-z0-9]$/.test(key)) return key;
      if (/^Key[A-Z]$/.test(e.code)) return e.code.charAt(3);
      if (/^(Digit|Numpad)[0-9]$/.test(e.code) && !e.shiftKey) return e.code.slice(-1);
      if (/^[ -~]$/.test(key)) return key;
      return signs[e.code] || '';
    }

    document.addEventListener('keydown', function (e) {
      if (e.key === 'Shift' || e.key === 'CapsLock') return;
      var now = e.timeStamp;

      if (e.key === 'Enter' || e.key === 'Tab') {
        var scanned = code;
        code = '';
        if (scanned.length < 4 || now - last > LONGEST_GAP || (last - first) / (scanned.length - 1) > AVERAGE_GAP) return;
        e.preventDefault();
        e.stopImmediatePropagation();
        if (box) { box.value = before; box.dispatchEvent(new Event('input', { bubbles: true })); }
        onScan(scanned.trim());
        return;
      }

      var c = e.ctrlKey || e.altKey || e.metaKey || e.repeat ? '' : character(e);   // a key held down repeats fast too
      if (!c) { code = ''; return; }
      if (!code || now - last > LONGEST_GAP) {
        code = ''; first = now;
        box = $(e.target).is('input:not([type=checkbox], [type=radio], [type=button], [type=submit]), textarea') ? e.target : null;
        if (!box && home && /[A-Za-z0-9]/.test(c) && !$(e.target).is('select')) { home.focus(); box = home; }
        before = box ? box.value : '';
      }
      code += c;
      last = now;
    }, true);
  };

  /* A box marked data-scan gets what is scanned anywhere on its page. The scanner's Enter never sends the form. */
  $('[data-scan]').first().each(function () {
    var box = this;
    window.VtsScanner(function (code) { $(box).val(code).trigger('input').focus(); });
    $(box).on('keydown', function (e) { if (e.key === 'Enter') e.preventDefault(); });
  });

  /* SweetAlert2 themed helpers — use these instead of raw Swal.fire */
  window.VtsDialog = {
    confirm: function (opts) {
      return Swal.fire($.extend({
        icon: 'warning', showCancelButton: true, reverseButtons: !isRtl, focusCancel: true,
        customClass: { popup: opts && opts.danger ? 'swal-danger' : '' },
        buttonsStyling: true
      }, opts));
    },
    error: function (title, text) {
      return Swal.fire({ icon: 'error', title: title, text: text, customClass: { popup: 'swal-danger' } });
    }
  };
  /* Usage:
     VtsDialog.confirm({ danger: true, title: 'Delete product?', text: 'This cannot be undone.',
                         confirmButtonText: 'Delete', cancelButtonText: 'Cancel' })
       .then(function (r) { if (r.isConfirmed) form.submit(); });                     */
})(jQuery);
