import { call } from "../api.js";
import { h } from "../dom.js";
import { state, attempt, toast, rf2Catalog } from "../app.js";
import { sound } from "../sound.js";
import { t, tn } from "../i18n.js";

// Which sims the app found on this PC and where, with a way to point it at each one by hand.
// Shown in Settings and on a Factory Seat career's Content tab.

export const SIMS = [
  {
    id: "lmu", name: "Le Mans Ultimate", browse: "browseLmu", set: "setLmuRoot",
    found: () => (state.lmu?.valid ? state.lmu.root : null),
    wrong: () => t("The right folder contains Installed and UserData folders."),
    missing: () => t("Factory Seat needs Le Mans Ultimate. Point the app at the folder Steam installed it to."),
    use: (lmu) => { state.lmu = lmu; state.catalog = null; },
  },
  {
    id: "rf2", name: "rFactor 2", browse: "browseRf2", set: "setRf2Root",
    found: () => state.rf2?.root ?? null,
    wrong: () => t("That folder doesn't look like an rFactor 2 install. It should contain Installed, UserData and Bin64 folders."),
    missing: () => t("Optional. With rFactor 2 installed, Factory Seat careers also race its series."),
    // What's installed decides which rF2 cars and tracks count as owned.
    use: (rf2) => { state.rf2 = rf2; state.rf2Catalog = null; },
  },
  {
    id: "raceRoom", name: "RaceRoom", browse: "browseRaceRoom", set: "setRaceRoomRoot",
    found: () => state.raceRoom?.root ?? null,
    wrong: () => t("That folder doesn't look like a RaceRoom install. It should contain a Game folder with RRRE64.exe in it."),
    missing: () => t("Free on Steam. A new Factory Seat driver starts in RaceRoom's free junior series."),
    use: (raceRoom) => { state.raceRoom = raceRoom; state.raceRoomCatalog = null; },
  },
];

/** Lets the player pick a sim's folder; true once a good one is saved. */
async function choose(sim) {
  const picked = await attempt(call(sim.browse));
  if (!picked?.path) return false;
  if (!picked.valid) { sound.error(); toast(sim.wrong(), { error: true }); return false; }
  const saved = await attempt(call(sim.set, { path: picked.path }));
  if (!saved) return false;
  sim.use(saved);
  toast(t("{sim} folder saved.", { sim: sim.name }));
  return true;
}

/**
 * The panel. onChange runs after a folder is saved, so the caller can redraw what depends on it.
 * here: the content checklists are on the same screen, below it. Async because rFactor 2's line
 * counts what it found installed.
 */
export async function simsPanel(onChange, { here = false } = {}) {
  const found = SIMS.filter((s) => s.found());
  const rf2 = state.rf2?.root ? await rf2Catalog().catch(() => null) : null;
  const installed = (list) => (list ?? []).filter((x) => x.installed).length;

  const detail = (sim) => {
    if (sim.id === "rf2" && rf2)
      return t("{cars} cars and {tracks} tracks installed. rFactor 2 only installs what you own, so the app reads this itself.",
        { cars: installed(rf2.cars), tracks: installed(rf2.tracks) });
    if (sim.id === "raceRoom")
      return (here ? t("RaceRoom installs everything, owned or not: its free content always counts, and you tick what you've bought below.")
        : t("RaceRoom installs everything, owned or not: its free content always counts, and you tick what you've bought on a career's Content screen."));
    if (sim.id === "lmu")
      return (here ? t("LMU installs every pack, owned or not, so you tick the ones you've bought below.")
        : t("LMU installs every pack, owned or not, so you tick the ones you've bought on a career's Content screen."));
    return null;
  };

  const row = (sim) => {
    const root = sim.found();
    return h("div", { class: "setting sim-row" + (root ? " found" : "") },
      h("div", { class: "label" },
        h("span", {}, sim.name, " ", h("span", { class: "sim-status" }, root ? t("Found") : t("Not found"))),
        h("small", { class: "sim-path" }, root ?? sim.missing()),
        root && detail(sim) ? h("small", {}, detail(sim)) : null),
      h("div", { class: "value" },
        h("button", { class: "btn ghost small", onclick: async () => { if (await choose(sim)) onChange?.(); } },
          root ? t("Change") : t("Set folder"))));
  };

  const summary = found.length === SIMS.length ? t("All three sims found on this PC.")
    : found.length === 0 ? t("No sims found on this PC yet. Use Set folder to point the app at each one you have.")
    : tn(found.length, "Found {n} of 3 sims on this PC.", "Found {n} of 3 sims on this PC.");

  return h("div", { class: "sims-panel" },
    h("div", { class: "notice " + (found.length ? "good" : "bad"), style: { marginBottom: "8px" } },
      h("b", {}, summary),
      h("div", {}, t("Steam usually finds them on its own. If one is installed somewhere it didn't look, set its folder here."))),
    h("div", { class: "rows" }, SIMS.map(row)));
}
