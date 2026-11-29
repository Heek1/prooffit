// Applies the visitor's chosen colour theme before the page is drawn, so a dark choice does
// not flash light first. Kept outside the bundle because the bundle loads after the first
// paint. src/theme.ts manages the same key.
try {
  var choice = window.localStorage.getItem('prooffit.theme')
  if (choice === 'light' || choice === 'dark') document.documentElement.dataset.theme = choice
} catch {
  // Storage is blocked: the system's theme applies.
}
