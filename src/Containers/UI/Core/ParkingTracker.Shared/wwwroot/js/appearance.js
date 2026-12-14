/* Parking Tracker appearance: sets the colour scheme the user chose on the <html> element. style.css reads the attribute:
 * data-theme="light" or "dark" wins over the phone's scheme; without the attribute the phone's scheme (prefers-color-scheme) applies. */

/** Applies a theme name; anything other than "light" or "dark" follows the phone. */
export function apply(theme) {
  const root = document.documentElement;
  if (theme === 'light' || theme === 'dark') {
    root.setAttribute('data-theme', theme);
  } else {
    root.removeAttribute('data-theme');
  }
}

/** Sets the language of the page, so that the screen reader and the hyphenation use it; index.html keeps "en" until the app knows the language. */
export function setLang(code) {
  document.documentElement.lang = code;
}
