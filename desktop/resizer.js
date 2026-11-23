// Top-edge resize for the borderless window.
//
// The host used to keep a few pixels of its own background above the WebView so
// Windows could hit-test a top resize border. That strip sat outside the page, so
// a modal dialog dimmed the document but left a bright line above it. The strip
// now lives inside the page: a drag on it is forwarded to the host, which hands the
// gesture back to Windows as a native top-border resize.
const strip = document.getElementById('resizeTop');
strip.addEventListener('pointerdown', event => {
  if (event.button !== 0) return;
  event.preventDefault();
  chrome.webview.postMessage({ action: 'resizeTop' });
});
