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
