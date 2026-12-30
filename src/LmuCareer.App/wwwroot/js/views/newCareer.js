import { call } from "../api.js";
import { h, put, clear, chip } from "../dom.js";
import { setChrome, go, attempt, catalog, allCatalogs, toast, state, countryPicker } from "../app.js";
import { seasonBuilder } from "./seasonBuilder.js";
import { packChecklist, raceRoomChecklist } from "./packs.js";
import { simsPanel } from "./sims.js";
import { careerGuide } from "./guide.js";
import { t, lmu, mark } from "../i18n.js";
import { HEAD_STARTS, floorRules, unlockedBy } from "../newGamePlus.js";
import { WEATHER_MODES } from "../weather.js";
import { LINEUPS } from "../lineups.js";

// New career: Driver (and how to play), Content (DLC owned), Path (a career's road to Hypercar),
// Car, then the season builder.

const ALL_TABS = [
  { id: "driver", label: mark("Driver") },
  { id: "content", label: mark("Content") },
  { id: "path", label: mark("Path") },
  { id: "car", label: mark("Car") },
  { id: "season", label: mark("Season") },
];

const CLASSES = [
  { id: "GT3", label: "LMGT3" },
  { id: "LMP3", label: "LMP3" },
  { id: "LMP2", label: "LMP2" },
  { id: "Hyper", label: "Hypercar" },
  { id: "GTE", label: "LMGTE" },
];

// Other sims' series by the kind of racing they are.
export const DISCIPLINES = {
  OpenWheel: mark("Open-wheel"),
  SportsGt: mark("GT and sports cars"),
  Touring: mark("Touring cars"),
  Prototype: mark("Prototypes"),
};

// The classes a new career can start in: a path's own, GTE for GTE Classic, any for championship only.
const START_CLASSES = {
  gt: ["GT3", "Hyper"],
  prototype: ["LMP3", "LMP2", "Hyper"],
  gte: ["GTE"],
  championship: ["GT3", "LMP3", "LMP2", "Hyper"],
};

export async function newCareerView(view) {
  const cat = await catalog();
  const hall = await call("hallOfFame").catch(() => ({ entries: [], headStarts: [] }));
  const latest = [...hall.entries].sort((a, b) => b.retiredAt.localeCompare(a.retiredAt))[0];

  const carryChoices = await call("carryOverChoices").catch(() => []);
  // 2.0: with RaceRoom or rFactor 2 installed, a new Factory Seat driver starts in a junior series there.
  let simCat = await allCatalogs().catch(() => null);
  let juniorStarts = [];
  const raceRoomSeries = await call("raceRoomSeries").catch(() => []);

  const draft = {
    // lmu (an LMU career) or factorySeat (2.0: a driver who climbs the tier ladder).
    // No default: the two careers are different games, so the player picks one.
    kind: null,
    // Factory Seat: how soon the next tier's teams call, and an LMU career whose driver carries over.
    pace: "ProperCareer",
    carryFrom: null,
    name: "",
    driverName: "",
    nationality: state.defaultNationality ?? "",
    // career, gte (GTE Classic) or championship (championship only)
    mode: "career",
    path: "gt",
    ownedPacks: [],
    carClass: "GT3",
    carFolder: null,
    carNumber: "",
    teamName: "",
    // 2.0: season 1 starts with tryouts for a front-runner, a midfield team and a backmarker instead of a picked team.
    tryouts: false,
    // [{ spec: { eventId } | { custom: {...} }, round }]
    rounds: null,
    seasonFor: null,
    // New Game+ (once a career has retired): head starts picked and the career it carries on from.
    newGamePlus: false,
    headStarts: [],
    legacy: latest?.careerId ?? null,
    // 1.5.1: random weather, Off, Simplified or Complete.
    weather: "Off",
    // 1.5.1: who can call, Open or TrueToLife (a career's only).
    lineups: "Open",
  };
  let tab = "driver";

  /** The junior series a new driver could start in: they follow the sims found and the RaceRoom cars ticked. */
  async function refreshStarts() {
    simCat = await allCatalogs().catch(() => null);
    juniorStarts = simCat ? (await call("factorySeatStarts", { ownedPacks: draft.ownedPacks }).catch(() => [])).filter((s) => s.sim !== "Lmu") : [];
    if (factorySeat() && !startClasses().includes(draft.carClass)) { draft.carClass = startClasses()[0]; draft.rounds = null; }
  }

  const owns = (pack) => pack === null || pack === "base" || draft.ownedPacks.includes(pack);
  // rFactor 2 installs only what the player owns, so there are no packs to tick for it; RaceRoom's free cars are base.
  const ownsCar = (c) => (c.sim === "Rf2" ? c.installed : owns(c.pack));

  const factorySeat = () => draft.kind === "factorySeat";
  // Only an LMU career has a path to pick: Factory Seat's road is the tier ladder.
  const tabs = () => !draft.kind ? ALL_TABS.filter((x) => x.id === "driver")
    : ALL_TABS.filter((x) => x.id !== "path" || (draft.mode === "career" && !factorySeat()));
  // A new Factory Seat driver starts in a Junior series, in RaceRoom (free) or rFactor 2. Without
  // either, the bottom of the ladder LMU can race: the ELMS, in GT3 or LMP3. A carried-over driver
  // can start where they left off.
  const juniorStart = () => factorySeat() && !draft.carryFrom && juniorStarts.length > 0;
  const startSeries = () => juniorStarts.find((s) => s.carClass === draft.carClass);
  const carCat = () => (juniorStart() ? simCat : cat);
  const startClasses = () => factorySeat()
    ? (juniorStart() ? juniorStarts.map((s) => s.carClass) : draft.carryFrom ? ["GT3", "LMP3", "LMP2", "Hyper"] : ["LMP3", "GT3"])
    : START_CLASSES[draft.mode === "career" ? draft.path : draft.mode];
  await refreshStarts();

  function show(next) {
    tab = next;
    setChrome({ crumb: t("New career"), back: "#/careers", tabs: tabs().map((x) => ({ ...x, label: t(x.label) })), active: tab, onTab: show });
    clear(view);
    return ({ driver, content, path, car, season })[tab]();
  }

  function setKind(kind) {
    draft.kind = kind;
    if (kind === "factorySeat") { draft.mode = "career"; draft.newGamePlus = false; }
    else draft.carryFrom = null;
    if (!startClasses().includes(draft.carClass)) { draft.carClass = startClasses()[0]; draft.rounds = null; }
    redraw();
  }

  function setCarryFrom(id) {
    draft.carryFrom = id || null;
    const from = carryChoices.find((c) => c.id === draft.carryFrom);
    if (from && startClasses().includes(from.carClass)) { draft.carClass = from.carClass; draft.rounds = null; }
    if (!startClasses().includes(draft.carClass)) { draft.carClass = startClasses()[0]; draft.rounds = null; }
    redraw();
  }

  function setMode(mode) {
    draft.mode = mode;
    if (!startClasses().includes(draft.carClass)) { draft.carClass = startClasses()[0]; draft.rounds = null; }
    redraw();
  }

  /**
   * Redraws a step after a pick on it, where the player was. Content waits on the sims while it
   * rebuilds, and the page empty for that moment would scroll to the top, so it keeps its height.
   */
  async function redraw(step = "driver") {
    const y = scrollY;
    view.style.minHeight = `${view.offsetHeight}px`;
    try { await show(step); } finally { view.style.minHeight = ""; }
    scrollTo(0, y);
  }

  function footer(...buttons) {
    return h("div", { class: "row", style: { marginTop: "28px" } }, h("div", { class: "spacer" }), ...buttons);
  }

  const next = (to) => h("button", { class: "btn", onclick: () => show(to) }, t("Continue"));

  // ---------- Driver ----------

  function driver() {
    const name = h("input", { class: "input big", value: draft.name, placeholder: t("e.g. My GT3 career"), maxlength: "40",
      oninput: (e) => { draft.name = e.target.value; } });
    const driverName = h("input", { class: "input", value: draft.driverName, placeholder: t("Your name"), maxlength: "60",
      oninput: (e) => { draft.driverName = e.target.value; } });

    put(view,
      h("div", { class: "hero" },
        h("div", { class: "hero-mark" }, t("Driver")),
        h("div", {},
          h("h1", { class: "hero-title" }, t("New career")),
          h("div", { class: "hero-facts" }, t("You start as a Silver-rated rookie. Results earn you better seats.")))),
      h("div", { class: "card stack", style: { maxWidth: "720px" } },
        kindField(),
        !draft.kind ? null : [
        h("div", { class: "field" }, h("label", {}, t("Career name")), name),
        h("div", { class: "field" }, h("label", {}, t("Your driver name")), driverName,
          h("small", { class: "faint" }, factorySeat()
            ? t("Used for your whole career, even if your name is different in each sim. Races are matched by your car, not your name. Leave it blank to use the sim's name.")
            : t("Used for your whole career. Races are matched by your car, not your name. Leave it blank to use the name from LMU."))),
        factorySeat() ? factorySeatFields() : h("div", { class: "field" }, h("label", {}, t("How you want to play")),
          h("div", { class: "grid-3" },
            [["career", t("Career"), t("Climb to Hypercar by the GT or the prototype road: reputation, loyalty, team offers, sponsors, test days and the press.")],
              ["gte", t("GTE Classic"), t("The 2023 WEC in LMGTE: start in a privateer Am seat and earn a factory Pro drive. A career that stays in GTE.")],
              ["championship", t("Championship only"), t("Seasons and points, nothing else. Pick any car for each season. Can't be changed later.")]]
              .map(([value, title, text]) => h("div", {
                class: "card quiet clickable" + (draft.mode === value ? " selected" : ""),
                onclick: () => setMode(value),
              }, h("h3", {}, title), h("div", { class: "faint", style: { marginTop: "6px" } }, text))))),
        h("div", { class: "field" }, h("label", {}, t("Weather")),
          h("div", { class: "grid-3" }, WEATHER_MODES.map(([value, title, text]) => h("div", {
            class: "card quiet clickable" + (draft.weather === value ? " selected" : ""),
            onclick: () => { draft.weather = value; redraw(); },
          }, h("h3", {}, t(title)), h("div", { class: "faint", style: { marginTop: "6px" } }, t(text))))),
          h("small", { class: "faint" }, t("You can change it later on the Career tab.")), factorySeat() ? h("small", { class: "faint" }, t("For LMU rounds only: RaceRoom and rFactor 2 run their own weather.")) : null),
        draft.mode !== "career" ? null : h("div", { class: "field" }, h("label", {}, t("Teams and cars")),
          h("div", { class: "grid-2" }, LINEUPS.map(([value, title, text]) => h("div", {
            class: "card quiet clickable" + (draft.lineups === value ? " selected" : ""),
            onclick: () => { draft.lineups = value; redraw(); },
          }, h("h3", {}, t(title)), h("div", { class: "faint", style: { marginTop: "6px" } }, t(text))))),
          h("small", { class: "faint" }, t("You can change it later on the Career tab.")), factorySeat() ? h("small", { class: "faint" }, t("For LMU teams only.")) : null),
        draft.mode === "championship" || factorySeat() || !hall.entries.length ? null : newGamePlusField(),
        // Nationality only picks local sponsors, which a championship-only career doesn't have.
        draft.mode === "championship" ? null : h("div", { class: "field" }, h("label", {}, t("Nationality")),
          countryPicker(draft.nationality, (code) => { draft.nationality = code; }),
          h("small", { class: "faint" }, t("Local sponsors come from your home country. You can change it later on the Career tab.")))]),
      draft.kind ? footer(next("content")) : null);
    if (draft.kind) name.focus();
  }

  /** New Game+: the floor, the head starts the Hall of Fame has unlocked, and the career it follows. */
  function kindField() {
    return h("div", { class: "field" }, h("label", {}, t("Which career")),
      h("div", { class: "grid-2" },
        [["lmu", t("LMU career"), t("The career you know: LMU's championships, from your first seat to Hypercar.")],
          ["factorySeat", t("Factory Seat"), t("One driver, one record, climbing a four-tier ladder across LMU, RaceRoom and rFactor 2. With only LMU, you start in the ELMS.")]]
          .map(([value, title, text]) => h("div", {
            class: "card quiet clickable" + (draft.kind === value ? " selected" : ""),
            onclick: () => setKind(value),
          }, h("h3", {}, title), h("div", { class: "faint", style: { marginTop: "6px" } }, text)))));
  }

  function factorySeatFields() {
    return [
      h("div", { class: "field" }, h("label", {}, t("Pace")),
        h("div", { class: "grid-3" },
          [["QuickClimb", t("Quick climb"), t("Teams from the next tier call sooner.")],
            ["ProperCareer", t("Proper career"), t("A few seasons in each tier before you move up.")],
            ["LongRoad", t("Long road"), t("More seasons in each tier. The slowest climb, the longest record.")]]
            .map(([value, title, text]) => h("div", {
              class: "card quiet clickable" + (draft.pace === value ? " selected" : ""),
              onclick: () => { draft.pace = value; redraw(); },
            }, h("h3", {}, title), h("div", { class: "faint", style: { marginTop: "6px" } }, text))))),
      !carryChoices.length ? null : h("div", { class: "field" }, h("label", {}, t("Driver")),
        h("select", { class: "input", onchange: (e) => setCarryFrom(e.target.value) },
          h("option", { value: "", selected: !draft.carryFrom }, t("A new driver")),
          carryChoices.map((c) => h("option", { value: c.id, selected: c.id === draft.carryFrom },
            t("{name}'s driver ({class}, reputation {rep})", { name: c.name, class: c.carClass, rep: c.reputation })))),
        h("small", { class: "faint" }, t("Carrying a driver over copies their name and reputation into Factory Seat, once. The LMU career stays as it is."))),
    ];
  }

  function newGamePlusField() {
    const legacy = hall.entries.find((e) => e.careerId === draft.legacy) ?? latest;
    const toggle = (id) => {
      draft.headStarts = draft.headStarts.includes(id) ? draft.headStarts.filter((x) => x !== id) : [...draft.headStarts, id];
      if (id === "carry-number" && draft.headStarts.includes(id)) {
        draft.carNumber ||= legacy.carNumber;
        draft.teamName ||= legacy.teamName;
      }
      redraw();
    };
    return h("div", { class: "field" }, h("label", {}, t("New Game+")),
      h("div", { class: "card quiet ngp-card" + (draft.newGamePlus ? " selected" : "") },
        h("div", { class: "row", style: { cursor: "pointer" }, onclick: () => { draft.newGamePlus = !draft.newGamePlus; redraw(); } },
          h("input", { type: "checkbox", checked: draft.newGamePlus, tabindex: "-1", style: { pointerEvents: "none" } }),
          h("h3", {}, t("Replay the ladder on the raised floor")), h("span", { class: "ngp-chip" }, t("NG+"))),
        floorRules(),
        draft.newGamePlus ? [
          hall.entries.length > 1 ? h("div", { class: "field", style: { marginTop: "10px" } }, h("label", {}, t("Carries on from")),
            h("select", { class: "input", onchange: (e) => { draft.legacy = e.target.value; redraw(); } },
              hall.entries.map((e) => h("option", { value: e.careerId, selected: e.careerId === legacy.careerId }, e.name)))) : null,
          h("div", { class: "section-title", style: { marginTop: "14px" } }, t("Head starts")),
          hall.headStarts.length
            ? h("div", { class: "grid-2" }, hall.headStarts.map((id) => h("div", {
              class: "card quiet clickable ngp-start" + (draft.headStarts.includes(id) ? " selected" : ""),
              title: t("Unlocked by {achievement}", { achievement: unlockedBy(id) }),
              onclick: () => toggle(id),
            },
              h("input", { type: "checkbox", checked: draft.headStarts.includes(id), tabindex: "-1", style: { pointerEvents: "none" } }),
              h("div", {}, h("b", {}, HEAD_STARTS[id]?.name() ?? id), h("div", { class: "faint" }, HEAD_STARTS[id]?.text() ?? "")))))
            : h("div", { class: "faint" }, t("No head starts unlocked yet: they come from the achievements of retired careers."))] : null));
  }

  // ---------- Content ----------

  async function content() {
    const change = async (owned) => { draft.ownedPacks = owned; draft.rounds = null; await refreshStarts(); await redraw("content"); };
    // A folder set by hand can change which sims count, so everything that hangs on them is read again.
    const simsChanged = async () => { await refreshStarts(); await redraw("content"); };
    const sims = factorySeat() ? await simsPanel(simsChanged, { here: true }) : null;
    const raceRoom = factorySeat() && state.raceRoom?.root ? simCat : null;
    if (tab !== "content") return;

    put(clear(view),
      h("div", { class: "hero" },
        h("div", { class: "hero-mark" }, t("Content")),
        h("div", {},
          h("h1", { class: "hero-title" }, t("What do you own?")),
          h("div", { class: "hero-facts" }, sims
            ? t("The sims found on this PC, then what you've bought in each. Offers, series and calendars only use what you own.")
            : t("Tick the DLC packs you've bought. The default calendar and car list only use what you own.")))),
      sims ? h("div", { style: { maxWidth: "820px", marginBottom: "18px" } }, h("div", { class: "section-title" }, t("Your sims")), sims) : null,
      h("div", { class: "notice info", style: { marginBottom: "18px", maxWidth: "820px" } },
        h("b", {}, t("Why the app can't check this itself")),
        h("div", {}, sims
          ? t("LMU and RaceRoom install every car and track whether you own it or not, so they're all on your PC either way. If you pick one you don't own, you won't be able to run that round and your career can't move past it.")
          : t("LMU installs every pack's files whether you own it or not, so they're all on your PC either way. If you pick a track or car you don't own, you won't be able to run that round and your career can't move past it."))),
      factorySeat() ? h("div", { class: "section-title", style: { maxWidth: "820px" } }, "Le Mans Ultimate") : null,
      h("div", { style: { maxWidth: "820px" } }, packChecklist(cat, draft.ownedPacks, change)),
      raceRoom ? h("div", { style: { maxWidth: "820px", marginTop: "28px" } },
        h("div", { class: "section-title" }, "RaceRoom"),
        h("div", { class: "faint" }, t("RaceRoom sells its cars and tracks one by one. Tick the ones you've bought: offers, series and calendars only use those and RaceRoom's free content.")),
        raceRoomChecklist({ cars: raceRoom.cars.filter((c) => c.sim === "RaceRoom"), tracks: raceRoom.tracks.filter((tr) => tr.sim === "RaceRoom") },
          raceRoomSeries, draft.ownedPacks, change)) : null,
      footer(next(draft.mode === "career" && !factorySeat() ? "path" : "car")));
  }

  // ---------- Path ----------

  function path() {
    const pick = (value) => {
      draft.path = value;
      if (!startClasses().includes(draft.carClass)) { draft.carClass = startClasses()[0]; draft.rounds = null; }
      redraw("path");
    };

    put(view,
      h("div", { class: "hero" },
        h("div", { class: "hero-mark" }, t("Path")),
        h("div", {},
          h("h1", { class: "hero-title" }, t("Your road to Hypercar")),
          h("div", { class: "hero-facts" }, t("Two roads lead to a Hypercar seat. Crossing over later takes a test day or a team that rates you.")))),
      h("div", { class: "grid-2", style: { maxWidth: "820px" } },
        [["gt", t("GT road"), "GT3", t("LMGT3 with a privateer, better GT teams, then the factory Hypercar of the make you've been loyal to."), t("Loyalty to the make")],
          ["prototype", t("Prototype road"), "LMP3", t("LMP3, LMP2, then Hypercar. Teams that race more than one class can take you up with them."), t("Loyalty to the team")]]
          .map(([value, title, start, text, loyalty]) => h("div", {
            class: "card quiet clickable" + (draft.path === value ? " selected" : ""),
            onclick: () => pick(value),
          },
            h("div", { class: "row" }, h("h3", {}, title), h("div", { class: "spacer" }), chip(start)),
            h("div", { class: "faint", style: { marginTop: "6px" } }, text),
            h("div", { class: "muted", style: { marginTop: "8px" } }, loyalty)))),
      h("h2", { class: "guide-title" }, t("How careers work")),
      h("div", { style: { maxWidth: "820px" } }, careerGuide()),
      footer(next("car")));
  }
  // ---------- Car ----------

  function car() {
    const hasLmp3 = cat.cars.some((c) => c.class === "LMP3" && owns(c.pack));
    const cars = carCat().cars.filter((c) => c.class === draft.carClass && c.installed);
    if (!cars.some((c) => c.folder === draft.carFolder && ownsCar(c))) draft.carFolder = cars.find(ownsCar)?.folder ?? null;

    const pickClass = (id) => {
      if (id === draft.carClass) return;
      draft.carClass = id;
      draft.rounds = null;
      redraw("car");
    };

    const number = h("input", { class: "input big", value: draft.carNumber, maxlength: "3", style: { width: "110px" },
      placeholder: "—",
      oninput: (e) => { draft.carNumber = e.target.value.replace(/\D/g, ""); e.target.value = draft.carNumber; } });
    const team = h("input", { class: "input", value: draft.teamName, maxlength: "60", placeholder: juniorStart() ? t("Your team's name") : t("Learned from your first race"),
      oninput: (e) => { draft.teamName = e.target.value; } });

    put(view,
      h("div", { class: "hero" },
        h("div", { class: "hero-mark" }, t("Car")),
        h("div", {},
          h("h1", { class: "hero-title" }, t("Your first seat")),
          h("div", { class: "hero-facts" }, juniorStart()
            ? t("A new Factory Seat driver starts in a junior series. Pick one: each uses cars you own, and your results take you up the ladder.")
            : factorySeat()
            ? (draft.carryFrom
              ? t("Your driver starts where they left off. Teams in another kind of racing rate their reputation at half.")
              : t("Without RaceRoom or rFactor 2, a new Factory Seat driver starts in the European Le Mans Series: LMP3 for the prototype road, LMGT3 for the GT road. Install RaceRoom (free on Steam) to start in its junior series."))
            : draft.mode === "gte"
            ? t("GTE Classic starts in a privateer Am seat. Results and reputation bring the factory Pro teams.")
            : draft.mode === "career" && draft.path === "prototype"
              ? t("The prototype road starts in LMP3. Want to start higher? LMP2 or Hypercar work too.")
              : t("Careers start in LMGT3 and move up through team offers between seasons. Want to start higher? Any class works.")))),
      juniorStart() ? h("div", { class: "grid-3", style: { marginBottom: "18px" } },
        juniorStarts.map((s) => h("div", {
          class: "card quiet clickable" + (s.carClass === draft.carClass ? " selected" : ""),
          onclick: () => pickClass(s.carClass),
        }, h("h3", {}, s.name), h("div", { class: "faint", style: { marginTop: "6px" } },
          [t(DISCIPLINES[s.discipline] ?? s.discipline), s.sim === "RaceRoom" ? "RaceRoom" : "rFactor 2"].join(" · ")))))
      : h("div", { class: "row", style: { marginBottom: "18px" } },
        CLASSES.filter((c) => startClasses().includes(c.id)).map((c) => {
          const locked = c.id === "LMP3" && !hasLmp3;
          return h("button", {
            class: "class-tile" + (c.id === draft.carClass ? " active" : ""),
            disabled: locked, title: locked ? t("LMP3 cars come with the European Le Mans packs") : null,
            onclick: () => pickClass(c.id),
          }, h("b", {}, chip(c.id).textContent), h("small", {}, c.label));
        })),
      tryoutField(),
      // A junior series can run more than one car, and one may share the series' name: say it's the car being picked.
      juniorStart() ? h("div", { class: "rows-title" }, t("Your car in {series}", { series: startSeries()?.name ?? draft.carClass })) : null,
      // The tryouts bring their own car and number, so the pickers only matter for a career that picks its team.
      tryouts() ? null : h("div", { class: "grid-3" },
        cars.map((c) => {
          const owned = ownsCar(c);
          return h("div", {
            class: "card quiet" + (owned ? " clickable" : "") + (c.folder === draft.carFolder ? " selected" : ""),
            style: owned ? {} : { opacity: 0.45 },
            onclick: owned ? () => { draft.carFolder = c.folder; redraw("car"); } : null,
          },
            h("div", { class: "row" }, h("h3", {}, c.name), h("div", { class: "spacer" }), chip(c.class)),
            h("div", { class: "faint", style: { marginTop: "6px" } },
              owned ? (c.carTypes.length ? c.carTypes.join(" / ")
                : c.sim === "Rf2" ? t("rFactor 2's name for it is learned on your first race") : t("LMU's name for it is learned on your first race"))
                : t("Needs {pack}", { pack: cat.packs.find((p) => p.id === c.pack)?.name ?? t("a DLC pack") })));
        })),
      // rFactor 2's junior grids name no teams; RaceRoom's liveries do, but a name typed here wins.
      juniorStart() ? h("div", { class: "field", style: { marginTop: "24px", maxWidth: "400px" } },
        h("label", {}, t("Your team's name")), team,
        h("small", { class: "faint" }, t("Optional. Leave it blank to race under your livery's team. If it has none, you can name yours later on the Career tab."))) : null,
      // Other sims' grids have no Race Control teams: the first race says which car and number are yours.
      tryouts() || juniorStart() ? null : h("div", { class: "grid-2", style: { marginTop: "24px", maxWidth: "820px" } },
        h("div", { class: "field" }, h("label", {}, t("Car number (optional)")), number,
          h("small", { class: "faint" },
            t("Have a custom team in Race Control? Enter its number. Racing a real team's livery? Leave it blank: your first race tells the app which number and team you drive for."))),
        h("div", { class: "field" }, h("label", {}, t("Team name (optional)")), team,
          h("small", { class: "faint" }, t("Comes from LMU's results either way; this only fills it in early.")))),
      footer(next("season")));
  }

  // Tryouts are held in LMU. A new Factory Seat driver always earns the first seat; a carried-over one isn't a rookie.
  const rookieTryouts = () => factorySeat() && !draft.carryFrom && !juniorStart();
  const tryouts = () => draft.mode === "career" && !juniorStart() && (factorySeat() ? !draft.carryFrom : draft.tryouts);

  /** Pick a team yourself or try out for one; only a career has teams to try out for. */
  function tryoutField() {
    if (draft.mode !== "career" || juniorStart() || (factorySeat() && draft.carryFrom)) return null;
    if (rookieTryouts()) return h("div", { class: "card quiet", style: { marginBottom: "18px", maxWidth: "820px" } },
      h("h3", {}, t("Your first seat is earned")),
      h("div", { class: "faint", style: { marginTop: "6px" } },
        t("Before the season, three teams in this class test you at one track: a front-runner, a midfield team and a backmarker. The best team you impress signs you, with their car and number. Impress none and the backmarker still gives you a chance.")));
    const pick = (value) => { draft.tryouts = value; redraw("car"); };
    return h("div", { class: "grid-2", style: { marginBottom: "18px", maxWidth: "820px" } },
      [[false, t("Pick your team"), t("Choose your car below. Your first race tells the app which team and number you drive for.")],
        [true, t("Try out for a seat"), t("Before the season, three teams in this class test you at one track: a front-runner, a midfield team and a backmarker. The best team you impress signs you, with their car and number. Impress none and the backmarker still gives you a chance.")]]
        .map(([value, title, text]) => h("div", {
          class: "card quiet clickable" + (draft.tryouts === value ? " selected" : ""),
          onclick: () => pick(value),
        }, h("h3", {}, title), h("div", { class: "faint", style: { marginTop: "6px" } }, text))));
  }

  // ---------- Season ----------

  function season() {
    return seasonBuilder(view, {
      cat: carCat(),
      carClass: draft.carClass,
      ownedPacks: draft.ownedPacks,
      draft,
      // A new 2.0 GT driver starts in the ELMS's LMGT3 class, not the WEC; an rF2 series has its own calendar.
      championship: juniorStart() ? startSeries()?.championship ?? null
        : factorySeat() && !draft.carryFrom && draft.carClass === "GT3" ? "ELMS" : null,
      mark: t("Season {number}", { number: 1 }),
      note: juniorStart() && startSeries()?.sim === "RaceRoom"
        ? t("Factory Seat plans each race; you set it up and drive it in a single-player race in RaceRoom, and the result comes back here.")
        : juniorStart()
        ? t("Factory Seat plans each race; you set it up and drive it in a single-player race weekend in rFactor 2, and the result comes back here.")
        : t("Factory Seat plans each race; you set it up and drive it in LMU's {mode}, and the result comes back here.", { mode: lmu("Race Weekend") }),
      confirmLabel: t("Create career"),
      onConfirm: create,
    });
  }

  async function create(rounds) {
    if (!draft.name.trim()) { toast(t("Give the career a name on the Driver tab."), { error: true }); return show("driver"); }
    if (!draft.carFolder) { toast(t("Pick a car on the Car tab."), { error: true }); return show("car"); }

    const result = await attempt(call("createCareer", {
      name: draft.name,
      driverName: draft.driverName,
      nationality: draft.nationality,
      championshipOnly: draft.mode === "championship",
      gteClassic: draft.mode === "gte",
      path: draft.mode === "career" ? draft.path : null,
      ownedPacks: draft.ownedPacks,
      weather: draft.weather,
      lineups: draft.mode === "career" ? draft.lineups : "Open",
      carClass: draft.carClass,
      carFolder: draft.carFolder,
      carNumber: tryouts() ? "" : draft.carNumber,
      teamName: tryouts() ? "" : draft.teamName,
      teamNamed: !tryouts() && juniorStart() && draft.teamName.trim().length > 0,
      tryouts: tryouts(),
      kind: factorySeat() ? "factorySeat" : "lmu",
      pace: draft.pace,
      carryFrom: factorySeat() ? draft.carryFrom : null,
      rounds,
      newGamePlus: draft.newGamePlus && draft.mode !== "championship" ? { headStarts: draft.headStarts, legacy: draft.legacy } : null,
    }));
    if (result) go(`#/career/${result.id}`);
  }

  show("driver");
}
