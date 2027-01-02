// (the page does the work: Assets/WebGLTemplates/StolenStar/index.html)
mergeInto(LibraryManager.library, {
  StolenStarMouseWant: function (hold, hint) { window.page.wantMouse(!!hold, UTF8ToString(hint)); },
  StolenStarTouch: function () { return window.page.touch() ? 1 : 0; },
  StolenStarMouseHeld: function () { return document.pointerLockElement ? 1 : 0; },
  StolenStarMouseLost: function () { return window.page.mouseLost() ? 1 : 0; },
  StolenStarCanFullscreen: function () { return document.fullscreenEnabled ? 1 : 0; },
  StolenStarIsFullscreen: function () { return window.page.isFullscreen() ? 1 : 0; },
  StolenStarFullscreen: function (on) { window.page.setFullscreen(!!on); }
});
