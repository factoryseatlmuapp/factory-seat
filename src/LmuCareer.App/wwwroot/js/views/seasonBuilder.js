import { call } from "../api.js";
import { h, put, clear, stepper } from "../dom.js";
import { state, attempt, confirmDialog, showModal, closeModal, monthName, formatMinutes, hoursLabel, toast } from "../app.js";
import { sound } from "../sound.js";
import { t, tn, lmu, mark, number } from "../i18n.js";

// The season builder: the class's default calendar, reordered by dragging, race lengths changed,
// events added from the library or made up. Used for a new career's first season and for every
// season after it.

export const RACE_LENGTHS = [5, 10, 15, 20, 30, 45, 60, 72, 90, 120, 144, 180, 240, 360, 480, 600, 720, 1440];

/** The lengths a round can be raced at: LMU's steps, plus the real race's own (2 h 40 for IMSA's sprints). */
export function raceLengths(round) {
  const real = Math.round((round.realDurationHours ?? 0) * 60);
  return real < RACE_LENGTHS[0] || RACE_LENGTHS.includes(real) ? RACE_LENGTHS : [...RACE_LENGTHS, real].sort((a, b) => a - b);
}

/** The next race length up or down from the round's, one an event set itself (rFactor 2's 25 minutes) included. */
export const stepLength = (round, d) =>
  d > 0 ? raceLengths(round).find((x) => x > round.raceMinutes) : raceLengths(round).findLast((x) => x < round.raceMinutes);
const SHORT_SEASON = 6;

/** An event's name on a page that shows the layout beside it: RaceRoom's carry it in brackets. */
export const eventTitle = (round) => (round.sim === "RaceRoom" ? round.eventName.replace(/ \([^)]*\)$/, "") : round.eventName);

/**
 * draft: { rounds, seasonFor } kept by the caller, so the calendar survives switching tabs.
 * onConfirm receives the round specs to send to the app: [{ eventId | custom, minutes }].
 */
export async function seasonBuilder(view, options) {
  // championship: 2.0's seat names it ("ELMS", "WEC" or "IMSA"); null for the class's usual one.
  const { cat, carClass, ownedPacks, draft, mark: heroMark, intro = null, note = null, confirmLabel, onConfirm, championship = null } = options;
  const events = new Map(cat.events.map((e) => [e.id, e]));
  const tracks = new Map(cat.tracks.map((track) => [track.folder, track]));
  const owns = (pack) => pack === null || pack === "base" || ownedPacks.includes(pack);
  // rFactor 2 installs only the tracks the player owns.
  const trackOwned = (folder) => {
    const track = tracks.get(folder);
    return track?.sim === "Rf2" ? track.installed : owns(track?.pack ?? "base");
  };
  const rf2 = championship?.startsWith("rf2-") ?? false;
  const raceRoom = championship?.startsWith("r3e-") ?? false;
  const layoutName = (folder, file) => tracks.get(folder)?.layouts.find((l) => l.file === file)?.name ?? file;

  // LMP2 races the ELMS plus Le Mans, or (as until 2023) the full WEC.
  const fullWec = carClass === "LMP2" && !!draft.fullWec;
  const key = `${carClass}|${fullWec}|${championship}|${[...ownedPacks].sort().join(",")}`;
  if (!draft.rounds || draft.seasonFor !== key) {
    const rounds = await attempt(call("defaultSeason", { carClass, ownedPacks, fullWec, championship }));
    if (!rounds) return;
    draft.rounds = rounds.map((round) => ({ spec: { eventId: round.eventId }, round }));
    draft.seasonFor = key;
  }

  const list = h("div", { class: "card quiet", style: { padding: "0" } });
  const summary = h("div");

  const monthOf = (entry) => entry.spec.custom?.month ?? events.get(entry.round.eventId)?.month ?? 0;

  async function setLength(entry, minutes) {
    const round = await attempt(call("roundFor", { ...entry.spec, carClass, minutes }));
    if (round) { entry.round = round; render(); }
  }

  let dragIndex = null;

  function render() {
    clear(list);
    if (draft.rounds.length === 0) put(list, h("div", { class: "empty" }, t("No rounds. Add some events.")));

    draft.rounds.forEach((entry, index) => {
      const r = entry.round;
      const lengthStepper = () => stepper(formatMinutes(r.raceMinutes), (d) => setLength(entry, stepLength(r, d)),
        { canDown: stepLength(r, -1) !== undefined, canUp: stepLength(r, 1) !== undefined });
      // Old events from rFactor 2 have no layout files, and its sprint races no real-world length to show.
      const meta = r.layoutFile && r.realDurationHours > 0
        ? t("{trackCourse} · {layout} · real race {hours}", { trackCourse: r.trackCourse, layout: layoutName(r.trackFolder, r.layoutFile), hours: hoursLabel(r.realDurationHours) })
        : [r.trackCourse, r.layoutFile ? layoutName(r.trackFolder, r.layoutFile) : null].filter(Boolean).join(" · ");
      const owned = trackOwned(r.trackFolder);
      const row = h("div", { class: "round-row", draggable: "true" },
        h("div", { class: "round-num" }, index + 1),
        h("div", { class: "round-month" }, monthName(monthOf(entry))),
        h("div", {},
          h("div", { class: "round-name" }, eventTitle(r), " ", !owned ? h("span", { class: "chip warn", title: r.sim === "Rf2" ? t("This track isn't installed in rFactor 2") : t("You haven't ticked the pack for this track") }, t("NOT OWNED")) : null),
          h("div", { class: "round-meta" },
            meta,
            r.pointsWeight !== 1 ? t(" · points x{n}", { n: number(r.pointsWeight) }) : "")),
        // Another sim's race is run at real time and real fuel: only its length is the player's.
        r.sim && r.sim !== "Lmu" ? h("div", { class: "round-settings" },
          r.raceLaps ? h("b", {}, tn(r.raceLaps, "{n} lap", "{n} laps")) : lengthStepper())
        : h("div", { class: "round-settings" },
          lengthStepper(),
          h("span", {}, t("Time"), " ", h("b", {}, r.timeScale > 1 ? `X${r.timeScale}` : lmu("Normal"))),
          h("span", {}, t("Fuel"), " ", h("b", {}, r.fuelMultiplier > 1 ? `x${r.fuelMultiplier}` : lmu("Real"))),
          h("span", {}, t("Stints"), " ", h("b", {}, r.stints))),
        h("div", { class: "row", style: { gap: "4px" } },
          h("span", { class: "handle", title: t("Drag to reorder") }, "☰"),
          h("button", { class: "btn ghost small", title: t("Remove"), onclick: () => { draft.rounds.splice(index, 1); render(); } }, "✕")));

      row.addEventListener("dragstart", (e) => { dragIndex = index; row.classList.add("dragging"); e.dataTransfer.effectAllowed = "move"; });
      row.addEventListener("dragend", () => { dragIndex = null; render(); });
      row.addEventListener("dragover", (e) => { e.preventDefault(); row.classList.add("drop-target"); });
      row.addEventListener("dragleave", () => row.classList.remove("drop-target"));
      row.addEventListener("drop", (e) => {
        e.preventDefault();
        if (dragIndex === null || dragIndex === index) return;
        const [moved] = draft.rounds.splice(dragIndex, 1);
        draft.rounds.splice(index, 0, moved);
        sound.click();
      });
      put(list, row);
    });

    const total = draft.rounds.reduce((sum, e) => sum + e.round.raceMinutes, 0);
    const time = formatMinutes(total);
    put(clear(summary),
      h("div", { class: "row muted", style: { margin: "10px 2px" } },
        state.features?.aiDriverSwaps
          ? tn(draft.rounds.length, "{n} round · {time} of racing, split with your teammate", "{n} rounds · {time} of racing, split with your teammate", { time })
          : tn(draft.rounds.length, "{n} round · {time} of racing", "{n} rounds · {time} of racing", { time })),
      draft.rounds.length < SHORT_SEASON && draft.rounds.length > 0
        ? h("div", { class: "notice" }, h("b", {}, t("Short season")),
          h("div", {}, raceRoom
            ? t("Only the RaceRoom tracks you own made the default calendar. Add events from the library to fill it out. Seasons under 6 rounds count for less toward your reputation.")
            : rf2
            ? t("Only the tracks you have installed in rFactor 2 made the default calendar. Add events from the library to fill it out. Seasons under 6 rounds count for less toward your reputation.")
            : t("Only the rounds your packs cover made the default calendar. Add events from the library to fill it out. Seasons under 6 rounds count for less toward your reputation.")))
        : null);
  }

  put(view,
    h("div", { class: "hero" },
      h("div", { class: "hero-mark" }, heroMark),
      h("div", {},
        h("h1", { class: "hero-title" }, t("Build your season")),
        h("div", { class: "hero-facts" },
          t("Reorder by dragging, change any race's length, or add events. Every event keeps its name and points, however long you race it.")))),
    intro,
    h("div", { class: "row", style: { marginBottom: "10px" } },
      h("div", { class: "section-title", style: { margin: 0 } }, t("Calendar")),
      h("div", { class: "spacer" }),
      carClass === "LMP2" && !championship ? h("div", { class: "pills", style: { marginRight: "8px" } },
        [[false, t("ELMS + Le Mans")], [true, t("Full WEC")]].map(([value, label]) =>
          h("button", { class: "pill" + (fullWec === value ? " active" : ""), onclick: () => {
            if (fullWec === value) return;
            draft.fullWec = value;
            clear(view);
            seasonBuilder(view, options);
          } }, label))) : null,
      h("button", { class: "btn ghost small", title: t("A random calendar from the tracks you own. The 24-hour races stay."), onclick: shuffle }, t("Shuffle")),
      h("button", { class: "btn ghost small", onclick: () => { draft.rounds = null; clear(view); seasonBuilder(view, options); } }, t("Reset to default")),
      h("button", { class: "btn ghost small", onclick: addEvent }, t("+ Add event"))),
    list,
    summary,
    h("div", { class: "row", style: { marginTop: "28px" } },
      note ? h("div", { class: "muted", style: { maxWidth: "560px" } }, note) : null,
      h("div", { class: "spacer" }),
      h("button", { class: "btn", "data-sound": "confirm", onclick: confirm }, confirmLabel)));
  render();

  function confirm() {
    if (draft.rounds.length === 0) { toast(t("The season needs at least one round."), { error: true }); return; }
    onConfirm(draft.rounds.map((e) => ({ ...e.spec, minutes: e.round.raceMinutes })));
  }

  // ---------- Shuffle ----------

  // A random calendar from the library, owned tracks only, one event per track, as many rounds as
  // now (6 if empty). 24-hour races already on the calendar stay. Rounds are sorted by month.
  let shuffling = false;
  async function shuffle() {
    if (shuffling) return;
    shuffling = true;
    try {
      const keep = draft.rounds.filter((entry) => entry.round.realDurationHours >= 24);
      // A season races in one sim: an rF2 class only on rF2 tracks, LMU's only on LMU's.
      const sim = rf2 ? "Rf2" : raceRoom ? "RaceRoom" : "Lmu";
      const count = Math.max(draft.rounds.length || SHORT_SEASON, keep.length);
      const taken = new Set(keep.map((entry) => entry.round.trackFolder));
      const pool = cat.events.filter((e) => (e.sim ?? "Lmu") === sim && trackOwned(e.folder) && !taken.has(e.folder));
      for (let i = pool.length - 1; i > 0; i--) {
        const j = Math.floor(Math.random() * (i + 1));
        [pool[i], pool[j]] = [pool[j], pool[i]];
      }
      const picks = [];
      for (const e of pool) {
        if (keep.length + picks.length >= count) break;
        if (taken.has(e.folder)) continue;
        taken.add(e.folder);
        picks.push(e);
      }
      const rounds = await Promise.all(picks.map((e) => call("roundFor", { eventId: e.id, carClass }).catch(() => null)));
      const fresh = picks.map((e, i) => rounds[i] && { spec: { eventId: e.id }, round: rounds[i] }).filter(Boolean);
      if (fresh.length === 0 && keep.length === 0) { toast(t("No events to shuffle in. Tick your packs first."), { error: true }); return; }
      draft.rounds = [...keep, ...fresh].sort((a, b) => monthOf(a) - monthOf(b));
      sound.click();
      render();
    } finally {
      shuffling = false;
    }
  }

  // ---------- Event library ----------

  function addEvent() {
    const prefix = rf2 ? "rf2-" : "r3e-";
    const rf2Series = [...new Set(cat.events.map((e) => e.series))].filter((s) => s.startsWith(prefix) && s !== championship && s !== `${championship}-base`);
    const groups = rf2 || raceRoom ? [
      { title: mark("This series' calendar"), series: [championship, `${championship}-base`] },
      { title: mark("More events"), series: rf2Series },
    ] : [
      { title: mark("World endurance season"), series: ["world", "world-base"] },
      { title: mark("European season"), series: ["european", "european-base"] },
      { title: mark("Classic guest events"), series: ["guest"] },
      { title: mark("More events"), series: ["library"] },
    ];

    const eventRow = (e) => {
      const owned = trackOwned(e.folder);
      return h("div", { class: "setting clickable", onclick: () => pick(e) },
        h("div", { class: "label" }, e.name, " ", !owned ? h("span", { class: "chip warn" }, t("NOT OWNED")) : null,
          h("small", {}, t("{track} · {layout} · {month} · real race {hours}", {
            track: tracks.get(e.folder)?.name, layout: layoutName(e.folder, e.layout), month: monthName(e.month), hours: hoursLabel(e.hours) }))),
        h("div", { class: "value" }, h("span", { class: "btn ghost small" }, t("Add"))));
    };

    showModal([
      h("h2", {}, t("Add an event")),
      groups.map((g) => [h("div", { class: "rows-title" }, t(g.title)),
        h("div", { class: "rows" }, cat.events.filter((e) => g.series.includes(e.series)).map(eventRow))]),
      h("div", { class: "rows-title" }, t("Custom event")),
      h("div", { class: "row" },
        h("span", { class: "muted" }, t("Any track and layout, with your own name and real race length.")),
        h("div", { class: "spacer" }),
        h("button", { class: "btn ghost small", onclick: customEvent }, t("Create custom event"))),
      h("div", { class: "modal-actions" }, h("button", { class: "btn ghost", onclick: closeModal, "data-sound": "back" }, t("Done"))),
    ], { wide: true });
  }

  async function pick(e) {
    closeModal();
    if (!trackOwned(e.folder) && !(await warnNotOwned(tracks.get(e.folder)))) return;
    await insert({ eventId: e.id }, e.month);
  }

  async function insert(spec, month) {
    const round = await attempt(call("roundFor", { ...spec, carClass }));
    if (!round) return;
    // Slot it in by real-world date; drag to move it anywhere else.
    let at = draft.rounds.findIndex((entry) => monthOf(entry) > month);
    if (at < 0) at = draft.rounds.length;
    draft.rounds.splice(at, 0, { spec, round });
    render();
    toast(t("{eventName} added as round {n}.", { eventName: round.eventName, n: at + 1 }));
  }

  function warnNotOwned(track) {
    if (track?.sim === "Rf2") {
      return confirmDialog(t("This track isn't installed"),
        t("{track} isn't in your rFactor 2 install. Subscribe to it on the Steam Workshop or buy it first, or you won't be able to run this round, and your career can't move past it.", { track: track.name }),
        { confirm: t("Add it anyway") });
    }
    const pack = cat.packs.find((p) => p.id === track?.pack)?.name ?? t("a DLC pack");
    return confirmDialog(t("You haven't ticked this pack"),
      t("{track} comes with {pack}. If you don't own it, you won't be able to run this round, and your career can't move past it.", { track: track?.name, pack }),
      { confirm: t("Add it anyway") });
  }

  function customEvent() {
    const sim = rf2 ? "Rf2" : raceRoom ? "RaceRoom" : "Lmu";
    // rF2 tracks the catalog has no layout list for match on the track alone, whichever layout is raced.
    const anyLayout = (track) => track.sim === "Rf2" && track.layouts.length === 0;
    const racing = cat.tracks.filter((track) => (track.sim ?? "Lmu") === sim && (anyLayout(track) ? track.installed : track.layouts.some((l) => l.installed)))
      .sort((a, b) => a.name.localeCompare(b.name));
    const trackSelect = h("select", { class: "input" }, racing.map((track) => h("option", { value: track.folder }, track.name)));
    const layoutSelect = h("select", { class: "input" });
    const fillLayouts = () => {
      const track = tracks.get(trackSelect.value);
      put(clear(layoutSelect), ...(anyLayout(track)
        ? [h("option", { value: "" }, t("Any layout (pick it in rFactor 2)"))]
        : track.layouts.filter((l) => l.installed).map((l) => h("option", { value: l.file }, l.name))));
    };
    trackSelect.addEventListener("change", fillLayouts);
    fillLayouts();

    const name = h("input", { class: "input", placeholder: t("e.g. Monza 1000 km"), maxlength: "40" });
    const hours = h("select", { class: "input" },
      [1, 2, 3, 4, 6, 8, 10, 12, 24].map((x) => h("option", { value: x, selected: x === 6 }, tn(x, "{n} hour", "{n} hours"))));
    const month = h("select", { class: "input" },
      Array.from({ length: 12 }, (_, i) => h("option", { value: i + 1, selected: i === 5 }, monthName(i + 1))));

    showModal([
      h("h2", {}, t("Custom event")),
      h("div", { class: "grid-2" },
        h("div", { class: "field" }, h("label", {}, t("Track")), trackSelect),
        h("div", { class: "field" }, h("label", {}, t("Layout")), layoutSelect),
        h("div", { class: "field" }, h("label", {}, t("Event name")), name),
        // Another sim's race is a sprint: its length is set on the calendar, not from a real race.
        sim === "Lmu" ? h("div", { class: "field" }, h("label", {}, t("Real race length")), hours) : null,
        h("div", { class: "field" }, h("label", {}, t("Month")), month)),
      h("div", { class: "modal-actions" },
        h("button", { class: "btn ghost", onclick: addEvent, "data-sound": "back" }, t("Back")),
        h("button", {
          class: "btn", "data-sound": "confirm", onclick: async () => {
            const track = tracks.get(trackSelect.value);
            closeModal();
            if (!trackOwned(track.folder) && !(await warnNotOwned(track))) return;
            const fallback = sim === "Lmu" ? t("{track} {hours} Hours", { track: track.name, hours: +hours.value }) : track.name;
            await insert({ custom: { name: name.value || fallback, folder: track.folder,
              layout: layoutSelect.value, hours: +hours.value, month: +month.value } }, +month.value);
          },
        }, t("Add event"))),
    ]);
  }
}
