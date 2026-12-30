import { call, onEvent } from "./api.js";
import { h, put, clear, trackSvg, countrySelect } from "./dom.js";
import { configureSound, sound } from "./sound.js";
import { applyTheme, setSim } from "./theme.js";
import { setGarage, setSweep, setGarageLook } from "./garage.js";
import { setLocale, t, number, countryName } from "./i18n.js";
import { setupView } from "./views/setup.js";
import { careersView } from "./views/careers.js";
import { newCareerView } from "./views/newCareer.js";
import { careerView } from "./views/career.js";
import { nextSeasonView } from "./views/nextSeason.js";
import { openSettings } from "./views/settings.js";

export const state = { settings: null, lmu: null, detectedLmu: null, catalog: null, rf2: null, rf2Catalog: null, raceRoomCatalog: null };

const view = document.getElementById("view");

// ---------- Top bar ----------

/**
 * Sets the top bar for the current screen: the breadcrumb, a back target, and the centred tabs.
 * tabs: [{ id, label, dot }]
 */
export function setChrome({ crumb = "", back = null, tabs = [], active = null, onTab = null } = {}) {
  document.getElementById("crumb").textContent = crumb;

  const backButton = document.getElementById("back");
  backButton.hidden = !back;
  backButton.onclick = back ? () => { sound.back(); go(back); } : null;
  backButton.dataset.sound = "none";

  const tabBar = clear(document.getElementById("tabs"));
  for (const tab of tabs) {
    put(tabBar, h("button", {
      class: "tab" + (tab.id === active ? " active" : ""),
      onclick: () => onTab?.(tab.id),
    }, tab.label, tab.count ? h("span", { class: "count" }, tab.count) : tab.dot ? h("span", { class: "dot" }) : null));
  }
}

/** A nationality picker over every country the app knows, named in the app's language. */
export function countryPicker(value, onChange) {
  return countrySelect(value, onChange, { countries: state.countries ?? [], nameOf: countryName, none: t("Not set") });
}

// ---------- Modal, confirm and toast ----------

const modalLayer = document.getElementById("modal-layer");

export function showModal(content, { wide = false } = {}) {
  put(clear(modalLayer), h("div", { class: "modal" + (wide ? " wide" : "") }, content));
  modalLayer.hidden = false;
}

export function closeModal() {
  modalLayer.hidden = true;
  clear(modalLayer);
}

modalLayer.addEventListener("pointerdown", (e) => { if (e.target === modalLayer) closeModal(); });
document.addEventListener("keydown", (e) => { if (e.key === "Escape" && !modalLayer.hidden) closeModal(); });

/** Resolves true when the player confirms. */
export function confirmDialog(title, body, { confirm = t("Confirm"), cancel = t("Cancel"), danger = false } = {}) {
  return new Promise((resolve) => {
    const done = (answer) => { closeModal(); resolve(answer); };
    showModal([
      h("h2", {}, title),
      ...(Array.isArray(body) ? body : [h("p", { class: "muted" }, body)]),
      h("div", { class: "modal-actions" },
        h("button", { class: "btn ghost", onclick: () => done(false), "data-sound": "back" }, cancel),
        h("button", { class: "btn" + (danger ? " danger" : ""), onclick: () => done(true), "data-sound": "confirm" }, confirm)),
    ]);
  });
}

let toastTimer;
export function toast(message, { error = false } = {}) {
  const el = document.getElementById("toast");
  el.textContent = message;
  el.className = "toast" + (error ? " error" : "");
  el.hidden = false;
  if (error) sound.error();
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { el.hidden = true; }, error ? 6000 : 3500);
}

/** Runs a request, showing its error as a toast instead of throwing. */
export async function attempt(promise) {
  try {
    return await promise;
  } catch (err) {
    toast(err.phrase ? t(err.phrase) : err.message, { error: true });
    return undefined;
  }
}

// ---------- Data ----------

export async function catalog() {
  state.catalog ??= await call("catalog");
  return state.catalog;
}

/** 2.0: rFactor 2's tracks, cars and events, apart from LMU's so LMU's pickers never offer them. */
export async function rf2Catalog() {
  state.rf2Catalog ??= await call("rf2Catalog");
  return state.rf2Catalog;
}

/** 2.0: RaceRoom's free tracks, cars and events, kept apart like rFactor 2's. */
export async function raceRoomCatalog() {
  state.raceRoomCatalog ??= await call("raceRoomCatalog");
  return state.raceRoomCatalog;
}

/** The catalog a class is raced from: the sim's whose cars are in it, else LMU's. */
export async function catalogFor(carClass) {
  for (const other of await Promise.all([rf2Catalog(), raceRoomCatalog()])) {
    if (other.cars.some((c) => c.class === carClass)) return other;
  }
  return catalog();
}

/** Every sim's catalog in one, for a career whose seasons may cross between them. */
export async function allCatalogs() {
  const [lmu, ...others] = await Promise.all([catalog(), rf2Catalog(), raceRoomCatalog()]);
  return Object.fromEntries(Object.keys(lmu).map((key) => [key, Array.isArray(lmu[key]) ? [...lmu[key], ...others.flatMap((o) => o[key] ?? [])] : lmu[key]]));
}

/** Track outlines traced from OpenStreetMap, keyed "TrackFolder/layoutFile". */
let trackMapsLoad;
export function trackMaps() {
  trackMapsLoad ??= fetch("data/trackmaps.json").then((r) => r.json()).catch(() => ({ layouts: {}, attribution: "" }));
  return trackMapsLoad;
}

/** Puts a faint outline of the track behind the page, or clears it. */
export function setBackdropTrack(map) {
  const holder = clear(document.getElementById("track-outline"));
  if (map) put(holder, trackSvg(map));
}

export { monthName } from "./i18n.js";

export function formatMinutes(minutes) {
  if (minutes < 60) return t("{minutes} min", { minutes });
  const hours = Math.floor(minutes / 60);
  const rest = minutes % 60;
  return rest ? t("{hours} h {rest}", { hours, rest }) : t("{hours} h", { hours });
}

export const hoursLabel = (hours) => (hours >= 1 ? t("{hours} h", { hours: number(+hours.toFixed(2)) }) : t("{minutes} min", { minutes: Math.round(hours * 60) }));

// ---------- Routing ----------

// What a route without a tab shows: naming it changes nothing on screen.
const DEFAULT_TABS = ["briefing"];

export function go(hash) {
  if (location.hash === hash) route({ redraw: true });
  // The same page with its default tab now named (#/career/id → #/career/id/briefing) is a redraw too.
  else if (location.hash.length > 2 && hash.startsWith(`${location.hash}/`) && !hash.slice(location.hash.length + 1).includes("/")
    && DEFAULT_TABS.includes(hash.slice(location.hash.length + 1))) {
    history.replaceState(null, "", hash);
    route({ redraw: true });
  } else location.hash = hash;
}

async function route({ redraw = false } = {}) {
  const [, screen = "careers", ...rest] = location.hash.split("/");
  // A redraw of the page the player is on (a tick, a button) keeps them where they were.
  const keep = redraw ? window.scrollY : 0;
  closeModal();
  clear(view);
  setBackdropTrack(null);
  window.scrollTo(0, 0);
  if (keep) {
    // Put back once the redrawn page is tall enough again, whatever the view awaits first.
    route.pending?.disconnect();
    const watch = route.pending = new ResizeObserver(() => {
      // The bottom of the page can report a fraction of a pixel more than the height allows.
      if (document.documentElement.scrollHeight - window.innerHeight >= Math.floor(keep)) { window.scrollTo(0, keep); watch.disconnect(); }
    });
    // The body is the window's height whatever it holds: the view is what grows.
    watch.observe(view);
    setTimeout(() => watch.disconnect(), 3000);
  } else route.pending?.disconnect();

  if (!state.lmu?.valid && screen !== "setup") return go("#/setup");

  // Only an open career listens for new results.
  if (screen !== "career") call("watchCareer", { id: "" }).catch(() => {});
  // The garage perk's look belongs to the career's own screens (which put it back on or off as they
  // load); signing the next season's deal is a new team, so it goes plain there too.
  if (screen !== "career") { setGarage(null); setSim(null); }

  try {
    switch (screen) {
      case "setup": return await setupView(view);
      case "new": return await newCareerView(view);
      case "career": return await careerView(view, rest[0], rest[1] ?? "briefing");
      case "next": return await nextSeasonView(view, rest[0], rest[1]);
      default: return await careersView(view);
    }
  } catch (err) {
    put(view, h("div", { class: "notice bad" }, h("b", {}, t("Something went wrong")), h("div", {}, err.phrase ? t(err.phrase) : err.message)));
  }
}

window.addEventListener("hashchange", () => route());
// Script errors go to page-errors.log beside the saves, for bug reports.
window.addEventListener("error", (e) => call("log", { message: `Page error: ${e.message} (${e.filename}:${e.lineno})` }).catch(() => {}));
window.addEventListener("unhandledrejection", (e) => call("log", { message: `Page error: ${e.reason?.stack ?? e.reason}` }).catch(() => {}));
document.getElementById("open-settings").addEventListener("click", () => openSettings());

// ---------- Start ----------

const init = await call("init");
Object.assign(state, init);
setLocale(state.locale);
document.getElementById("back").title = t("Back");
document.getElementById("open-settings").title = t("Settings");
applyTheme(state.settings.theme);
setSweep(state.settings.garageSweep);
setGarageLook(state.settings.garageLook);
configureSound(state.settings);
route();

// A newer release on GitHub: a button in the top bar opens its page in the browser, and the first
// time a version turns up, a card says what's in it. The card never covers a dialog that's already
// open; it waits for a later start instead.
onEvent("updateAvailable", ({ version, url, highlights = [], card }) => {
  const slot = document.getElementById("update");
  put(clear(slot), h("button", { class: "btn small", title: t("Opens the download page in your browser"), onclick: () => window.open(url) },
    t("Version {version} is out", { version })));
  slot.hidden = false;

  if (!card || !modalLayer.hidden) return;
  call("updateCardSeen", { version }).catch(() => {});
  showModal([
    h("h2", {}, t("Version {version} is out", { version })),
    highlights.length ? h("ul", { class: "update-highlights" }, highlights.map((line) => h("li", {}, line))) : null,
    h("p", { class: "update-carry" }, h("span", { class: "good-text" }, "✓ "), t("Your careers carry over to the new version.")),
    h("div", { class: "modal-actions" },
      h("button", { class: "btn ghost", onclick: closeModal, "data-sound": "back" }, t("Not now")),
      h("button", { class: "btn", title: t("Opens the download page in your browser"), onclick: () => { closeModal(); window.open(url); } }, t("Get it"))),
  ]);
});
call("checkForUpdate").catch(() => {});
