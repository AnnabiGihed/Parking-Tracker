/* Parking Tracker map: the only place that touches Leaflet. It draws what C# sends and reports map events back; it holds no
 * parking rules. Colours per style key stay here (KIND_STYLE), everything else (what to draw, popup text, escaping) comes from C#.
 * Leaflet 1.9.4 ships in ../lib/leaflet, so the map starts offline. See docs/architecture.md section 3.3. */

const ROOT = new URL('../', import.meta.url).href;
const WMS_URL = 'https://ows.parking.brussels/ws/ParkingBrussels/ows';
const TILE_URL = 'https://tile.openstreetmap.org/{z}/{x}/{y}.png';

const KIND_STYLE = {
  covered: '#16a34a', // free with your card
  mixed: '#f59e0b', // partly (check the number)
  pay: '#dc2626',
  red: '#7f1d1d', // red zone (card never valid)
  disc: '#2563eb', // blue zone (parking disc)
  free: '#0d9488', // free for everyone
  freenow: '#2dd4bf', // free right now (outside paid hours)
  check: '#9ca3af', // unknown, check signs
  unknown: '#9ca3af',
};

const ICON_PATH = {
  pin: 'M12 2C8.13 2 5 5.13 5 9c0 5.25 7 13 7 13s7-7.75 7-13c0-3.87-3.13-7-7-7zm0 9.5a2.5 2.5 0 0 1 0-5 2.5 2.5 0 0 1 0 5z',
  car: 'M18.92 6.01C18.72 5.42 18.16 5 17.5 5h-11c-.66 0-1.21.42-1.42 1.01L3 12v8c0 .55.45 1 1 1h1c.55 0 1-.45 1-1v-1h12v1c0 .55.45 1 1 1h1c.55 0 1-.45 1-1v-8l-2.08-5.99zM6.5 16c-.83 0-1.5-.67-1.5-1.5S5.67 13 6.5 13s1.5.67 1.5 1.5S7.33 16 6.5 16zm11 0c-.83 0-1.5-.67-1.5-1.5s.67-1.5 1.5-1.5 1.5.67 1.5 1.5-.67 1.5-1.5 1.5zM5 11l1.5-4.5h11L19 11H5z',
  parking: 'M13 3H6v18h4v-6h3c3.31 0 6-2.69 6-6s-2.69-6-6-6zm.2 8H10V7h3.2c1.1 0 2 .9 2 2s-.9 2-2 2z',
};

let L = null;
let map = null;
let callbacks = null;
let zonesWms = null;
let me = null;
let meAccuracy = null;
let pin = null;
let candidate = null;
let car = null;
let target = null;
let choice = null;
let sheetObserver = null;
let popupClickHandler = null;
const groups = {};
const drawn = {};
let renderer = null;
let choiceRenderer = null;
let occupiedRenderer = null;

const svg = (name) => `<svg class="ic" viewBox="0 0 24 24" aria-hidden="true"><path d="${ICON_PATH[name]}"/></svg>`; // not-user-text: SVG markup of an icon
const divIcon = (cls, html, size, anchor) => L.divIcon({ className: '', html: `<div class="${cls}">${html}</div>`, iconSize: size, iconAnchor: anchor }); // not-user-text: markup of a marker; the content is set by the caller
/** The label comes from a service: it is set as text on a created element, never parsed as HTML. */
const poiIcon = (label) => {
  const content = document.createElement('div');
  content.className = 'poi-icon';
  content.textContent = label;
  return L.divIcon({ className: '', html: content, iconSize: [22, 22], iconAnchor: [11, 11] });
};

function loadScript(src) {
  return new Promise((resolve, reject) => {
    const script = document.createElement('script');
    script.src = src;
    script.onload = resolve;
    script.onerror = () => reject(new Error(`Could not load ${src}`)); // not-user-text: a diagnostic of a failed script load, which init rethrows to the caller
    document.head.appendChild(script);
  });
}

function loadStyle(href) {
  if (document.querySelector(`link[href="${href}"]`)) return;
  const link = document.createElement('link');
  link.rel = 'stylesheet';
  link.href = href;
  document.head.appendChild(link);
}

async function ensureLeaflet() {
  if (window.L) { L = window.L; return; }
  loadStyle(`${ROOT}lib/leaflet/leaflet.css`);
  await loadScript(`${ROOT}lib/leaflet/leaflet.js`);
  L = window.L;
  guardTeardown();
}

/**
 * Leaflet 1.9.4 finishes a zoom animation from a timer and redraws the canvas from an animation frame, and removing the map
 * cancels neither in every case. Since the map is removed while the app runs (sign-out, update screen), such a late callback
 * would read the removed panes or the deleted canvas context; once the map or canvas is gone there is nothing left to draw.
 */
function guardTeardown() {
  const finishZoom = L.Map.prototype._onZoomTransitionEnd;
  L.Map.prototype._onZoomTransitionEnd = function finishZoomWhileShown() {
    if (this._mapPane) finishZoom.call(this);
  };
  const redraw = L.Canvas.prototype._redraw;
  L.Canvas.prototype._redraw = function redrawWhileShown() {
    if (this._ctx) redraw.call(this); else this._redrawRequest = null;
  };
}

function report(method, ...args) {
  if (callbacks) callbacks.invokeMethodAsync(method, ...args).catch(() => { /* the component is gone */ });
}

function group(name) {
  if (!groups[name]) groups[name] = L.layerGroup().addTo(map);
  return groups[name];
}

/** A cheap signature of what a layer shows: the length of its JSON and a 32-bit hash of it, so an unchanged layer is not rebuilt. */
function signature(items) {
  const text = JSON.stringify(items);
  let hash = 0;
  for (let i = 0; i < text.length; i++) hash = (Math.imul(hash, 31) + text.codePointAt(i)) | 0;
  return `${text.length}:${hash}`;
}

/** True when the layer already shows these items; otherwise remembers them as drawn. */
function unchanged(key, items) {
  const sig = signature(items);
  if (drawn[key] === sig) return true;
  drawn[key] = sig;
  return false;
}

function styleFor(item) {
  if (item.style === 'area') return { color: '#1d4ed8', weight: 3, dashArray: '8 6', fill: false, interactive: false };
  if (item.style === 'available') return { color: '#15803d', weight: 4, fillColor: '#22c55e', fillOpacity: 0.35 };
  if (item.style === 'work') return { color: '#ea580c', weight: 2, dashArray: '4 3', fillColor: '#fb923c', fillOpacity: 0.25 };
  const color = KIND_STYLE[item.style] || KIND_STYLE.unknown;
  return { color, weight: 1, fillColor: color, fillOpacity: 0.55, interactive: false };
}

function placeMarker(current, point, options) {
  if (current) current.setLatLng(point);
  return current || L.marker(point, options).addTo(map);
}

function drop(marker) {
  if (marker) map.removeLayer(marker);
  return null;
}

/** Creates the map in the element. view = { lat, lon, zoom }; callbacks = DotNetObjectReference. */
export async function init(element, view, callbackTarget) {
  await ensureLeaflet();
  callbacks = callbackTarget;
  renderer = L.canvas();
  map = L.map(element, { zoomControl: false, preferCanvas: true, renderer, attributionControl: true }).setView([view.lat, view.lon], view.zoom);
  L.tileLayer(TILE_URL, {
    maxZoom: 19, updateWhenZooming: false, updateWhenIdle: true, keepBuffer: 4, attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> · parking.brussels', // not-user-text: the licence credit of the tile server, made of brand names
  }).addTo(map);
  zonesWms = L.tileLayer.wms(WMS_URL, {
    layers: 'ParkingBrussels:regulation_zones', format: 'image/png', transparent: true, opacity: 0.75, maxZoom: 19, updateWhenZooming: false, updateWhenIdle: true, keepBuffer: 4, attribution: 'zones © parking.brussels',
  });
  map.on('click', (e) => report('OnMapClick', e.latlng.lat, e.latlng.lng));
  map.on('moveend', () => {
    const b = map.getBounds();
    report('OnViewChanged', b.getSouth(), b.getWest(), b.getNorth(), b.getEast(), map.getZoom());
  });
  // One delegated listener for every popup, registered once: a listener per popupopen would fire the action several times.
  popupClickHandler = (event) => {
    const button = event.target.closest('.leaflet-popup [data-act]');
    if (!button) return;
    event.preventDefault();
    report('OnPopupAction', button.dataset.act, button.dataset.id);
  };
  map.getContainer().addEventListener('click', popupClickHandler);
  const b = map.getBounds();
  report('OnViewChanged', b.getSouth(), b.getWest(), b.getNorth(), b.getEast(), map.getZoom());
}

/** Moves the map. zoom null keeps the zoom level. */
export function setView(lat, lon, zoom) {
  if (zoom == null) { map.panTo([lat, lon], { animate: true }); return; }
  map.setView([lat, lon], zoom);
}

/** Moves the map and zooms in to at least minZoom; a map that is already closer keeps its zoom level. */
export function setViewAtLeast(lat, lon, minZoom) {
  map.setView([lat, lon], Math.max(map.getZoom(), minZoom));
}

/** Follows the user: pans without animation, and only when the place is outside the inner 60 % of the view. */
export function followTo(lat, lon) {
  const b = map.getBounds();
  const dLat = (b.getNorth() - b.getSouth()) * 0.2;
  const dLon = (b.getEast() - b.getWest()) * 0.2;
  const inside = lat >= b.getSouth() + dLat && lat <= b.getNorth() - dLat && lon >= b.getWest() + dLon && lon <= b.getEast() - dLon;
  if (!inside) map.panTo([lat, lon], { animate: false });
}

export function fitBounds(lat1, lon1, lat2, lon2) {
  map.fitBounds(L.latLngBounds([[lat1, lon1], [lat2, lon2]]).pad(0.4));
}

/** The position of the user with its accuracy circle; null removes it. */
export function setMe(lat, lon, accuracy) {
  if (lat == null) { me = drop(me); meAccuracy = drop(meAccuracy); return; }
  me = placeMarker(me, [lat, lon], { icon: divIcon('me-dot', '', [18, 18], [9, 9]), interactive: false });
  if (meAccuracy) meAccuracy.setLatLng([lat, lon]).setRadius(accuracy);
  else meAccuracy = L.circle([lat, lon], { radius: accuracy, color: '#2563eb', weight: 1, fillOpacity: 0.08, interactive: false }).addTo(map);
}

/** The pin the user dropped; draggable; null removes it. */
export function setPin(lat, lon) {
  if (lat == null) { pin = drop(pin); return; }
  if (pin) { pin.setLatLng([lat, lon]); return; }
  pin = L.marker([lat, lon], { draggable: true, icon: divIcon('pin-marker', svg('pin'), [38, 38], [19, 36]) }).addTo(map);
  pin.on('dragend', () => { const p = pin.getLatLng(); report('OnPinMoved', p.lat, p.lng); });
}

/** The place being chosen for Home or Work: a draggable marker of its own, apart from the pin; null removes it. Pans to it. */
export function setCandidate(lat, lon) {
  if (lat == null) { candidate = drop(candidate); return; }
  if (candidate) candidate.setLatLng([lat, lon]);
  else {
    candidate = L.marker([lat, lon], { draggable: true, zIndexOffset: 1000, icon: divIcon('candidate-marker', svg('pin'), [48, 48], [24, 46]) }).addTo(map);
    candidate.on('dragend', () => { const p = candidate.getLatLng(); report('OnCandidateMoved', p.lat, p.lng); });
  }
  map.setView([lat, lon], Math.max(map.getZoom(), 17));
}

/** Tells Leaflet that the size of its element changed, for example when the layout switches to the picker. */
export function invalidateSize() {
  if (map) map.invalidateSize();
}

/** The parked car with its popup (escaped by C#); null removes it. */
export function setCar(lat, lon, popup) {
  car = drop(car);
  if (lat == null) return;
  car = L.marker([lat, lon], { icon: divIcon('car-marker', svg('car'), [36, 36], [18, 18]) }).bindPopup(popup).addTo(map);
}

/** Opens the popup of the parked car, when there is one. */
export function openCarPopup() {
  if (car) car.openPopup();
}

/** The nearest free spot; null removes it. */
export function setTarget(lat, lon) {
  target = drop(target);
  if (lat == null) return;
  target = L.marker([lat, lon], { icon: divIcon('target-marker', svg('parking'), [30, 30], [15, 15]) }).addTo(map);
}

/** The parking spaces the driver chooses from, in a pane above everything else; null removes them. spaces = [[lat, lon]], selected =
 * [lat, lon]. Nothing here can be tapped, and the markers and shapes underneath let the tap through, so every tap reaches the map.
 * The map centres on the selected space only when the choice opens. */
export function setSpaceChoice(spaces, selected) {
  const opening = !choice;
  if (choice) choice.clearLayers();
  map.getContainer().classList.toggle('choosing', !!spaces);
  setShapesTappable(!spaces);
  if (!spaces) {
    if (choice) { map.removeLayer(choice); choice = null; }
    return;
  }
  if (!map.getPane('choice')) {
    map.createPane('choice').style.zIndex = 650; // above the markers (600), below the popups (700)
    map.getPane('choice').style.pointerEvents = 'none';
    choiceRenderer = L.svg({ pane: 'choice' });
  }
  if (!choice) choice = L.layerGroup().addTo(map);
  const base = { pane: 'choice', renderer: choiceRenderer, interactive: false, fillOpacity: 1 };
  for (const space of spaces) {
    L.circleMarker(space, { ...base, radius: 7, color: '#334155', weight: 2, fillColor: '#fff' }).addTo(choice);
  }
  L.circleMarker(selected, { ...base, radius: 11, color: '#fff', weight: 3, fillColor: '#1d4ed8' }).addTo(choice);
  if (opening) {
    map.closePopup();
    map.setView(selected, 19);
  }
}

/** Lets the shapes with a popup take a tap or not. They are drawn on the canvas, which CSS cannot switch off per shape; Leaflet reads
 * the option at each tap. */
function setShapesTappable(tappable) {
  for (const g of Object.values(groups)) {
    g.eachLayer((shape) => { if (shape instanceof L.Path && shape.getPopup()) shape.options.interactive = tappable; });
  }
}

/** Replaces the areas of a layer. items = [{ style, shape, popup }]; shape = polygons of rings of [lat, lon]. */
export function drawSurfaces(layer, items) {
  if (unchanged(`s:${layer}`, items)) return;
  const g = group(layer);
  g.clearLayers();
  for (const item of items) {
    const polygon = L.polygon(item.shape, { ...styleFor(item), renderer }).addTo(g);
    if (!item.popup) continue;
    polygon.bindPopup(item.popup);
    if (choice) polygon.options.interactive = false; // a layer can be redrawn while the driver chooses a space
  }
}

/** The renderer of the occupied spaces: a canvas of its own above the white points, because a redraw of those would cover them. */
function occupied() {
  if (!occupiedRenderer) {
    map.createPane('occupied').style.zIndex = 450; // above the shapes (400), below the markers (600)
    map.getPane('occupied').style.pointerEvents = 'none';
    occupiedRenderer = L.canvas({ pane: 'occupied' });
  }
  return { pane: 'occupied', renderer: occupiedRenderer };
}

/** Replaces the markers of a layer. items = [{ lat, lon, style, label, popup }]. */
export function drawPoints(layer, items) {
  if (unchanged(`p:${layer}`, items)) return;
  const g = group(layer);
  g.clearLayers();
  for (const item of items) {
    if (item.style === 'space') {
      L.circleMarker([item.lat, item.lon], { radius: 2.5, color: '#334155', weight: 1, fillColor: '#fff', fillOpacity: 1, interactive: false, renderer }).addTo(g);
      continue;
    }
    if (item.style === 'occupied') {
      L.circleMarker([item.lat, item.lon], { ...occupied(), radius: 5, color: '#fff', weight: 1, fillColor: '#dc2626', fillOpacity: 1, interactive: false }).addTo(g);
      continue;
    }
    const marker = L.marker([item.lat, item.lon], { icon: poiIcon(item.label || '') }).addTo(g);
    if (item.popup) marker.bindPopup(item.popup);
  }
}

/** Shows or hides the official zone colours drawn by the parking.brussels map server. */
export function showZonesWms(on) {
  if (on) zonesWms.addTo(map); else map.removeLayer(zonesWms);
}

export function clear(layer) {
  delete drawn[`s:${layer}`];
  delete drawn[`p:${layer}`];
  if (groups[layer]) groups[layer].clearLayers();
}

/** Keeps the --sheet-h CSS variable equal to the height of the bottom sheet, so that the map controls sit above it. */
export function observeSheet(element) {
  const apply = () => document.documentElement.style.setProperty('--sheet-h', `${window.innerWidth >= 720 ? 0 : element.offsetHeight}px`);
  sheetObserver = new ResizeObserver(apply);
  sheetObserver.observe(element);
  apply();
}

/** Removes the map and every reference held on both sides. */
export function dispose() {
  if (sheetObserver) sheetObserver.disconnect();
  sheetObserver = null;
  if (map && popupClickHandler) map.getContainer().removeEventListener('click', popupClickHandler);
  popupClickHandler = null;
  if (map) {
    map.stop();
    map.remove();
  }
  map = null;
  callbacks = null;
  zonesWms = me = meAccuracy = pin = candidate = car = target = choice = choiceRenderer = occupiedRenderer = null;
  for (const name of Object.keys(groups)) delete groups[name];
  for (const name of Object.keys(drawn)) delete drawn[name];
  renderer = null;
}
