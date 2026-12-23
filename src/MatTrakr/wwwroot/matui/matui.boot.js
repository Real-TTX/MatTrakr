/* MatUi boot 0.20.0: include it in <head> as a plain (blocking) script, before the stylesheet is painted.
   It applies the saved theme ("system" = no attribute), the saved colour scheme, the saved accent preset and the folded menu, so the page does not flash in the wrong colours or widths.
   A server-side preference (the user's account) can write data-theme / data-scheme / data-accent on <html> itself; this only fills in what is missing. */
(function () {
  try {
    var root = document.documentElement;
    var theme = localStorage.getItem('mat-theme');
    if (!root.hasAttribute('data-theme') && (theme === 'light' || theme === 'dark')) { root.setAttribute('data-theme', theme); }
    var scheme = localStorage.getItem('mat-scheme');
    if (!root.hasAttribute('data-scheme') && (scheme === 'paper' || scheme === 'contrast' || scheme === 'oled')) { root.setAttribute('data-scheme', scheme); }
    // the menu as the user left it in this app (SHELL-22): folded to its icons or open; without a choice the page says it
    var nav = localStorage.getItem('mat-nav:' + (root.getAttribute('data-app') || ''));
    if (nav === 'rail') { root.setAttribute('data-nav', 'rail'); } else if (nav === 'open') { root.removeAttribute('data-nav'); }
    var accent = localStorage.getItem('mat-accent');
    if (!root.hasAttribute('data-accent') && accent) { root.setAttribute('data-accent', accent); }
  } catch (e) { /* storage blocked: the system theme stays */ }
})();
