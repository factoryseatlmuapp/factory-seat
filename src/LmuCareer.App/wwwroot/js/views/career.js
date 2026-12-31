import { call, onEvent } from "../api.js";
import { h, put, clear, setting, chip, trackSvg } from "../dom.js";
import { state, setChrome, go, attempt, catalog, allCatalogs, raceRoomCatalog, confirmDialog, showModal, closeModal, monthName, formatMinutes, hoursLabel, toast, trackMaps, setBackdropTrack, countryPicker } from "../app.js";
import { sound } from "../sound.js";
import { hallCard } from "../newGamePlus.js";
import { runTour, tourRunning, tourSeen, markTours } from "../tour.js";
import { tierName, kindName, CLASS_NAMES, className, SIM_NAMES, target, livery, carNumbers, offerFacts, standing, signed, termsNote,
  PERKS, perkName, perkStory, canCounter, askedNote,
  ladderFor, pathName, stageName, STAGE_AT, departureName, teamStatusName, teamStatusHint } from "./offers.js";
import { packChecklist, raceRoomChecklist } from "./packs.js";
import { RACE_LENGTHS, raceLengths, eventTitle } from "./seasonBuilder.js";
import { careerGuide } from "./guide.js";
import { achievementList, achievementCount, achievementTile, popUnlocks } from "../achievements.js";
import { openRecapCard } from "../recapCard.js";
import { setGarage } from "../garage.js";
import { setSim } from "../theme.js";
import { roundSwitch, seasonSwitch, switchBanner, testBanner, confirmSwitch } from "./simSwitch.js";
import { t, tn, lmu, mark, number, dateTime, capitalize, midSentence, countryName, currentLanguage } from "../i18n.js";
import { WEATHER_MODES, isWet, weatherSlots } from "../weather.js";
import { LINEUPS } from "../lineups.js";

let stopListening = null;

// Race pop-ups the player put off ("Later", "I'll rerun it"); they don't reappear until a new file does.
const dismissed = new Set();

// A team that noticed the race just counted, to announce on the next screen.
let noticed = null;
// New Game+: a race just counted below its floor, to explain once the standings show.
let floorNotice = null;
// 1.5.1: a race just counted whose weather in LMU wasn't the briefing's.
let weatherNotice = null;

// The message to open when the Inbox tab is reached from the strip on the Next race page.
let openMessage = null;

// The Race weekend panel's results area on the briefing, for news found when the career opens.
let weekendResults = null;

// The "what's new" tour this version shows once.
const TOUR = "1.3";

// A career's hub: the next race's briefing (or the off-season), the calendar, the standings and
// the career so far.

const TABS = [
  { id: "briefing", label: mark("Next race") },
  { id: "inbox", label: mark("Inbox") },
  { id: "calendar", label: mark("Calendar") },
  { id: "standings", label: mark("Standings") },
  { id: "career", label: mark("Career") },
];

const COUNTRY = { FR: mark("France"), BE: mark("Belgium"), IT: mark("Italy"), US: mark("USA"), BH: mark("Bahrain"), PT: mark("Portugal"),
  JP: mark("Japan"), BR: mark("Brazil"), QA: mark("Qatar"), GB: mark("United Kingdom"), ES: mark("Spain") };

// A track's length is its main layout's. These rF2 and RaceRoom layouts are a different length.
const OTHER_LENGTH = new Set(["layoutNational", "layoutIndy", "layoutShort", "layoutRC", "264", "1784", "6167", "6578", "6579"]);
const lengthFits = (round) => !round.sim || round.sim === "Lmu" || !OTHER_LENGTH.has(round.layoutFile);

const ROUND_STATES = { Upcoming: mark("Upcoming"), Armed: mark("In progress"), Completed: mark("Completed"), Skipped: mark("Skipped") };

const RATINGS = { Bronze: mark("Bronze"), Silver: mark("Silver"), Gold: mark("Gold"), Platinum: mark("Platinum") };

const TONES = { Humble: mark("Humble"), Confident: mark("Confident"), BlameTeam: mark("Blame the team") };

// Briefing rows the player has ticked off as set in LMU, per round, kept in this PC's browser
// storage until the round counts. Only a helper: nothing waits on them.
const ticksKey = (id, season, round) => `ticks:${id}:${season}:${round}`;

function loadTicks(key) {
  try { return new Set(JSON.parse(localStorage.getItem(key) ?? "[]")); } catch { return new Set(); }
}

function saveTicks(key, ticks) {
  try { if (ticks.size) localStorage.setItem(key, JSON.stringify([...ticks])); else localStorage.removeItem(key); } catch { /* not kept */ }
}

/** A sponsor's name as players in its own language know it (성심당 for a Korean player), else as written. */
const sponsorName = (deal) => (deal.localName && currentLanguage().startsWith("ko") ? deal.localName : deal.name);

/** A message still waiting on the player: an interview not answered, a sponsor's offer not signed or declined. */
const waitingOn = (m, earlyOffers = []) => (m.interview && m.interview.answer == null && !m.interview.lapsed) || m.approach?.status === "Open"
  || (m.offerId != null && earlyOffers.some((o) => o.id === m.offerId && o.early === "Open" && !o.walkedAway));

/** Text the app saved in a career: its phrase when it has one, or the English it was saved in. */
const saved = (phrase, english) => (phrase ? t(phrase) : english);

export async function careerView(view, id, tab) {
  // A Factory Seat career can race in more than one sim; only LMU has packs to tick.
  const lmuCat = await catalog();
  const cat = await allCatalogs();
  const tracks = new Map(cat.tracks.map((track) => [track.folder, track]));
  const events = new Map(cat.events.map((e) => [e.id, e]));
  let data = await call("getCareer", { id });
  const maps = await trackMaps();
  const mapFor = (round) => maps.layouts[`${round.trackFolder}/${round.layoutFile}`];

  // A finished season is reviewed (and the offers made) the first time the career opens after it.
  const finished = (s) => s.rounds.length > 0 && !s.rounds.some((r) => r.state === "Upcoming" || r.state === "Armed");
  if (finished(data.career.currentSeason) && !data.career.currentSeason.review) data = await call("endSeason", { id });
  setGarage(data.garage);

  const show = (next) => go(`#/career/${id}/${next}`);
  const season = () => data.career.currentSeason;
  const TIER_ORDER = ["Junior", "Mid", "Advanced", "Expert"];
  const LADDER_TIERS = { Junior: mark("Junior"), Mid: mark("Mid"), Advanced: mark("Advanced"), Expert: mark("Expert") };
  const ROADS = { OpenWheel: mark("Open-wheel road"), SportsGt: mark("GT road"), Touring: mark("Touring road"), Prototype: mark("Prototype road"), Historic: mark("Historic racing") };
  const armed = () => season().rounds.find((r) => r.state === "Armed");
  // Test days sit in the calendar but aren't races: rounds are counted without them.
  const races = (s) => s.rounds.filter((r) => !r.test);
  const raceNumber = (r, s = season()) => races(s).filter((x) => x.number <= r.number).length;
  const nextRound = () => armed() ?? season().rounds.find((r) => r.state === "Upcoming");
  // 2.0: LMU's own words (makes, IMSA, WEC, the two roads) only for a season raced in LMU.
  const inLmu = () => (data.seasonSim ?? "Lmu") === "Lmu";
  // A team's money buys an IMSA seat beside the WEC; in 2.0 only WEC teams have that to offer.
  const imsaBesideWec = (lmu, championship) => lmu && (data.career.kind !== "FactorySeat" || championship === "WEC");
  const simOf = (carClass) => data.classes?.[carClass]?.sim ?? cat.cars.find((c) => c.class === carClass)?.sim;
  // A Factory Seat seat can be in any sim: say which, so nobody looks for the class in the wrong one.
  const simTag = (carClass) => data.career.kind === "FactorySeat" && SIM_NAMES[simOf(carClass)]
    ? h("span", { class: "offer-kind" }, SIM_NAMES[simOf(carClass)]) : null;

  const chrome = () => (setSim(data.seasonSim), setChrome({
    crumb: data.career.name,
    back: "#/careers",
    tabs: TABS.map((x) => x.id === "briefing" && !nextRound()
      ? { ...x, label: t("Off-season"), dot: data.career.offers.length > 0 }
      : { ...x, label: t(x.label), dot: x.id === "briefing" && !!armed() && !data.career.retiredAt, count: x.id === "inbox" ? data.unread : 0 }),
    active: tab,
    onTab: show,
  }));
  chrome();

  const points = (entry) => entry.racePoints + entry.polePoints;
  const driverPoints = (entry) => (entry.driverEligible ? points(entry) : 0);
  // Each sim can have the player under a different name; the one typed for the career wins.
  const nameOf = (who, isPlayer) => (isPlayer && data.career.driverName) || who.name;
  const playerEntry = (round) => round.result?.entries.find((e) => e.entry.isPlayer);
  const layoutName = (r) => tracks.get(r.trackFolder)?.layouts.find((l) => l.file === r.layoutFile)?.name ?? r.layoutFile;
  /** The round's layout as LMU's layout list names it ("Default", "Layout 1A-V2"), if known. */
  const layoutLmuName = (r) => tracks.get(r.trackFolder)?.layouts.find((l) => l.file === r.layoutFile)?.lmuName;
  /** Under the LMU name, the app's own name for the layout, so it ties back to the calendar ("ELMS" = "Default"). */
  const calendarName = (r) => layoutLmuName(r) && layoutLmuName(r) !== layoutName(r) ? t("Called {name} in the calendar", { name: layoutName(r) }) : null;
  const finish = (e) => (e.classRank ? t("P{n}", { n: e.classRank }) : { Dnf: t("DNF"), Dq: t("DQ") }[e.entry.status] ?? t("NC"));

  put(view, carStrip());
  await ({ briefing, inbox, calendar, standings, career: history }[tab] ?? briefing)();
  popAchievements();

  if (floorNotice) {
    const round = floorNotice;
    const check = round.result.floor;
    floorNotice = null;
    showModal([
      h("h2", {}, check.letGo ? t("Let go") : check.flags.length ? t("Below the New Game+ floor") : t("A costly race")),
      check.letGo ? h("div", { class: "notice bad" },
        t("{team} let you go: your reputation ({rep}) fell more than 10 below what {carClass} teams look for. The rest of their season is skipped; offers come in at the season's end, from the class your reputation still fits.",
          { team: season().contract?.teamName || season().car.teamName || t("Your team"), rep: number(data.career.reputation), carClass: classLabel(round) })) : null,
      check.flags.length ? [
        h("div", { class: "notice bad" },
          h("b", {}, round.eventName),
          h("ul", { style: { margin: "6px 0 0", paddingLeft: "18px" } }, check.flags.map((f) => h("li", {}, floorFlagText(f, round))))),
        h("p", { class: "muted" }, data.career.newGamePlus?.endedAt
          ? t("That's {n} rounds below the floor this season: the career is a normal career from now on. Its New Game+ results so far stand.", { n: flaggedRounds() })
          : t("The points count, but the race earns no New Game+ credit: no New Game+ achievements, and its trophy plate goes on the normal shelf. Rounds below the floor this season: {n} of {max}.", { n: flaggedRounds(), max: 3 })),
      ] : null,
      check.reputationCost > 0 ? h("p", {}, t("Reputation {cost} for {what}.", { cost: `−${number(check.reputationCost)}`, what: costText(check) })) : null,
      weatherNotice === round ? weatherNoticeBody(round) : null,
      h("div", { class: "modal-actions" }, h("button", { class: "btn", onclick: closeModal }, t("Understood"))),
    ]);
    weatherNotice = null;
  } else if (weatherNotice) {
    const round = weatherNotice;
    weatherNotice = null;
    showModal([
      h("h2", {}, t("Off the forecast")),
      weatherNoticeBody(round),
      h("div", { class: "modal-actions" }, h("button", { class: "btn", onclick: closeModal }, t("Understood"))),
    ]);
  } else if (noticed) {
    const n = noticed;
    noticed = null;
    sound.confirm();
    showModal([
      h("h2", {}, t("You've been noticed")),
      h("div", { class: "notice good" }, h("b", {}, n.teamName), " ", chip(n.carClass),
        h("div", {}, t("{reason} caught their eye. Expect an offer from them when the season ends.", { reason: capitalize(saved(n.reasonText, n.reason)) }))),
      h("div", { class: "modal-actions" }, h("button", { class: "btn", onclick: closeModal }, t("Nice"))),
    ]);
  }

  // What's new in 1.2, once: as soon as a career has mail to show it with (an updated career's
  // first open, or a new player's first counted race). After the opening animation.
  // A career's first race comes with its own tour, before it; this one waits until there's a result.
  const beforeFirstRace = data.career.pastSeasons.length === 0 && !season().rounds.some((r) => r.state === "Completed" || r.state === "Armed");
  const newHere = data.career.kind === "FactorySeat" || state.settings.tourSeen == null;
  const tour = beforeFirstRace && newHere && !tourSeen("first") ? firstRaceTour
    : !beforeFirstRace && state.settings.tourSeen !== TOUR && data.career.inbox.length > 0 ? startTour : null;
  if (tour && !tourRunning()) {
    const waitForIntro = () => (document.getElementById("intro") ? setTimeout(waitForIntro, 200) : setTimeout(tour, 400));
    waitForIntro();
  }

  // While this career is open, the app watches the results folder for it.
  call("watchCareer", { id }).catch(() => {});
  stopListening?.();
  const stopRound = onEvent("roundUpdate", (message) => {
    if (message.careerId === id && location.hash.includes(id)) announce(message.evaluation);
  });
  // A practice session was read: the briefing's pace advice changed.
  const stopPractice = onEvent("practiceRead", (message) => {
    if (message.careerId === id && location.hash.includes(id) && tab === "briefing") show("briefing");
  });
  // A companion app started the race weekend for the player (start-weekend.request).
  const stopStarted = onEvent("weekendStarted", (message) => {
    if (message.careerId === id && location.hash.includes(id)) weekendStarted();
  });
  stopListening = () => { stopRound(); stopPractice(); stopStarted(); };

  // Results written while the app was closed or another screen was open turn up on arrival.
  if (armed()) {
    call("checkRound", { id })
      .then((evaluation) => {
        // Practice run while the app was closed: redraw the briefing with it (the next check finds nothing new).
        if (evaluation.practiceChanged && tab === "briefing") return show("briefing");
        if (evaluation.status !== "Waiting" || wrongCarRace(evaluation)) announce(evaluation);
      })
      .catch(() => {});
  }

  /** 2.0: before a career's first race, where everything is and the one button that makes a race count. */
  function firstRaceTour() {
    if (tourRunning() || !location.hash.includes(id)) return;
    if (document.querySelector(".modal")) return setTimeout(firstRaceTour, 800);
    const sim = SIM_NAMES[nextRound()?.sim] ?? SIM_NAMES.Lmu;
    runTour([
      season().tryouts === "Pending" ? null : { before: async () => show("briefing"),
        target: () => document.querySelector(".car-strip"),
        title: t("Your seat"),
        text: t("Your car, your team, and what they expect from you this season. Meet the target and better teams call.") },
      { before: async () => show("briefing"),
        target: () => document.querySelector(".setup-head"),
        title: t("Set it up in the game"),
        text: t("These are the settings to copy into {sim}. Tick each one off as you go.", { sim }) },
      { target: () => document.querySelector(".start-weekend"),
        title: t("Press this first, every time"),
        text: t("Only what you finish after pressing this button counts. Then go and drive.") },
      { target: () => document.querySelectorAll("#tabs .tab")[TABS.findIndex((x) => x.id === "calendar")] ?? null,
        title: t("Your result finds its way back"),
        text: t("Leave Factory Seat open while you race, or open it again afterwards. It picks up your result, and the Calendar and Standings fill in.") },
      data.career.kind !== "FactorySeat" ? null : { before: async () => show("career"),
        target: () => document.querySelector(".ladder-step")?.closest(".card"),
        title: t("The ladder"),
        text: t("Four tiers, from Junior to Expert. Good seasons build your reputation, and the next step up can come in any of your sims. You're always asked before you switch.") },
    ].filter(Boolean), () => markTours("first", "home").then(() => { if (location.hash.includes(id)) show("briefing"); }));
  }

  function startTour() {
    if (tourRunning() || !location.hash.includes(id)) return;
    // A pop-up (a race found on opening) goes first; the tour waits for it to close.
    if (document.querySelector(".modal")) return setTimeout(startTour, 800);
    const tabButton = (tabId) => document.querySelectorAll("#tabs .tab")[TABS.findIndex((x) => x.id === tabId)] ?? null;
    // What's new in 1.3 first; a player who never saw 1.2's tour gets its steps after.
    const newIn13 = data.career.championshipOnly ? [] : [
      { before: async () => show("career"),
        target: () => document.querySelector(".loyalty, .loyalty-empty"),
        title: t("Loyalty"),
        text: inLmu()
          ? t("Every season with a make (or, in LMP3 and LMP2, a team) builds loyalty. How you leave a team matters: walking out on a deal costs some, a broken contract or a rival burns the bridge.")
          : t("Every season with a team builds loyalty. How you leave a team matters: walking out on a deal costs some, a broken contract or a rival burns the bridge.") },
      { target: () => document.querySelector(".team-card"),
        title: t("Your team"),
        text: inLmu()
          ? t("How your team is doing. Teams with the budget run IMSA beside the WEC, and your seat can come with both.")
          : t("How your team is doing: a team with money behind it can keep its best drivers and move up.") },
      { target: () => document.querySelector(".guide-button"),
        title: t("Career guide"),
        text: inLmu()
          ? t("Paths, the three doors to Hypercar, test days, IMSA and rivals: every rule, any time.")
          : t("How the ladder works, test days, loyalty and rivals: every rule, any time.") },
    ];
    const steps12 = state.settings.tourSeen === "1.2" ? [] : [
      { target: () => tabButton("inbox"),
        title: t("Your inbox"),
        text: t("After every race, your engineer, your team principal and the press send mail. The red count is what you haven't read.") },
      { before: async () => { openMessage = [...data.career.inbox].reverse().find((m) => m.kind === "Debrief")?.id ?? null; show("inbox"); },
        target: () => document.querySelector(".inbox-detail"),
        title: t("Your engineer's debrief"),
        text: t("Pace against the best AI, sector by sector, every stint, track limits and contacts. Read it before the next race.") },
      { before: async () => show("briefing"),
        target: () => document.querySelector(".race-ahead"),
        title: t("What's at stake"),
        text: t("Before each race: the championship maths, your record at this track, and what your practice says about AI Strength.") },
      { target: () => tabButton("calendar"),
        title: t("Full results"),
        text: t("Every counted round on the Calendar opens its full results, and a lap-by-lap analysis of your race.") },
    ];
    runTour([...newIn13, ...steps12], () => call("setPrefs", { tourSeen: TOUR }).then((s) => { if (s) state.settings = s; }).catch(() => {}));
  }

  // ---------- Your car, on every tab ----------

  // Before the first race the sim's name for the car isn't known yet, but its folder is.
  // rF2's name in results can be just the version ("Cup"), so the folder, when known, names it.
  function carName(carType, folder = null) {
    return (folder && cat.cars.find((c) => c.folder === folder)?.name)
      ?? cat.cars.find((c) => c.carTypes.includes(carType))?.name
      ?? (carType || t("Your car"));
  }

  /** 1.5.1: a round's championship (WEC, ELMS or null) and whether any livery of the car counts there. */
  function roundChampionship(round) {
    return round ? data.roundChampionships?.find((x) => x.number === round.number) ?? null : null;
  }

  /**
   * Where LMU's Race Weekend lists the car: at a WEC or ELMS round, that championship's newest season
   * (its twin's, as the Oreca has one per championship), else the newest season of each it races in.
   */
  function lmuSeason(car, round) {
    const info = cat.cars.find((c) => c.folder === car.folder) ?? cat.cars.find((c) => c.carTypes.includes(car.carType));
    const here = roundChampionship(round)?.championship;
    if (here && info?.seasons) {
      const listed = info.seasons[here] ? info
        : cat.cars.find((c) => c.class === info.class && c.seasons?.[here] && c.carTypes.some((x) => info.carTypes.includes(x)));
      if (!listed) return t("LMU doesn't list this car in the {championship}, so it can't race this layout.", { championship: here });
      return t("In LMU, pick it from the {season} season.", { season: `${here} ${Math.max(...listed.seasons[here])}` });
    }
    const where = Object.entries(info?.seasons ?? {}).map(([series, years]) => `${series} ${Math.max(...years)}`);
    return where.length ? t("In LMU, pick it from the {season} season.", { season: where.join(" / ") }) : "";
  }

  /** A car row's hint with the LMU season on a line of its own under it. */
  function withSeason(hint, car, round) {
    const version = car.folder && cat.cars.find((c) => c.folder === car.folder)?.version;
    const pick = version ? t("In the car list, pick the {version} version.", { version }) : null;
    const where = lmuSeason(car, round);
    return [hint, ...[pick, where].filter(Boolean).flatMap((x) => [h("br"), x])];
  }

  function carStrip() {
    const car = season().car;
    // Until the tryouts settle, the seat on file is only the backmarker's fallback.
    if (season().tryouts === "Pending") return h("div", { class: "car-strip" },
      h("span", { class: "lmu-path" }, t("Your car")),
      chip(car.carClass),
      h("span", { class: "muted" }, t("Your tryouts decide your team, car and number")),
      h("div", { class: "spacer" }),
      h("span", { class: "faint" }, t("Reputation {n}", { n: Math.round(data.career.reputation) })));
    const canChange = canChangeCar();
    return h("div", { class: "car-strip" },
      data.career.retiredAt ? h("span", { class: "faint" }, t("Retired")) : null,
      data.career.newGamePlus && !data.career.newGamePlus.endedAt ? h("span", { class: "ngp-chip" }, t("NG+")) : null,
      h("span", { class: "lmu-path" }, t("Your car")),
      chip(car.carClass),
      h("span", { class: "car-name" }, carName(car.carType, car.folder)),
      car.carNumber ? h("span", { class: "car-number" }, `#${car.carNumber}`) : null,
      h("span", { class: "muted" }, car.customTeam
        ? t("{team} · any number", { team: car.teamName || t("Custom team") })
        : car.carNumber
        ? car.teamName || ""
        : livery(teamName(), season().contract?.numbers)
          ?? (car.teamNamed ? t("{team} · any livery: your first race sets the number", { team: car.teamName }) : t("Any livery: your first race sets the number and team"))),
      h("div", { class: "spacer" }),
      h("span", { class: "faint" }, t("Target: {target}", { target: midSentence(target(season().contract?.targetPosition ?? 6)) })),
      season().contract?.seasonsLeft > 1 ? h("span", { class: "faint" }, t("Contracted through next season")) : null,
      data.career.championshipOnly ? h("span", { class: "faint" }, t("Championship only"))
        : h("span", { class: "faint" }, t("Reputation {n}", { n: Math.round(data.career.reputation) })),
      canChange ? h("button", { class: "btn ghost small", onclick: changeCar }, t("Change car")) : null);
  }

  function teamName() {
    return season().contract?.teamName || season().car.teamName;
  }

  // Only the first season's car can change, before its first round counts; after that the car comes with the seat.
  /** The car the armed round is raced in: a guest drive's, another series' or the season's. */
  function roundCar() {
    const round = armed();
    return round?.guestCar
      ?? (round?.seriesId ? season().series.find((s) => s.id === round.seriesId)?.car : null)
      ?? season().car;
  }

  function canChangeCar() {
    return data.career.pastSeasons.length === 0 && !season().tryouts && !season().rounds.some((r) => r.state === "Completed");
  }

  /** Before the first round counts, the car can still be swapped for another in the same class. */
  function changeCar() {
    const car = season().car;
    const owned = (pack) => pack === null || pack === "base" || data.career.ownedContent.includes(pack);
    const choices = cat.cars.filter((c) => c.class === car.carClass && c.installed && (c.sim === "Rf2" || owned(c.pack)));

    showModal([
      h("h2", {}, t("Change car")),
      h("p", { class: "muted" }, t("Pick the {class} car you'll race this season. Your number and team stay as they are.", { class: chip(car.carClass).textContent })),
      h("div", { class: "grid-3" }, choices.map((c) => h("div", {
        class: "card quiet clickable" + (c.carTypes.includes(car.carType) ? " selected" : ""),
        onclick: async () => {
          if (await attempt(call("changeCar", { id, carFolder: c.folder }))) {
            closeModal();
            toast(t("Your car is now the {name}.", { name: c.name }));
            show(tab);
          }
        },
      }, h("h3", {}, c.name)))),
      h("div", { class: "modal-actions" }, h("button", { class: "btn ghost", onclick: closeModal, "data-sound": "back" }, t("Cancel"))),
    ], { wide: true });
  }

  // ---------- Next race ----------

  function briefing() {
    if (data.career.retiredAt) return retiredBriefing();
    const round = nextRound();
    if (!round) return offSeason();
    if (round.test) return testBriefing(round);

    const track = tracks.get(round.trackFolder);
    const car = season().car;
    const fuel = round.fuelMultiplier > 1 ? `x${round.fuelMultiplier}` : lmu("Real");
    const tyres = round.tireMultiplier > 1 ? `x${round.tireMultiplier}` : lmu("Real");
    const isArmed = round.state === "Armed";
    const month = events.get(round.eventId)?.month ?? round.month;
    const map = mapFor(round);
    setBackdropTrack(map);

    const key = ticksKey(id, season().number, round.number);
    const ticks = loadTicks(key);
    const floor = round.floor;
    const weather = round.weather;
    const rf2 = round.sim === "Rf2";
    // Another sim's sprint: no pit plan, no LMU-only settings.
    const otherSim = round.sim === "Rf2" || round.sim === "RaceRoom";
    const opponents = round.sim === "RaceRoom" ? raceRoomOpponents(round, track, car) : null;
    const items = otherSim ? ["circuit", ...(round.layoutFile ? ["layout"] : []), "car", ...(rf2 || opponents ? ["opponents"] : []), "length", "rates"]
      : ["circuit", "layout", "car", "length", "fuel", "tyres", "start", "timeScale",
        ...(weather ? ["weather"] : []),
        ...(floor ? ["aiStrength", "aggression", ...(weather ? [] : ["weather"]), "damage", "failures", "rules"] : [])];
    const counter = h("span", { class: "faint" });
    const count = () => {
      counter.textContent = t("{done} of {total} set", { done: items.filter((x) => ticks.has(x)).length, total: items.length });
    };
    count();
    const tick = (item) => ({
      on: ticks.has(item),
      title: rf2 ? t("Tick it off once it's set in rFactor 2")
        : round.sim === "RaceRoom" ? t("Tick it off once it's set in RaceRoom") : t("Tick it off once it's set in LMU"),
      onToggle: (on) => { if (on) ticks.add(item); else ticks.delete(item); saveTicks(key, ticks); count(); },
    });

    put(view,
      h("div", { class: "hero" },
        h("div", { class: "hero-mark" }, t("Round {number}", { number: raceNumber(round) }), h("div", { class: "faint", style: { fontSize: "18px", marginTop: "4px" } },
          t("of {total}", { total: races(season()).length }) + (month ? " · " + monthName(month) : ""))),
        h("div", {},
          h("h1", { class: "hero-title" }, eventTitle(round)),
          h("div", { class: "hero-sub" }, [track?.location, COUNTRY[track?.country] ? t(COUNTRY[track.country]) : track?.country ? countryName(track.country) : null].filter(Boolean).join(", ")),
          h("div", { class: "hero-facts" },
            h("span", {}, round.trackCourse),
            otherSim && round.layoutFile ? h("span", {}, layoutName(round)) : null,
            track && lengthFits(round) ? h("span", {}, `${number(track.lengthKm, 3)} km`) : null,
            round.realDurationHours > 0 ? h("span", {}, t("Real race {hours}", { hours: hoursLabel(round.realDurationHours) })) : null,
            round.pointsWeight !== 1 && !round.guest ? h("span", {}, t("Points x{n}", { n: number(round.pointsWeight) })) : null)),
        map ? h("div", { class: "spacer" }) : null,
        map ? h("figure", { class: "hero-map" }, trackSvg(map), h("figcaption", {}, map.lap ? null : maps.attribution)) : null),
      switchBanner(roundSwitch(data.career, round)),
      inboxStrip(),
      lastCallStrip(),
      round.guest ? guestNotice(round) : firstRace(isArmed, round.sim),
      raceAhead(isArmed),
      h("div", { class: "grid-2", style: { gridTemplateColumns: "1.25fr 1fr", alignItems: "start" } },
        rf2 ? rf2Setup(round, track, car, tick, counter) : round.sim === "RaceRoom" ? raceRoomSetup(round, track, car, tick, counter, opponents) : h("div", {},
          h("div", { class: "row setup-head", style: { alignItems: "baseline", marginBottom: "14px" } },
            h("div", { class: "section-title", style: { margin: 0 } }, t("Set up in LMU")), h("div", { class: "spacer" }), counter),
          h("div", { class: "lmu-path" }, lmu("Circuit")),
          h("div", { class: "rows", style: { marginBottom: "16px" } },
            setting(lmu("Circuit"), track?.name ?? round.trackCourse, { big: true, tick: tick("circuit") }),
            setting(lmu("Layout"), layoutLmuName(round) ?? layoutName(round), { big: true, tick: tick("layout"), hint: calendarName(round) })),
          h("div", { class: "lmu-path" }, lmu("Car")),
          h("div", { class: "rows", style: { marginBottom: "16px" } }, round.guest ? guestCarRow(round, tick("car")) : carRow(car, tick("car"), round)),
          h("div", { class: "lmu-path" }, lmu("Event settings")),
          h("div", { class: "rows" },
            setting(lmu("Practice"), t("Optional"), { hint: t("Run as much or as little as you like. After you start the weekend, your engineer reads it for pace."), untickable: true }),
            setting(lmu("Qualifying"), t("Optional"), { hint: t("Skip it and LMU starts you from the back of the grid."), untickable: true }),
            setting(lmu("Race length"), [formatMinutes(round.raceMinutes), isArmed ? null
              : h("button", { class: "btn ghost small", style: { marginLeft: "10px" }, onclick: () => changeLength(round) }, t("Change"))],
              { big: true, tick: tick("length"), hint: RACE_LENGTHS.includes(round.raceMinutes) ? null : t("Drag the slider to it: LMU's arrows skip this length.") }),
            setting(lmu("Fuel Usage"), fuel, { big: true, hint: lmu("Event Settings › Advanced"), tick: tick("fuel") }),
            setting(lmu("Tyre Wear"), tyres, { big: true, hint: lmu("Event Settings › Advanced"), tick: tick("tyres") }),
            setting(lmu("Race start time"), round.startTime || lmu("Default"), { big: true, hint: lmu("Event Settings › Sessions"), tick: tick("start") }),
            setting(lmu("Time Scale"), round.timeScale > 1 ? `X${round.timeScale}` : lmu("Normal"), { big: true, hint: lmu("Event Settings › Advanced"), tick: tick("timeScale") })),
          weather ? weatherRows(weather, floor, tick) : null,
          floor ? floorRows(floor, tick, !!weather) : null),
        h("div", {},
          h("div", { class: "section-title" }, t("Race weekend")),
          weekendPanel(round, isArmed),
          // The pit plan is worked out from LMU's fuel and tyre settings; in rFactor 2 the strategy is the player's.
          otherSim ? null : h("div", { class: "row", style: { alignItems: "baseline", marginTop: "24px", marginBottom: "12px" } },
            h("div", { class: "section-title", style: { margin: 0 } }, state.features?.aiDriverSwaps ? t("Stint plan") : t("Pit plan")),
            h("div", { class: "spacer" }),
            isArmed || round.test ? null
              : h("button", { class: "btn ghost small", onclick: () => changeLength(round) }, t("More or fewer stops"))),
          otherSim ? null : state.features?.aiDriverSwaps ? stintPlan(round) : pitPlan(round),
          floor ? null : pacePanel(),
          sponsorPanel(),
          guestPanel(),
          testPanel())));
  }

  /** 2.0: an rFactor 2 round, set up in its single-player race weekend. */
  function rf2Setup(round, track, car, tick, counter) {
    return h("div", {},
      h("div", { class: "row setup-head", style: { alignItems: "baseline", marginBottom: "14px" } },
        h("div", { class: "section-title", style: { margin: 0 } }, t("Set up in rFactor 2")), h("div", { class: "spacer" }), counter),
      h("div", { class: "lmu-path" }, t("Select Track")),
      h("div", { class: "rows", style: { marginBottom: "16px" } },
        setting(t("Track"), track?.name ?? round.trackCourse, { big: true, tick: tick("circuit") }),
        round.layoutFile ? setting(t("Layout"), layoutName(round), { big: true, tick: tick("layout") }) : null),
      h("div", { class: "lmu-path" }, t("Select Car")),
      h("div", { class: "rows", style: { marginBottom: "16px" } }, carRow(car, tick("car"), round)),
      h("div", { class: "lmu-path" }, t("Edit Settings › Settings")),
      h("div", { class: "rows", style: { marginBottom: "16px" } },
        setting(t("Practice"), t("Optional"), { hint: t("Run as much or as little as you like. After you start the weekend, your engineer reads it for pace."), untickable: true }),
        setting(t("Qualifying"), t("Optional"), { hint: t("Turn it off and you start from the Grid Position set on the Race page, which is Random unless you change it."), untickable: true }),
        setting(t("Fuel Usage and Tire Wear"), "Normal", { big: true, hint: t("Leave both on Normal: real fuel use, real wear."), tick: tick("rates") }),
        setting(t("Opponent Filter"), t("Same class as you"), { big: true, hint: t("rFactor 2 usually sets this when you pick your car. Check that the Opponents list shows the cars you should be racing."), tick: tick("opponents") }),
        setting(t("AI Drivers"), t("Your choice"), { hint: t("As many as you like. AI Strength is on the same page."), untickable: true })),
      h("div", { class: "lmu-path" }, t("Edit Settings › Race")),
      h("div", { class: "rows" },
        round.raceLaps
          ? setting(t("Race Laps"), tn(round.raceLaps, "{n} lap", "{n} laps"), { big: true, hint: t("Set Finish Criteria to Laps first."), tick: tick("length") })
          : setting(t("Race Time"), formatMinutes(round.raceMinutes), { big: true, hint: t("Set Finish Criteria to Time first, or to the laps that come closest: your race time is what counts."), tick: tick("length") })));
  }

  /**
   * RaceRoom gives every AI its own driver only up to the car's liveries (and the layout's grid):
   * past that it repeats names, which Factory Seat can't tell apart.
   */
  function raceRoomOpponents(round, track, car) {
    const liveries = cat.cars.find((c) => c.sim === "RaceRoom" && c.folder === car.folder)?.liveries ?? 0;
    const grid = track?.layouts.find((l) => l.file === round.layoutFile)?.maxCars ?? 0;
    const cap = Math.min(liveries || Infinity, grid || Infinity) - 1;
    return Number.isFinite(cap) && cap > 0 ? cap : null;
  }

  /** 2.0: a RaceRoom round, set up in its single-player race. */
  function raceRoomSetup(round, track, car, tick, counter, opponents) {
    return h("div", {},
      h("div", { class: "row setup-head", style: { alignItems: "baseline", marginBottom: "14px" } },
        h("div", { class: "section-title", style: { margin: 0 } }, t("Set up in RaceRoom")), h("div", { class: "spacer" }), counter),
      h("div", { class: "lmu-path" }, t("Track")),
      h("div", { class: "rows", style: { marginBottom: "16px" } },
        setting(t("Track"), track?.name ?? round.trackCourse, { big: true, tick: tick("circuit") }),
        setting(t("Layout"), layoutName(round), { big: true, tick: tick("layout") })),
      h("div", { class: "lmu-path" }, t("Car")),
      h("div", { class: "rows", style: { marginBottom: "16px" } }, carRow(car, tick("car"), round)),
      h("div", { class: "lmu-path" }, t("Race Format › Sessions")),
      h("div", { class: "rows", style: { marginBottom: "16px" } },
        setting(t("Practice"), t("Optional"), { hint: t("Run as much or as little as you like. After you start the weekend, your engineer reads it for pace."), untickable: true }),
        setting(t("Qualifying"), t("Optional"), { hint: t("Skip it and you start from the Grid Position set on the same page, with no places gained to show."), untickable: true }),
        setting(t("Race 1"), formatMinutes(round.raceMinutes), { big: true, hint: t("Set Race Length Type to Minutes, or to the laps that come closest: your race time is what counts. Leave Race 2 off."), tick: tick("length") })),
      h("div", { class: "lmu-path" }, t("Race Format › Car")),
      h("div", { class: "rows", style: { marginBottom: "16px" } },
        setting(t("Tyre Wear and Fuel Use"), t("Off"), { big: true, hint: t("RaceRoom's usual setting. Leave both off."), tick: tick("rates") })),
      h("div", { class: "lmu-path" }, t("AI Opponents › Your Car Class")),
      h("div", { class: "rows" },
        opponents
          ? setting(t("Opponents"), t("Up to {n}", { n: opponents }), { big: true, hint: t("Same class as you. More than this and RaceRoom repeats drivers, and their results can't be told apart."), tick: tick("opponents") })
          : setting(t("Opponents"), t("Same class as you"), { hint: t("As many as you like."), untickable: true }),
        setting(t("AI Difficulty"), t("Your choice"), { hint: t("Adaptive matches the AI's pace to yours as you race. Fixed keeps it at the level you pick."), untickable: true })),
      h("div", { class: "notice", style: { marginTop: "16px" } },
        h("div", {}, t("RaceRoom only saves a result when the race finishes. Quit early and the round stays to be raced: run it again, or skip it."))));
  }

  /** Rounds of this season counted below the New Game+ floor. */
  function flaggedRounds() {
    return season().rounds.filter((r) => r.result?.floor?.flags.length).length;
  }

  /** What a New Game+ race cost reputation for: "2 penalties and a barrier DNF". */
  function costText(check) {
    const parts = [
      check.penalties ? (check.penalties === 1 ? t("a penalty") : t("{n} penalties", { n: check.penalties })) : null,
      check.disqualified ? t("a disqualification") : null,
      check.barrierDnf ? t("a barrier DNF") : null,
    ].filter(Boolean);
    return parts.length > 1 ? t("{list} and {last}", { list: parts.slice(0, -1).join(", "), last: parts.at(-1) }) : parts[0] ?? "";
  }

  /** The class a round was raced in, as the app names it. */
  function classLabel(round) {
    const carClass = (round.seriesId ? season().series.find((s) => s.id === round.seriesId)?.car : season().car)?.carClass ?? "";
    return CLASS_NAMES[carClass] ?? carClass;
  }

  /** Why a race fell below the floor, in a line. */
  function floorFlagText(flag, round) {
    const floor = round.floor ?? {};
    const check = round.result.floor;
    switch (flag) {
      case "DamageLow": return t("Damage was set below {n}%.", { n: floor.minDamage });
      case "Invulnerable": return t("The car was invulnerable.");
      case "FailuresOff": return t("Mechanical failures were off.");
      case "RatesLow": return t("Fuel or tire use was set below real.");
      case "StayedDry": return t("A wet round, but no car ran a lap on wet tires.");
      case "AiStrength": return t("LMU says AI Strength was {seen}%, not {n}%.", { seen: check.aiStrengthSeen, n: floor.aiStrength });
      case "Aggression": return t("AI aggression wasn't on High.");
      case "Pace": return t("No save or settings proved the AI Strength, and you beat the fastest AI in your class by {q}% in qualifying and {r}% in the race.", { q: number(check.qualifyingGap), r: number(check.raceGap) });
      default: return flag;
    }
  }

  /**
   * 1.5.1: the weather rolled for the weekend, to set in LMU's weather editor: five parts per
   * session. Only dry against rain is checked, and a miss is a note, not a lost race.
   */
  function weatherRows(weather, floor, tick) {
    const simple = weather.mode === "Simplified";
    const kind = (slots) => (isWet(slots[0].sky) ? t("Rain") : t("Dry"));
    const sessions = [[lmu("Practice"), weather.practice], [lmu("Qualifying"), weather.qualifying], [lmu("Race"), weather.race]];
    return [
      h("div", { class: "lmu-path", style: { marginTop: "16px" } }, lmu("Weather")),
      h("div", { class: "rows" },
        setting(lmu("Weather"), simple ? t("Dry or rain, by session") : t("Part by part"), { big: true, tick: tick("weather"),
          hint: simple
            ? t("Set your own weather for each session: any dry sky (Clear to Overcast) or any rain sky, in all five parts.")
            : t("Set your own weather for each session, part by part. The sky's kind counts (dry or rain); the temperature is the forecast's.") }),
        simple
          ? sessions.map(([label, slots]) => setting(label, kind(slots), { big: true }))
          : sessions.map(([label, slots]) => h("div", { class: "wx-session" }, h("div", { class: "label" }, label), weatherSlots(slots, data.fahrenheit))),
        floor?.wet ? h("div", { class: "faint", style: { fontSize: "12px", padding: "6px 2px" } },
          h("span", { class: "ngp-chip" }, t("NG+")), " ", t("A wet round: it counts as wet once a car runs a lap on wet tires.")) : null),
    ];
  }

  /** Why a race's weather didn't match the briefing, as a few lines: a note, the race counted. */
  function weatherNoticeBody(round) {
    const check = round.result.weather;
    const sessionName = { Practice: lmu("Practice"), Qualifying: lmu("Qualifying"), Race: lmu("Race") };
    return h("div", { class: "notice info" },
      h("b", {}, round.eventName),
      h("ul", { style: { margin: "6px 0 0", paddingLeft: "18px" } },
        check.notScripted ? h("li", {}, t("LMU's weather was on one of its presets, not the parts you set yourself.")) : null,
        check.misses.map((m) => h("li", {}, m.wantedWet
          ? t("{session}, part {n}: the forecast had rain, LMU had a dry sky.", { session: sessionName[m.session] ?? m.session, n: m.slot })
          : t("{session}, part {n}: the forecast was dry, LMU had rain.", { session: sessionName[m.session] ?? m.session, n: m.slot })))),
      h("div", { class: "faint", style: { marginTop: "6px" } }, t("The race counts as usual; the weather is a note.")));
  }

  /** New Game+: what this round must be raced at. Factory Seat checks it when the result comes in. */
  function floorRows(floor, tick, hasWeather) {
    return [
      h("div", { class: "lmu-path", style: { marginTop: "16px" } }, h("span", { class: "ngp-chip" }, t("NG+")), " ", t("The floor"),
        flaggedRounds() ? h("span", { class: "faint" }, " · ", t("{n} of {max} rounds below it this season", { n: flaggedRounds(), max: 3 })) : null),
      h("div", { class: "rows" },
        setting(t("AI Strength"), `${floor.aiStrength}%`, { big: true, hint: t("Exactly this: set before you start the weekend."), tick: tick("aiStrength") }),
        setting(t("AI Aggression"), t("High"), { big: true, tick: tick("aggression") }),
        hasWeather ? null : setting(t("Weather"), floor.wet ? t("Rain") : t("Your choice"), { big: true,
          hint: floor.wet ? t("A wet round: set rain for the race. It counts as wet once a car runs a lap on wet tires.") : null, tick: tick("weather") }),
        setting(t("Damage"), t("{n}% or more", { n: floor.minDamage }), { big: true, hint: t("Never invulnerable."), tick: tick("damage") }),
        setting(t("Mechanical failures"), t("Normal or more"), { big: true, tick: tick("failures") }),
        setting(t("Rules"), t("On"), { big: true, hint: t("Penalties and track limits apply, and cost reputation."), tick: tick("rules") })),
    ];
  }

  function testPanel() {
    const offers = season().testOffers ?? [];
    if (!data.canSignSponsors || !offers.length) return null;
    const accepted = offers.filter((o) => o.accepted);
    return [
      h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Test days")),
      h("div", { class: "notice info" },
        h("b", {}, accepted.length
          ? tn(accepted.length, "{n} test day in your calendar", "{n} test days in your calendar")
          : tn(offers.length, "{n} team wants to try you out", "{n} teams want to try you out")),
        h("div", {}, t("A practice session in their car before the season starts. Impress them and they call when it's over.")),
        h("div", { style: { marginTop: "8px" } }, h("button", { class: "btn ghost small", onclick: openTests }, accepted.length ? t("Change") : t("See offers")))),
    ];
  }

  function openTests() {
    const offers = season().testOffers ?? [];
    showModal([
      h("h2", {}, t("Test days")),
      h("p", { class: "muted" }, t("Say yes and the test goes in your calendar ahead of round 1. It counts for no championship, and starting it doesn't start your season.")),
      h("div", { class: "stack" }, offers.map((o) => {
        const car = cat.cars.find((c) => c.folder === o.carFolder);
        const venue = events.get(o.venueEventId);
        const where = tracks.get(venue?.folder)?.name ?? venue?.name ?? "";
        const accept = async () => {
          const updated = await attempt(call("acceptTest", { id, offerId: o.id }));
          if (!updated) return;
          data = updated;
          toast(t("Test day with {team} is in your calendar.", { team: o.teamName }));
          openTests();
        };
        const withdraw = async () => {
          const updated = await attempt(call("withdrawTest", { id, offerId: o.id }));
          if (updated) { data = updated; openTests(); }
        };
        // 2.0: crossing over is changing discipline; LMU's careers cross between its two roads.
        const discipline = (c) => data.classes?.[c]?.discipline;
        const crossover = data.road
          ? discipline(o.carClass) != null && discipline(o.carClass) !== data.road.discipline
          : !ladderFor(data.career).includes(o.carClass);
        // A test that's been run keeps its result: no withdrawing it.
        const done = season().rounds.some((r) => r.test && r.test.teamName === o.teamName && r.test.carClass === o.carClass && r.state === "Completed");
        return h("div", { class: "card quiet offer promotion" + (o.accepted ? " selected" : "") },
          h("div", { class: "row" },
            h("span", { class: "offer-kind" }, o.development ? t("Development driver") : crossover ? t("Crossover test") : t("Test day")),
            chip(o.carClass),
            simTag(o.carClass),
            h("div", { class: "spacer" }),
            h("span", { class: "faint" }, tierName(o.tier))),
          h("h3", { style: { margin: "8px 0 4px" } }, o.teamName),
          h("div", { class: "muted" }, [car?.name, where].filter(Boolean).join(" · ")),
          o.development ? h("div", { class: "faint", style: { fontSize: "12px", marginTop: "4px" } },
            t("Written into your contract: a day in the car a class up.")) : crossover ? h("div", { class: "faint", style: { fontSize: "12px", marginTop: "4px" } },
            data.road ? t("A team from another kind of racing. Impress them and a seat there opens up.")
              : t("A team from the other road. Impress them and a seat there opens up.")) : null,
          h("div", { class: "row", style: { marginTop: "10px" } },
            h("div", { class: "spacer" }),
            done
              ? h("span", { class: "faint" }, t("Completed"))
              : o.accepted
                ? h("button", { class: "btn ghost small", onclick: withdraw }, t("Withdraw"))
                : h("button", { class: "btn small", "data-sound": "confirm", onclick: accept }, t("Accept"))));
      })),
      h("div", { class: "modal-actions" },
        h("button", { class: "btn ghost", onclick: () => { closeModal(); show("briefing"); }, "data-sound": "back" }, t("Done"))),
    ], { wide: true });
  }

  /** A test day: practice laps in another team's car, against the fastest AI lap in class. */
  function testBriefing(round) {
    const test = round.test;
    const track = tracks.get(round.trackFolder);
    const isArmed = round.state === "Armed";
    const map = mapFor(round);
    setBackdropTrack(map);
    const share = number(test.passShare * 100, 1);
    const practice = round.practice;
    // LMU's own menu words only fit an LMU test day; the other sims get plain ones.
    const inLmuSim = round.sim !== "Rf2" && round.sim !== "RaceRoom";
    const menu = (word) => inLmuSim ? lmu(word) : t(word);
    // In the test's own sim's colors: it's often not the season's.
    setSim(round.sim);

    const key = `${ticksKey(id, season().number, round.number)}:test`;
    const ticks = loadTicks(key);
    const weather = inLmuSim ? round.weather : null;
    const items = ["circuit", "layout", "car", "laps", "opponents", ...(weather ? ["weather"] : [])];
    const counter = h("span", { class: "faint" });
    const count = () => {
      counter.textContent = t("{done} of {total} set", { done: items.filter((x) => ticks.has(x)).length, total: items.length });
    };
    count();
    const tick = (item) => ({
      on: ticks.has(item),
      title: round.sim === "Rf2" ? t("Tick it off once it's set in rFactor 2")
        : round.sim === "RaceRoom" ? t("Tick it off once it's set in RaceRoom") : t("Tick it off once it's set in LMU"),
      onToggle: (on) => { if (on) ticks.add(item); else ticks.delete(item); saveTicks(key, ticks); count(); },
    });
    const next = season().rounds.find((r) => !r.guest && r.state === "Upcoming");
    const stepUp = data.career.earlyOffers?.find((o) => o.id === test.offerId)?.kind === "Promotion";

    put(view,
      h("div", { class: "hero" },
        h("div", { class: "hero-mark" }, test.tryout ? t("Tryout") : t("Test day")),
        h("div", {},
          h("h1", { class: "hero-title" }, test.teamName),
          h("div", { class: "hero-sub" }, round.trackCourse),
          h("div", { class: "hero-facts" }, h("span", {}, layoutName(round)), track && lengthFits(round) ? h("span", {}, `${number(track.lengthKm, 3)} km`) : null)),
        map ? h("div", { class: "spacer" }) : null,
        map ? h("figure", { class: "hero-map" }, trackSvg(map), h("figcaption", {}, map.lap ? null : maps.attribution)) : null),
      switchBanner(roundSwitch(data.career, round)),
      test.tryout ? null : testBanner(round, next ? eventTitle(next) : null),
      inboxStrip(),
      h("div", { class: "notice info", style: { marginBottom: "24px" } },
        h("b", {}, t("They want to see what you can do")),
        stepUp ? h("div", {}, t("{team} races {class} in {sim}: a step up from where you are.", { team: test.teamName, class: className(test.carClass), sim: SIM_NAMES[round.sim] ?? SIM_NAMES.Lmu })) : null,
        !test.tryout && (test.reasonText || test.reason) ? h("div", {}, t("What caught their eye: {reason}.", { reason: saved(test.reasonText, test.reason) })) : null,
        test.tryout
          ? h("div", {}, t("Run at least {n} laps in practice in their car, with AI in the session. Get within {share}% of the fastest AI lap in class to impress them. Once every tryout is done, the best team you impressed signs you for season 1.",
            { n: test.minLaps, share }))
          : test.offerId
          ? h("div", {}, t("They've offered you a seat for next season. Run at least {n} laps in practice in their car, with AI in the session. Get within {share}% of the fastest AI lap in class and they'll improve the offer a step. Fall short and the offer stands as it is.",
            { n: test.minLaps, share }))
          : h("div", {}, t("Run at least {n} laps in practice in their car, with AI in the session. Get within {share}% of the fastest AI lap in class and they'll call when the season's over. Fall short and nothing's lost.",
            { n: test.minLaps, share })),
        test.tryout ? h("div", { class: "muted" }, t("It isn't a race: it counts for no championship, and nothing else in your season moves.")) : null),
      h("div", { class: "grid-2", style: { gridTemplateColumns: "1.25fr 1fr", alignItems: "start" } },
        h("div", {},
          h("div", { class: "row setup-head", style: { alignItems: "baseline", marginBottom: "14px" } },
            h("div", { class: "section-title", style: { margin: 0 } }, round.sim === "Rf2" ? t("Set up in rFactor 2") : round.sim === "RaceRoom" ? t("Set up in RaceRoom") : t("Set up in LMU")),
            h("div", { class: "spacer" }), counter),
          h("div", { class: "lmu-path" }, inLmuSim ? lmu("Circuit") : round.sim === "Rf2" ? t("Select Track") : t("Track")),
          h("div", { class: "rows", style: { marginBottom: "16px" } },
            setting(inLmuSim ? lmu("Circuit") : t("Track"), track?.name ?? round.trackCourse, { big: true, tick: tick("circuit") }),
            setting(menu("Layout"), (inLmuSim ? layoutLmuName(round) : null) ?? layoutName(round), { big: true, tick: tick("layout"), hint: calendarName(round) })),
          h("div", { class: "lmu-path" }, round.sim === "Rf2" ? t("Select Car") : menu("Car")),
          h("div", { class: "rows", style: { marginBottom: "16px" } }, guestCarRow(round, tick("car"))),
          h("div", { class: "lmu-path" }, inLmuSim ? lmu("Event settings") : round.sim === "Rf2" ? t("Edit Settings › Settings") : t("Race Format › Sessions")),
          h("div", { class: "rows" },
            setting(menu("Practice"), tn(test.minLaps, "{n} lap or more", "{n} laps or more"), { big: true, tick: tick("laps"),
              hint: t("Give yourself enough time for that many full laps.") }),
            setting(round.sim === "RaceRoom" ? t("Opponents") : round.sim === "Rf2" ? t("AI Drivers") : t("AI cars"), t("In your class"), { big: true, tick: tick("opponents"),
              hint: t("They have to be in practice with you: their fastest lap is the one to get close to.") }),
            setting(round.sim === "RaceRoom" ? t("AI Difficulty") : inLmuSim ? lmu("AI Strength") : t("AI Strength"), t("As you race them"), { hint: t("Keep it where it gives you a fair fight."), untickable: true }),
            setting(menu("Qualifying"), t("Not needed"), { untickable: true }),
            setting(menu("Race"), t("Not needed"), { untickable: true })),
          weather ? [
            h("div", { class: "lmu-path", style: { marginTop: "16px" } }, lmu("Weather")),
            h("div", { class: "rows" }, weather.mode === "Simplified"
              ? setting(lmu("Practice"), isWet(weather.practice[0].sky) ? t("Rain") : t("Dry"), { big: true, tick: tick("weather"),
                hint: t("Any dry sky (Clear to Overcast) or any rain sky, in all five parts.") })
              : [setting(lmu("Practice"), t("Part by part"), { big: true, tick: tick("weather") }), weatherSlots(weather.practice, data.fahrenheit)])] : null),
        h("div", {},
          h("div", { class: "section-title" }, test.tryout ? t("Tryout") : t("Test day")),
          weekendPanel(round, isArmed),
          practice ? h("div", { class: "card quiet", style: { marginTop: "16px" } },
            h("div", { class: "rows" },
              setting(t("Laps"), `${practice.laps} / ${test.minLaps}`, { big: true }),
              setting(t("Your best"), lapTime(practice.playerBest), { big: true }),
              practice.aiBest ? setting(t("Fastest AI"), lapTime(practice.aiBest), { big: true, hint: practice.aiBestDriver }) : null)) : null)));
  }

  /** Until a career's first race counts: the app plans the race, the player sets it up and drives it in LMU. */
  function firstRace(isArmed, sim = "Lmu") {
    const key = `intro:${id}`;
    const hidden = (() => { try { return localStorage.getItem(key) === "hidden"; } catch { return false; } })();
    if (hidden || !canChangeCar()) return null;

    const card = h("div", { class: "card quiet", style: { marginBottom: "24px" } },
      h("div", { class: "row", style: { marginBottom: "6px" } },
        h("h3", {}, t("Your first race in 3 steps")),
        h("div", { class: "spacer" }),
        h("button", { class: "btn ghost small", onclick: () => {
          try { localStorage.setItem(key, "hidden"); } catch { /* shown again next time */ }
          card.remove();
        } }, t("Got it"))),
      h("div", { class: "grid-3" },
        [
          [isArmed ? "✓" : 1, t("Start the race weekend"), t("Press {button} on the right. Only races that finish after that count.", { button: t("Start race weekend") })],
          sim === "Rf2"
            ? [2, t("Set it up in rFactor 2 yourself"), t("Factory Seat doesn't change the game. In rFactor 2, go to Race, then Singleplayer, and pick the track, car and settings listed below, and tick each one off.")]
            : sim === "RaceRoom"
            ? [2, t("Set it up in RaceRoom yourself"), t("Factory Seat doesn't change the game. In RaceRoom, go to Drive, then Single Race, and pick the track, car and settings listed below, and tick each one off.")]
            : [2, t("Set it up in LMU yourself"), t("Factory Seat doesn't change the game. In LMU's {mode}, pick the circuit, car and settings listed below, and tick each one off.", { mode: lmu("Race Weekend") })],
          sim !== "Lmu"
            ? [3, t("Race, and leave this app open"), t("When the race ends, the result pops up here.")]
            : [3, t("Race, and leave this app open"), t("When the race ends, the result pops up here. Long race? Save it in LMU and finish it another day.")],
        ].map(([n, title, text]) => h("div", { class: "checklist-step" },
          h("div", { class: "n" }, n), h("div", {}, h("b", {}, title), h("div", { class: "muted" }, text))))));
    return card;
  }

  function carRow(car, tick, round) {
    const numbers = season().contract?.numbers ?? [];
    const name = data.carName || carName(car.carType, car.folder);
    if (car.customTeam) {
      return setting(name, t("Custom team"), { big: true, tick,
        hint: withSeason(t("Your {team} car, any number you like (last raced as #{n}).", { team: car.teamName || t("custom team"), n: car.carNumber }), car, round) });
    }
    if (roundChampionship(round)?.anyLivery) {
      // 1.5.1: the number is on the other championship's grid, not this one's.
      const here = roundChampionship(round).championship;
      return setting(name, t("Any livery"), { big: true, tick,
        hint: withSeason(car.carNumber
          ? t("Your #{n} isn't on the {championship} grid: any livery of this car counts here, and your number stays #{n}.", { n: car.carNumber, championship: here })
          : t("Your number comes from the other championship's grid: any livery of this car counts here.", {}), car, round) });
    }
    if (car.carNumber) {
      return setting(name, `#${car.carNumber}`, { big: true, tick,
        hint: withSeason(car.teamName ? t("Racing for {team}", { team: car.teamName }) : t("Same number as your last race"), car, round) });
    }
    return setting(name, numbers.length ? carNumbers(numbers) : t("Any livery"), { big: true, tick,
      hint: withSeason(numbers.length
        ? t("Pick the {team} livery. Your first race sets your number for the season.", { team: teamName() })
        : car.teamNamed
        ? t("Pick any livery for this car. You race for {team} whatever it says; your first race sets your number for the season.", { team: car.teamName })
        : t("Pick any livery for this car. Your first race sets your number and team for the season."), car, round) });
  }

  /** A guest drive is in the guest team's car, not the season's. */
  function guestCarRow(round, tick) {
    const car = round.guestCar;
    const numbers = round.guestNumbers ?? [];
    const value = car.carNumber ? `#${car.carNumber}` : numbers.length ? carNumbers(numbers) : t("Any livery");
    return setting(carName(car.carType, car.folder), value, { big: true, tick,
      hint: withSeason(numbers.length || car.carNumber ? t("Pick the {team} livery.", { team: car.teamName }) : round.test ? t("Any livery: you're testing for {team}.", { team: car.teamName }) : t("Any livery: you're guesting for {team}.", { team: car.teamName }), car, round) });
  }

  function guestNotice(round) {
    const car = round.guestCar;
    return h("div", { class: "notice info", style: { marginBottom: "24px" } },
      h("b", {}, t("Guest drive")), " ", chip(car.carClass),
      h("div", {}, t("A one-off for {team} in their {car}.", { team: car.teamName, car: carName(car.carType, car.folder) }), " ",
        t("It doesn't count for the championship or your sponsors' deals, but a good result builds your reputation.")));
  }

  /** "LMP3 · Le Mans Ultimate / rFactor 2": each class once, with every sim that has it. */
  function classesBySim(classes) {
    const sims = new Map();
    for (const c of classes) {
      const name = className(c).replace(/^rF2 /, "");
      sims.set(name, [...(sims.get(name) ?? []), SIM_NAMES[simOf(c)] ?? SIM_NAMES.Lmu]);
    }
    return [...sims].map(([name, where]) => `${name} · ${[...new Set(where)].join(" / ")}`).join(", ");
  }

  /**
   * How the player's pace compares with the AI's here, and what to do about AI Strength: from
   * practice this weekend, else earlier races at this track, else the season's recent rounds.
   */
  function pacePanel() {
    const pace = data.pace;
    const here = data.preparation?.pace;
    if (!here && !pace?.last) return null;
    const s = (gap) => number(Math.abs(gap), 1);
    // RaceRoom calls it AI Difficulty; LMU and rFactor 2 call it AI Strength.
    const sim = nextRound()?.sim ?? "Lmu";
    const advice = (sim === "RaceRoom" ? {
      TooEasy: [t("The AI is too easy"), t("Raise AI Difficulty a few points in RaceRoom before the next race. On Adaptive, it catches up to you by itself."), ""],
      BitEasy: [t("The AI is a bit easy"), t("A notch more AI Difficulty would make it a fight."), ""],
      Matched: [t("About right"), t("You and the AI are well matched. Leave AI Difficulty where it is."), "good"],
      TooHard: [t("The AI is too quick"), t("Lower AI Difficulty a few points, or get some practice laps in."), ""],
      BitHard: [t("The AI is a bit quick"), t("A notch less AI Difficulty, or run a practice to learn the track."), ""],
    } : {
      TooEasy: [t("The AI is too easy"), sim === "Rf2"
        ? t("Raise AI Strength a few points in rFactor 2 before the next race.")
        : t("Raise Opponent Difficulty a few points in LMU's Race Weekend settings before the next race."), ""],
      BitEasy: [t("The AI is a bit easy"), t("A notch more AI Strength would make it a fight."), ""],
      Matched: [t("About right"), t("You and the AI are well matched. Leave AI Strength where it is."), "good"],
      TooHard: [t("The AI is too quick"), t("Lower AI Strength a few points, or get some practice laps in."), ""],
      BitHard: [t("The AI is a bit quick"), t("A notch less AI Strength, or run a practice to learn the track."), ""],
    })[here?.advice ?? pace.advice];
    const quicker = (here?.gap ?? pace.recentGap) <= 0;
    const basis = !here || here.source === "Season"
      ? [
        pace.last ? h("div", {}, pace.last.gap <= 0
          ? t("{event}: your best lap was {s} s quicker than the fastest AI in class.", { event: eventTitle({ sim, eventName: pace.last.eventName }), s: s(pace.last.gap) })
          : t("{event}: your best lap was {s} s slower than the fastest AI in class.", { event: eventTitle({ sim, eventName: pace.last.eventName }), s: s(pace.last.gap) })) : null,
        pace.recentRounds > 1
          ? h("div", { class: "muted" }, pace.recentGap <= 0
            ? t("Last {n} rounds: {s} s a lap quicker on average.", { n: pace.recentRounds, s: s(pace.recentGap) })
            : t("Last {n} rounds: {s} s a lap slower on average.", { n: pace.recentRounds, s: s(pace.recentGap) })) : null,
        here && here.advice !== "Matched" ? h("div", { class: "muted" }, t("Your first race at this track in this class, so only a small change.")) : null,
      ]
      : here.source === "Practice"
      ? h("div", {}, quicker
        ? t("In practice your best lap was {s} s quicker than the fastest AI in class.", { s: s(here.gap) })
        : t("In practice your best lap was {s} s slower than the fastest AI in class.", { s: s(here.gap) }))
      : here.visits === 1 && here.measuredAt != null
      ? h("div", {}, quicker
        ? t("Last time here you ran AI Strength {level} and were {s} s a lap quicker than the fastest AI.", { level: here.measuredAt, s: s(here.gap) })
        : t("Last time here you ran AI Strength {level} and were {s} s a lap slower than the fastest AI.", { level: here.measuredAt, s: s(here.gap) }))
      : h("div", {}, quicker
        ? tn(here.visits, "Last time here you were {s} s a lap quicker than the fastest AI.", "Your {n} races here: {s} s a lap quicker than the fastest AI, the latest counting most.", { s: s(here.gap) })
        : tn(here.visits, "Last time here you were {s} s a lap slower than the fastest AI.", "Your {n} races here: {s} s a lap slower than the fastest AI, the latest counting most.", { s: s(here.gap) }));
    // 1.5: a number to set, from the level LMU last wrote (Settings.JSON is saved when LMU closes).
    const level = here?.strength;
    const target = here?.suggested;
    const todo = target == null
      ? advice[1]
      : level == null
      ? t("Set AI Strength to {n} in LMU's Race Weekend settings.", { n: target })
      : target === level && level >= 105 && /Easy$/.test(here.advice)
      ? t("You're on AI Strength {level}, LMU's top setting. The AI can't go any quicker.", { level })
      : target === level
      ? t("You're on AI Strength {level}. Leave it there.", { level })
      : t("You're on AI Strength {level}. Try {n}.", { level, n: target });
    return [
      h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Pace check")),
      h("div", { class: `notice ${advice[2]}` },
        h("b", {}, advice[0]),
        basis,
        h("div", { class: "muted", style: { marginTop: "4px" } }, todo),
        level != null ? h("div", { class: "muted small" }, t("LMU saves AI Strength when it closes, so this is the level it had last time.")) : null),
    ];
  }

  /** Above the checklist: what's riding on the race, and how ready the player is for this track. */
  function raceAhead(isArmed) {
    const prep = data.preparation;
    if (!prep) return null;
    const history = prep.history;
    const practice = prep.practice;
    const best = (values) => values.filter((v) => v != null).sort((a, b) => a - b)[0];
    const bestFinish = best(history.map((v) => v.finish));
    const bestLap = best(history.map((v) => v.bestLap));
    const last = history[0];
    const finishText = (v) => (v.finish ? t("P{n}", { n: v.finish }) : { Dnf: t("DNF"), Dq: t("DQ") }[v.status] ?? t("NC"));

    const stakes = prep.stakes && h("div", {},
      h("div", { class: "section-title" }, t("What's at stake")),
      h("div", { class: "card quiet stakes" }, prep.stakes.lines.map((line) => h("p", {}, t(line)))));

    const ready = h("div", {},
      h("div", { class: "section-title" }, t("Preparation")),
      h("div", { class: "card quiet stakes" },
        history.length
          ? [
            h("div", { class: "debrief-facts", style: { borderTop: "none", paddingTop: 0 } },
              h("div", { class: "debrief-fact" }, h("div", { class: "faint" }, t("Races here")), h("b", {}, history.length)),
              h("div", { class: "debrief-fact" }, h("div", { class: "faint" }, t("Best finish")), h("b", {}, bestFinish ? t("P{n}", { n: bestFinish }) : "–")),
              h("div", { class: "debrief-fact" }, h("div", { class: "faint" }, t("Best lap")), h("b", {}, lapTime(bestLap)))),
            h("p", { class: "muted" }, t("Last time: {event}, season {season}, {finish}.", { event: last.eventName, season: last.season, finish: finishText(last) })),
          ]
          : h("p", {}, t("Your first race here in this class.")),
        practice
          ? [
            h("p", {}, tn(practice.sessions, "Practice: {laps} laps. Your best {mine}, the fastest AI {ai}.", "Practice ({n} sessions): {laps} laps. Your best {mine}, the fastest AI {ai}.",
              { laps: practice.laps, mine: lapTime(practice.playerBest), ai: lapTime(practice.aiBest) })),
            practice.targetLap ? h("p", { class: "muted" }, t("Your engineer's target for the race: {lap}.", { lap: lapTime(practice.targetLap) })) : null,
          ]
          : h("p", { class: "faint" }, isArmed
            ? t("Run a practice now and your engineer reads it for pace.")
            : t("Start the weekend first: practice after that is read for pace."))));

    return h("div", { class: "grid-2 race-ahead", style: { gridTemplateColumns: stakes ? "1fr 1fr" : "1fr", alignItems: "start", marginBottom: "24px" } }, stakes, ready);
  }

  /** You drive every lap; Fuel Usage puts the stops where the real race's would fall. */
  function pitPlan(round) {
    const stint = Math.round(round.raceMinutes / round.stints);
    const stops = round.stints - 1;
    const fuel = round.fuelMultiplier > 1 ? "x" + round.fuelMultiplier : lmu("Real");
    const time = formatMinutes(stint);
    const steps = stops === 0 ? [
      [t("Start on a full tank"), t("Pit stop not required: a full tank lasts the race at Fuel Usage {fuel}. The AI won't stop either.", { fuel })],
      [t("To the flag"), t("One stint, about {time}.", { time })],
    ] : [
      [t("Start"), t("First stint, about {time}.", { time })],
      stops === 1
        ? [t("Pit around halfway"), t("A tank won't reach the flag at Fuel Usage {fuel}, so plan one stop for fuel and tires.", { fuel })]
        : [t("Pit about every {time}", { time }), t("{stops} stops for fuel and tires at Fuel Usage {fuel}.", { stops, fuel })],
      [t("To the flag"), t("Last stint, about {time}.", { time })],
    ];

    return h("div", { class: "card quiet" },
      steps.map(([title, text], i) => h("div", { class: "checklist-step" },
        h("div", { class: "n" }, i + 1), h("div", {}, h("b", {}, title), h("div", { class: "muted" }, text)))),
      h("div", { class: "faint", style: { marginTop: "10px", fontSize: "12px" } },
        round.raceMinutes >= 180
          ? t("Long one? Save it in LMU during a pit stop and finish it another time. The app waits for the finished race.")
          : t("Your teammate shares whatever the car scores.")));
  }

  // Driver swap stint plan, for when LMU supports handing the car to an AI teammate (Features.AiDriverSwaps).
  function stintPlan(round) {
    const teammate = season().teammate || t("Your teammate");
    const minShare = Math.round(round.minimumDriveShare * 100);
    const minMinutes = Math.ceil(round.minimumDriveShare * round.raceMinutes);

    const steps = [];
    if (round.stints <= 2) {
      const half = Math.round(round.raceMinutes / 2);
      steps.push([t("You start"), t("About {time}.", { time: formatMinutes(half) })]);
      steps.push([t("Pit and swap"), t("Around halfway. The fuel stop and the driver change are the same stop: press I for AI control to hand over.")]);
      steps.push([t("{teammate} finishes", { teammate }), t("Press I again any time to take the car back.")]);
    } else {
      const stint = Math.round(round.raceMinutes / round.stints);
      for (let i = 0; i < round.stints; i++) {
        steps.push([i % 2 === 0 ? t("Stint {n}: you", { n: i + 1 }) : t("Stint {n}: {teammate}", { n: i + 1, teammate }),
          t("About {time}", { time: formatMinutes(stint) })]);
      }
    }

    return h("div", { class: "card quiet" },
      steps.map(([title, text], i) => h("div", { class: "checklist-step" },
        h("div", { class: "n" }, i + 1), h("div", {}, h("b", {}, title), h("div", { class: "muted" }, text)))),
      h("div", { class: "faint", style: { marginTop: "10px", fontSize: "12px" } },
        t("To score, drive at least {n}% of the laps (about {time}).", { n: minShare, time: formatMinutes(minMinutes) })));
  }

  function weekendPanel(round, isArmed) {
    const panel = h("div", { class: "stack" });

    if (!isArmed) {
      put(panel,
        h("div", { class: "muted" }, round.test
          ? t("Start the test day here first, then run your laps in {sim}. Only laps after this point count.", { sim: SIM_NAMES[round.sim] ?? SIM_NAMES.Lmu })
          : round.sim === "Rf2"
          ? t("Start the weekend here first, then set it up in rFactor 2. Only races after this point count, so a test drive or an online race never does.")
          : round.sim === "RaceRoom"
          ? t("Start the weekend here first, then set it up in RaceRoom. Only races after this point count, so a test drive or an online race never does.")
          : t("Start the weekend here first, then set it up in LMU. Only races after this point count, so a test drive or an online race never does.")),
        h("div", { class: "row", style: { flexWrap: "wrap" } },
          h("button", { class: "btn start-weekend", "data-sound": "confirm", onclick: arm }, round.test ? t("Start the test day") : t("Start race weekend")),
          h("div", { class: "spacer" }),
          h("button", { class: "btn ghost small", onclick: skip }, round.test ? t("Skip the test") : t("Skip round"))));
      return panel;
    }

    const results = h("div", { class: "stack" });
    weekendResults = results;
    put(panel,
      h("div", { class: "notice info" }, h("b", {}, t("Weekend started")),
        h("div", {}, round.test
          ? (round.sim === "Rf2"
            ? t("Started {date}. Run your laps in practice in rFactor 2 and leave this app open: it reads them when the session ends.", { date: dateTime(round.armedAt) })
            : round.sim === "RaceRoom"
            ? t("Started {date}. Run your laps in practice in RaceRoom and leave this app open: it reads them when the session ends.", { date: dateTime(round.armedAt) })
            : t("Started {date}. Run your laps in practice in LMU and leave this app open: it reads them when the session ends.", { date: dateTime(round.armedAt) }))
          : round.sim === "Rf2"
            ? t("Started {date}. Go race in rFactor 2 and leave this app open in the background: it watches for your results and pops up when the race ends.", { date: dateTime(round.armedAt) })
            : round.sim === "RaceRoom"
            ? t("Started {date}. Go race in RaceRoom and leave this app open in the background: it watches for your results and pops up when the race ends.", { date: dateTime(round.armedAt) })
            : t("Started {date}. Go race in LMU and leave this app open in the background: it watches for your results and pops up when the race ends.", { date: dateTime(round.armedAt) }))),
      h("div", { class: "row" },
        h("button", { class: "btn ghost", onclick: () => check(results) }, t("Check now")),
        h("div", { class: "spacer" }),
        h("button", { class: "btn ghost small", onclick: disarm }, t("Cancel weekend"))),
      results);
    return panel;
  }

  // ---------- Sponsors ----------

  function sponsorInfo(sponsorId) {
    return cat.sponsors.find((s) => s.id === sponsorId) ?? (state.settings.customSponsors ?? []).find((s) => s.id === sponsorId);
  }

  /** "Backer", "Livery idea · Detroit", "Your livery" or "Your brand": what kind of sponsor is calling. */
  function sponsorKind(sponsorId) {
    if (sponsorId.startsWith("own-")) return t("Your brand");
    const s = sponsorInfo(sponsorId);
    if (s?.kind === "local") return t("Local · {region}", { region: s.region });
    if (!s || s.kind !== "mashup") return t("Backer");
    return state.settings.builtLiveries?.includes(sponsorId) ? t("Your livery") : t("Livery idea · {region}", { region: s.region });
  }

  /** Deals still on the table: they go once the season's first race counts. */
  function openDeals() {
    const signedIds = data.sponsors.map((d) => d.deal.sponsorId);
    return data.canSignSponsors ? data.sponsorOffers.filter((o) => !signedIds.includes(o.deal.sponsorId)) : [];
  }

  function sponsorPanel() {
    if (data.career.championshipOnly) return null;
    const open = openDeals();
    if (!data.sponsors.length && !open.length) return null;

    return [
      h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Sponsors")),
      h("div", { class: "stack" },
        data.sponsors.map(dealCard),
        open.length && data.sponsors.length < data.maxSponsors
          ? h("div", { class: "notice info" },
            h("b", {}, tn(open.length, "{n} sponsor offer", "{n} sponsor offers")),
            h("div", {}, t("Personal deals, paid in reputation at the end of the season. Sign up to {n} before your first race counts.", { n: Math.min(data.maxSponsors, data.sponsors.length + open.length) })),
            h("div", { style: { marginTop: "8px" } }, h("button", { class: "btn ghost small", onclick: openSponsors }, t("See offers"))))
          : null),
    ];
  }

  function dealCard(d) {
    const status = d.progress.status;
    const tag = { Met: t("Done"), Failed: t("Missed"), InProgress: t("In progress") }[status];
    const setLivery = async () => {
      const updated = await attempt(call("sponsorLivery", { id, sponsorId: d.deal.sponsorId, running: !d.deal.runningLivery }));
      if (updated) { data = updated; show("briefing"); }
    };
    const drop = async () => {
      const updated = await attempt(call("dropSponsor", { id, sponsorId: d.deal.sponsorId }));
      if (updated) { data = updated; show("briefing"); }
    };

    return h("div", { class: "card quiet deal" },
      h("div", { class: "row" },
        h("h3", {}, sponsorName(d.deal)),
        h("span", { class: `deal-status ${status}` }, tag),
        h("div", { class: "spacer" }),
        h("span", { class: "faint" }, t("+{n} rep", { n: number(d.pays) }))),
      h("div", { class: "muted", style: { marginTop: "4px" } }, capitalize(t(d.text))),
      h("div", { class: "faint", style: { fontSize: "12px", marginTop: "2px" } }, progressText(d)),
      h("div", { class: "row", style: { marginTop: "8px" } },
        // Only LMU's results say when the car raced was the player's own custom team car.
        inLmu() ? [h("button", { class: "toggle" + (d.deal.runningLivery ? " on" : ""), "data-sound": "none", onclick: setLivery,
          title: t("Racing your custom team car in their colors? Turn this on. You paint the livery yourself in LMU; it counts if you race that car in at least half the rounds.") }),
        h("span", { class: "faint", style: { fontSize: "12px" } }, t("Running their livery (+1)"),
          d.liveryRounds?.counted
            ? " · " + t("custom car {a} of {b} rounds", { a: d.liveryRounds.custom, b: d.liveryRounds.counted }) : "")] : null,
        h("div", { class: "spacer" }),
        data.canSignSponsors ? h("button", { class: "btn ghost small", onclick: drop }, t("Drop")) : null));
  }

  function progressText(d) {
    const p = d.progress;
    if (p.status === "Met") return t("Objective met: it pays out at the end of the season.");
    if (p.status === "Failed") return t("Out of reach this season.");
    switch (d.deal.objective) {
      case "FinishEveryRound": return t("{done} of {needed} rounds finished", { done: p.done, needed: p.needed });
      case "Podiums": case "Wins": case "Poles": return t("{done} of {needed} so far", { done: p.done, needed: p.needed });
      case "ChampionshipTop": return p.done ? t("Currently P{n} in the championship", { n: p.done }) : t("No rounds counted yet");
      case "CleanSeason": return p.done ? t("{n} penalty so far: one more and it's gone", { n: p.done })
        : season().rounds.some((r) => !r.guest && r.sim === "RaceRoom") ? t("No disqualification so far") : t("No penalties so far");
      case "BeatRival": return p.done && p.needed ? t("You're P{a}, {rival} is P{b}", { a: p.done, rival: d.deal.rival, b: p.needed }) : t("No rounds counted yet");
      default: return t("Decided at the round itself");
    }
  }

  function openSponsors() {
    const signedIds = data.sponsors.map((d) => d.deal.sponsorId);
    const full = signedIds.length >= data.maxSponsors;
    showModal([
      h("h2", {}, t("Sponsor offers")),
      h("p", { class: "muted" }, t("Each deal is one objective for this season. Meet it and the sponsor pays out in reputation at the season review; miss it and nothing is lost. Running their livery is optional.")),
      h("div", { class: "grid-3" }, data.sponsorOffers.map((o) => {
        const isSigned = signedIds.includes(o.deal.sponsorId);
        const sign = async () => {
          const updated = await attempt(call("signSponsor", { id, sponsorId: o.deal.sponsorId }));
          if (!updated) return;
          data = updated;
          toast(t("Signed with {name}.", { name: sponsorName(o.deal) }));
          if (data.sponsors.length >= data.maxSponsors) { closeModal(); show("briefing"); } else openSponsors();
        };
        return h("div", { class: "card quiet offer" + (isSigned ? " selected" : "") },
          h("div", { class: "row" }, h("span", { class: "offer-kind" }, sponsorKind(o.deal.sponsorId)), h("div", { class: "spacer" }),
            h("span", { class: "faint" }, t("+{n} rep", { n: number(o.pays) }))),
          h("h3", { style: { margin: "8px 0 4px" } }, sponsorName(o.deal)),
          h("div", { class: "muted", style: { minHeight: "40px" } }, capitalize(t(o.text))),
          h("div", { class: "row", style: { marginTop: "10px" } }, h("div", { class: "spacer" }),
            isSigned ? h("span", { class: "faint" }, t("Signed"))
              : h("button", { class: "btn small", disabled: full, "data-sound": "confirm", onclick: sign }, t("Sign"))));
      })),
      h("div", { class: "modal-actions" },
        h("button", { class: "btn ghost", onclick: () => { closeModal(); show("briefing"); }, "data-sound": "back" }, t("Done"))),
    ], { wide: true });
  }

  // ---------- Guest drives ----------

  function guestPanel() {
    const offers = season().guestOffers ?? [];
    if (!data.canSignSponsors || !offers.length) return null;
    const accepted = offers.filter((o) => o.accepted);
    return [
      h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Guest drives")),
      h("div", { class: "notice info" },
        h("b", {}, accepted.length
          ? tn(accepted.length, "{n} guest drive in your calendar", "{n} guest drives in your calendar")
          : tn(offers.length, "{n} guest drive offer", "{n} guest drive offers")),
        h("div", {}, t("One-off seats at the classic American endurance races. They don't count for the championship, but a good result gets you noticed.")),
        h("div", { style: { marginTop: "8px" } }, h("button", { class: "btn ghost small", onclick: openGuests }, accepted.length ? t("Change") : t("See offers")))),
    ];
  }

  function openGuests() {
    const offers = season().guestOffers ?? [];
    const lengths = [30, 45, 60, 90, 120, 180, 240, 360];
    showModal([
      h("h2", {}, t("Guest drives")),
      h("p", { class: "muted" }, t("Say yes and the race joins your calendar at its date. Pick how long you want to race it; Time Scale, Fuel Usage and Tyre Wear follow, as for any round.")),
      h("div", { class: "stack" }, offers.map((o) => {
        const car = cat.cars.find((c) => c.folder === o.carFolder);
        const length = h("select", { class: "input", style: { width: "140px" } },
          h("option", { value: "" }, t("Usual length")), lengths.map((m) => h("option", { value: m }, formatMinutes(m))));
        const accept = async () => {
          const minutes = length.value ? +length.value : null;
          const updated = await attempt(call("acceptGuest", { id, offerId: o.id, minutes }));
          if (!updated) return;
          data = updated;
          toast(t("{event} with {team} is in your calendar.", { event: o.eventName, team: o.teamName }));
          openGuests();
        };
        const withdraw = async () => {
          const updated = await attempt(call("withdrawGuest", { id, offerId: o.id }));
          if (updated) { data = updated; openGuests(); }
        };
        return h("div", { class: "card quiet offer" + (o.audition ? " promotion" : "") + (o.accepted ? " selected" : "") },
          h("div", { class: "row" },
            h("span", { class: "offer-kind" }, o.audition ? t("Audition") : t("Guest drive")),
            chip(o.carClass),
            simTag(o.carClass),
            h("div", { class: "spacer" }),
            h("span", { class: "faint" }, monthName(events.get(o.eventId)?.month))),
          h("h3", { style: { margin: "8px 0 4px" } }, o.eventName),
          h("div", { class: "muted" }, [o.teamName, car?.name, tierName(o.tier), livery(o.teamName, o.numbers) ?? t("Any livery")].filter(Boolean).join(" · ")),
          o.audition ? h("div", { class: "faint", style: { fontSize: "12px", marginTop: "4px" } },
            t("A {class} team trying you out. Impress them and you're closer to a seat.", { class: className(o.carClass) })) : null,
          h("div", { class: "row", style: { marginTop: "10px" } },
            h("div", { class: "spacer" }),
            season().rounds.some((r) => r.guest && !r.test && r.eventId === o.eventId && r.state === "Completed")
              ? h("span", { class: "faint" }, t("Completed"))
              : o.accepted
                ? h("button", { class: "btn ghost small", onclick: withdraw }, t("Withdraw"))
                : [length, h("button", { class: "btn small", "data-sound": "confirm", onclick: accept }, t("Accept"))]));
      })),
      h("div", { class: "modal-actions" },
        h("button", { class: "btn ghost", onclick: () => { closeModal(); show("briefing"); }, "data-sound": "back" }, t("Done"))),
    ], { wide: true });
  }

  // Each change re-opens the tab, which reloads the career.
  async function arm() {
    const round = nextRound();
    const deals = openDeals();
    if (!round.guest && !data.career.championshipOnly && deals.length && data.sponsors.length < data.maxSponsors
      && !await confirmDialog(tn(deals.length, "{n} sponsor offer still open", "{n} sponsor offers still open"),
        t("They're gone for the season once this race counts. Signing costs nothing: miss the objective and you lose nothing."),
        { confirm: t("Race without them"), cancel: t("See offers") })) return openSponsors();
    if (!await confirmSwitch(roundSwitch(data.career, round))) return;
    if (await attempt(call("armRound", { id }))) await weekendStarted();
  }

  async function weekendStarted() {
    const sim = nextRound()?.sim;
    toast(nextRound()?.test ? t("Test day started. Run your laps in practice.") : sim === "Rf2" ? t("Race weekend started. Set it up in rFactor 2 and go racing.")
      : sim === "RaceRoom" ? t("Race weekend started. Set it up in RaceRoom and go racing.")
      : t("Race weekend started. Set it up in LMU and go racing."));
    show("briefing");
    // Raced first, started the weekend after: offer that race straight away.
    const evaluation = await attempt(call("checkRound", { id }));
    if (evaluation?.racedBeforeStart) offerRaceBeforeStart(evaluation.racedBeforeStart);
  }

  /** A finished race for this round from just before the weekend started: count it, or race again. */
  function offerRaceBeforeStart(race) {
    const key = `${id}|before|${race.file}`;
    if (dismissed.has(key)) return;
    dismissed.add(key);
    const p = race.player;
    const count = async () => {
      if (!(await attempt(call("countRaceBeforeStart", { id })))) return;
      closeModal();
      const evaluation = await attempt(call("checkRound", { id }));
      if (evaluation) announce(evaluation);
    };
    showModal([
      h("h2", {}, t("Count your earlier race?")),
      h("div", { class: "notice info" },
        h("b", {}, t("Raced before the weekend started")),
        h("div", {}, t("You finished a race at {track} at {time}, just before starting this weekend. It looks like this round's race.",
          { track: race.track, time: dateTime(race.writtenAt) })),
        p ? h("div", { class: "muted" }, t("{carType} #{n}: class P{pos}, {laps} laps ({file})",
          { carType: carName(p.carType, race.wrongCar ? null : roundCar()?.folder), n: p.carNumber, pos: p.classPosition, laps: p.laps, file: race.file })) : null),
      h("p", { class: "muted" }, t("Count it, or leave it and race the round again.")),
      h("div", { class: "modal-actions" },
        h("div", { class: "spacer" }),
        h("button", { class: "btn ghost", onclick: closeModal, "data-sound": "back" }, t("Race again")),
        h("button", { class: "btn", "data-sound": "confirm", onclick: count }, t("Count it"))),
    ]);
  }

  /** A different length for the next race, before its weekend: Time Scale, Fuel Usage, Tyre Wear and stints follow. */
  function changeLength(round) {
    const length = h("select", { class: "input", style: { width: "180px" } },
      h("option", { value: "" }, t("Usual length")),
      raceLengths(round).map((m) => h("option", { value: m, selected: m === round.raceMinutes }, formatMinutes(m))));
    const minutes = () => (length.value ? +length.value : null);

    // 1.5 ("more stops"): the pit plans this length offers; the usual one sends no fuel.
    const stops = h("select", { class: "input", style: { width: "100%" } });
    const stopsField = h("div", { style: { marginTop: "16px" } },
      h("div", { class: "section-title", style: { margin: "0 0 6px" } }, t("Pit stops")), stops,
      h("div", { class: "faint", style: { marginTop: "6px", fontSize: "12px" } },
        t("More stops raise Fuel Usage and Tyre Wear together. The race is checked against what you pick.")));
    let plans = [];
    const loadPlans = async () => {
      plans = (await attempt(call("pitPlans", { id, minutes: minutes() }))) || [];
      const sameLength = (minutes() ?? null) === null ? null : minutes() === round.raceMinutes;
      const current = sameLength !== false && plans.find((p) => p.fuel === round.fuelMultiplier && p.stints === round.stints);
      const picked = current || plans.find((p) => p.usual);
      clear(stops).append(...plans.map((p, i) => {
        const fuel = p.fuel > 1 ? "x" + p.fuel : lmu("Real");
        const count = p.stops === 0 ? t("No stop") : p.stops === 1 ? t("1 stop") : t("{n} stops", { n: p.stops });
        const text = t("{stops} · Fuel Usage and Tyre Wear {fuel} · stints of about {time}", { stops: count, fuel, time: formatMinutes(p.stintMinutes) });
        return h("option", { value: i, selected: p === picked }, p.usual ? t("{plan} (usual)", { plan: text }) : text);
      }));
      stopsField.style.display = plans.length > 1 ? "" : "none";
    };
    length.addEventListener("change", loadPlans);

    const apply = async () => {
      const plan = plans[+stops.value];
      const fuel = plan && !plan.usual ? plan.fuel : null;
      if (await attempt(call("setRoundLength", { id, minutes: minutes(), fuel }))) { closeModal(); show("briefing"); }
    };
    showModal([
      h("h2", {}, t("Race length and pit stops")),
      h("p", { class: "muted" }, t("Race {event} for longer or shorter than planned. Time Scale, Fuel Usage, Tyre Wear and the pit plan change to fit; the points it's worth don't.", { event: round.eventName })),
      length,
      stopsField,
      h("div", { class: "modal-actions" },
        h("div", { class: "spacer" }),
        h("button", { class: "btn ghost", onclick: closeModal, "data-sound": "back" }, t("Back")),
        h("button", { class: "btn", "data-sound": "confirm", onclick: apply }, t("Save"))),
    ]);
    loadPlans();
  }

  async function disarm() {
    const test = nextRound()?.test;
    const ok = await confirmDialog(t("Cancel the weekend?"), test
      ? t("Laps run so far won't count. You can start the test day again any time.")
      : t("Races run so far won't count. You can start the weekend again any time."),
      { confirm: t("Cancel weekend") });
    if (ok && (await attempt(call("disarmRound", { id })))) show("briefing");
  }

  async function skip() {
    const test = nextRound()?.test;
    const ok = await (test ? confirmDialog(t("Skip the test?"), test.tryout
      ? t("{team} won't see you drive. If no team passes you, the smallest team still gives you a season.", { team: test.teamName })
      : t("The offer from {team} stands as it is, and you move on to the next round.", { team: test.teamName }),
      { confirm: t("Skip the test"), danger: true })
      : confirmDialog(t("Skip this round?"), t("It won't count for anyone, and you move on to the next round."),
      { confirm: t("Skip round"), danger: true }));
    if (ok && (await attempt(call("skipRound", { id })))) show("briefing");
  }

  async function check(results) {
    const evaluation = await attempt(call("checkRound", { id }));
    if (evaluation) renderEvaluation(clear(results), evaluation);
  }

  /** A race (or qualifying) turned up for the armed round: pop it up wherever the player is in the career. */
  function announce(evaluation) {
    if (evaluation.status === "Waiting") {
      if (evaluation.racedBeforeStart) return offerRaceBeforeStart(evaluation.racedBeforeStart);
      const wrong = wrongCarRace(evaluation);
      if (wrong) return announceWrongCar(wrong);
      if (evaluation.qualifying) toast(t("Qualifying recorded ({file}). Now go race.", { file: evaluation.qualifying.file }));
      return;
    }
    const key = `${id}|${evaluation.status}|${evaluation.race?.file}`;
    if (dismissed.has(key)) return;
    // Saved mid-race to finish later: nothing to decide yet, so a quiet note instead of a pop-up.
    if (evaluation.status === "SavedToResume") {
      dismissed.add(key);
      toast(t("Race saved as \"{name}\". Don't start the weekend again: load the save in LMU, finish the race, and it counts.", { name: evaluation.savedAs }));
      // On the briefing, the weekend panel keeps saying so after the toast has gone.
      if (weekendResults?.isConnected) renderEvaluation(clear(weekendResults), evaluation);
      return;
    }
    const titles = { Ready: t("Race finished"), NeedsConfirmation: t("Race finished"), QuitEarly: t("Race ended early"), TestReady: t("Test day done") };
    const body = h("div", { class: "stack" });
    renderEvaluation(body, evaluation, { inModal: true, onPutOff: () => dismissed.add(key) });
    showModal([h("h2", {}, titles[evaluation.status]), body], { wide: true });
  }

  /** The newest race at this round's track that only failed on the car. */
  function wrongCarRace(evaluation) {
    return evaluation.ignored.filter((s) => s.kind === "Race" && s.wrongCar).at(-1) ?? null;
  }

  function announceWrongCar(race) {
    const key = `${id}|wrong|${race.file}`;
    if (dismissed.has(key)) return;
    dismissed.add(key);
    sound.error();
    const raced = race.player ? carName(race.player.carType) : t("another car");
    const round = armed();
    const career = carName((round?.guestCar ?? season().car).carType, (round?.guestCar ?? season().car).folder);
    // Before the first round counts, the career can take on the car that was raced, if it's in the same class.
    const switchTo = canChangeCar() && !round?.guest && race.player
      ? cat.cars.find((c) => c.carTypes.includes(race.player.carType) && c.class === season().car.carClass)
      : null;
    const switchCar = async () => {
      if (!(await attempt(call("changeCar", { id, carFolder: switchTo.folder })))) return;
      closeModal();
      toast(t("Your car is now the {name}.", { name: switchTo.name }));
      show("briefing");
    };
    const where = { track: race.track, raced, career };
    showModal([
      h("h2", {}, t("That race didn't count")),
      h("div", { class: "notice bad" },
        h("b", {}, t("Wrong car")),
        h("div", {}, round?.guest
          ? t("You finished a race at {track} in the {raced}, but this guest drive is in the {career}.", where)
          : t("You finished a race at {track} in the {raced}, but this career races the {career}.", where)),
        h("div", { class: "muted" }, t("Run it again in the right car and it'll count. The weekend is still open."))),
      h("div", { class: "modal-actions" },
        switchTo ? h("button", { class: "btn ghost", onclick: switchCar }, t("Switch career to the {raced}", { raced })) : null,
        h("button", { class: "btn", onclick: closeModal }, t("OK"))),
    ]);
  }

  function renderEvaluation(results, evaluation, { inModal = false, onPutOff = () => {} } = {}) {
    const putOff = () => { onPutOff(); closeModal(); };
    const later = inModal ? h("button", { class: "btn ghost", onclick: putOff, "data-sound": "back" }, t("Later")) : null;
    const race = evaluation.race;
    const p = race?.player;
    const raceLine = p ? t("{carType} #{n}: class P{pos}, {laps} laps ({file})", { carType: carName(p.carType, race.wrongCar ? null : roundCar()?.folder), n: p.carNumber, pos: p.classPosition, laps: p.laps, file: race.file }) : "";

    const test = armed()?.test;
    switch (evaluation.status) {
      case "Waiting":
        if (test) {
          const laps = armed().practice?.laps ?? 0;
          put(results, h("div", { class: "notice" }, h("b", {}, t("Keep lapping")),
            h("div", {}, t("{laps} of {n} laps so far in their car. LMU writes the practice results when the session ends.", { laps, n: test.minLaps }))));
          break;
        }
        put(results, h("div", { class: "notice" }, h("b", {}, t("No race yet")),
          h("div", {}, armed()?.sim === "Rf2"
            ? t("Nothing written since the weekend started matches this round. rFactor 2 writes the results file when the session ends.")
            : armed()?.sim === "RaceRoom"
            ? t("Nothing written since the weekend started matches this round. RaceRoom writes the results file when a session finishes; a race you quit writes none.")
            : t("Nothing written since the weekend started matches this round. LMU writes the results file when the session ends.")),
          evaluation.racedBeforeStart
            ? h("div", { class: "row" },
                h("span", { class: "muted" }, t("There's a race from just before the weekend started.")),
                h("button", { class: "btn ghost small", onclick: () => { dismissed.delete(`${id}|before|${evaluation.racedBeforeStart.file}`); offerRaceBeforeStart(evaluation.racedBeforeStart); } }, t("Count it?")))
            : null));
        break;
      case "Ready":
        sound.confirm();
        put(results, h("div", { class: "notice good" }, h("b", {}, t("Race found")), h("div", {}, raceLine),
          evaluation.qualifying ? h("div", { class: "muted" }, t("Qualifying: {file}", { file: evaluation.qualifying.file })) : h("div", { class: "muted" }, t("No qualifying session (no pole point)."))),
          h("div", { class: "row" }, h("div", { class: "spacer" }), later,
            h("button", { class: "btn", "data-sound": "confirm", onclick: () => accept({}) }, t("Count this race"))));
        break;
      case "NeedsConfirmation":
        // A season's first race only tells the app which car is yours: nothing went wrong, so it doesn't read like it.
        if (race.reasons.length && race.reasons.every((r) => r.text?.startsWith("first race "))) {
          sound.confirm();
          put(results, h("div", { class: "notice good" }, h("b", {}, t("Race found")), h("div", {}, raceLine),
            race.reasons.map((r) => h("div", { class: "muted" }, capitalize(t(r)) + ".")),
            p && p.carNumber !== season().car.carNumber && !armed()?.guest
              ? h("div", { class: "muted" }, t("That's your car for the season: #{n}.", { n: p.carNumber })) : null,
            h("div", { class: "row" }, h("div", { class: "spacer" }), later,
              h("button", { class: "btn", "data-sound": "confirm", onclick: () => accept({ acceptDifferences: true }) }, t("Count this race")))));
          break;
        }
        put(results, h("div", { class: "notice" }, h("b", {}, t("Close, but not quite the briefing")), h("div", {}, raceLine),
          h("ul", {}, race.reasons.map((r) => h("li", {}, t(r)))),
          p && p.carNumber !== season().car.carNumber
            ? h("div", { class: "muted" }, armed()?.guest
              ? t("Counting it records #{n} for this guest drive; your season car stays as it is.", { n: p.carNumber })
              : t("Counting it makes #{n} your car for the rest of the season.", { n: p.carNumber })) : null),
          h("div", { class: "row" }, h("div", { class: "spacer" }),
            h("button", { class: "btn ghost", onclick: () => { putOff(); toast(t("Run it again with the briefing's settings.")); } }, t("I'll rerun it")),
            h("button", { class: "btn", "data-sound": "confirm", onclick: () => accept({ acceptDifferences: true }) }, t("Count it anyway"))));
        break;
      case "SavedToResume":
        put(results, h("div", { class: "notice info" }, h("b", {}, t("Saved to finish later")),
          h("div", {}, t("You saved this race in LMU as \"{name}\". Don't start the weekend again here: it's still running. In LMU, load \"{name}\" from the race weekend saves and finish the race; the result pops up here.", { name: evaluation.savedAs })),
          h("div", { class: "muted" }, raceLine)),
          h("div", { class: "row" }, h("div", { class: "spacer" }),
            h("span", { class: "faint", style: { fontSize: "12px" } }, t("Not coming back to it?")),
            h("button", { class: "btn ghost small", onclick: () => accept({ takeDnf: true, acceptDifferences: race.verdict === "NearMiss" }) }, t("Take the DNF"))));
        break;
      case "TestReady": {
        sound.confirm();
        const p = armed()?.practice;
        put(results, h("div", { class: "notice good" }, h("b", {}, t("Test done")),
          p ? h("div", {}, t("{laps} laps. Your best {mine}, the fastest AI {ai}.", { laps: p.laps, mine: lapTime(p.playerBest), ai: lapTime(p.aiBest) })) : null,
          h("div", { class: "muted" }, t("More laps can still go in before you report back: the best one counts."))),
          h("div", { class: "row" }, h("div", { class: "spacer" }), later,
            h("button", { class: "btn", "data-sound": "confirm", onclick: () => accept({}) }, t("Report back to {team}", { team: test?.teamName ?? "" }))));
        break;
      }
      case "QuitEarly":
        put(results, h("div", { class: "notice bad" }, h("b", {}, t("Race quit before the flag")), h("div", {}, raceLine),
          h("div", { class: "muted" }, t("Taking the result freezes everyone else where they were when you left; you're scored as a DNF."))),
          h("div", { class: "row" }, h("div", { class: "spacer" }),
            h("button", { class: "btn ghost", onclick: () => { putOff(); toast(t("Run the race again; it'll pop up here when it's done.")); } }, t("I'll rerun it")),
            h("button", { class: "btn danger", onclick: () => accept({ takeDnf: true, acceptDifferences: race.verdict === "NearMiss" }) }, t("Take the DNF"))));
        break;
    }

    if (evaluation.ignored.length) {
      const details = h("details", {}, h("summary", { class: "faint" }, tn(evaluation.ignored.length, "{n} other session ignored", "{n} other sessions ignored")),
        h("table", { class: "table" }, h("tbody", {}, evaluation.ignored.map((s) =>
          h("tr", {}, h("td", { class: "faint" }, s.file), h("td", { class: "wrap" }, s.reasons.map((r) => t(r)).join("; ")))))));
      put(results, details);
    }
  }

  async function accept(options) {
    const wasTest = !!armed()?.test;
    const accepted = await attempt(call("acceptRound", { id, ...options }));
    if (!accepted) return;
    closeModal();
    data = accepted.view;
    // The team's verdict on a test day is in the inbox.
    if (wasTest) {
      toast(t("Test reported. The team's verdict is in your inbox."));
      openMessage = [...data.career.inbox].reverse().find((m) => m.kind === "TeamPrincipal")?.id ?? null;
      return show("inbox");
    }
    // Shown once the standings have loaded, since changing tab closes any open pop-up.
    noticed = accepted.noticed;
    const done = season().rounds.filter((r) => r.state === "Completed").at(-1);
    const check = done?.result?.floor;
    floorNotice = check && (check.flags.length || check.reputationCost > 0 || check.letGo) ? done : null;
    const weather = done?.result?.weather;
    weatherNotice = weather && (weather.misses.length || weather.notScripted) ? done : null;
    if (done) saveTicks(ticksKey(id, season().number, done.number), new Set());
    const me = done && playerEntry(done);
    toast(me ? t("{eventName}: {finish}, {points} points.", { eventName: done.eventName, finish: finish(me), points: number(driverPoints(me)) }) : t("Round counted."));
    show("standings");
  }

  // ---------- Off-season ----------

  function offSeason() {
    if (data.career.championshipOnly) return championshipOffSeason();
    const review = season().review;
    const ladder = data.ladder;
    const before = Math.round(review.reputationBefore);
    const after = Math.round(review.reputationAfter);

    put(view,
      h("div", { class: "hero" },
        h("div", { class: "hero-mark" }, t("Season {number}", { number: season().number })),
        h("div", {},
          h("h1", { class: "hero-title" }, t("Season complete")),
          h("div", { class: "hero-sub" }, review.championshipPosition === 1 ? t("Champion") : review.championshipPosition ? t("Championship P{n}", { n: review.championshipPosition }) : t("Not classified"))),
        h("div", { class: "spacer" }),
        recapButton(season().number)),
      h("div", { class: "grid-2", style: { gridTemplateColumns: "1fr 1.35fr", alignItems: "start" } },
        h("div", {},
          h("div", { class: "section-title" }, t("Season review")),
          h("div", { class: "card quiet" },
            h("div", { class: "notice " + (review.targetMet ? "good" : "bad"), style: { marginBottom: "12px" } },
              h("b", {}, review.targetMet ? t("Target met") : t("Target missed")),
              h("div", {}, t("{team} asked for: {target}.", { team: teamName() || t("The team"), target: midSentence(target(review.targetPosition)) }))),
            review.targetMet ? null : difficultyTip(),
            h("div", { class: "rows" },
              review.items.length
                ? review.items.map((i) => h("div", { class: "setting" },
                  h("div", { class: "label" }, saved(i.text, i.label)),
                  h("div", { class: "value", style: i.points ? { color: i.points > 0 ? "var(--good)" : "var(--bad)" } : {} }, signed(i.points))))
                : h("div", { class: "setting" }, h("div", { class: "label muted" }, t("No rounds were counted.")))),
            review.seasonWeight < 1
              ? h("div", { class: "faint", style: { fontSize: "12px", marginTop: "8px" } },
                t("A short season: the championship and target counted {n}%. Full seasons have 6 or more rounds.", { n: Math.round(review.seasonWeight * 100) }))
              : null,
            h("div", { class: "rep" },
              h("div", { class: "lmu-path" }, t("Reputation")),
              h("div", { class: "rep-figures" }, h("span", { class: "faint" }, before), " → ", h("b", {}, after),
                h("span", { class: "muted" }, standing(review.reputationAfter))),
              repBar(review.reputationAfter, ownRoad() ? roadBar() : ladder.threshold)),
            ownRoad() ? roadNext() : nextStep())),
        h("div", {},
          pathChoice(),
          h("div", { class: "section-title" }, t("Offers for season {n}", { n: season().number + 1 })),
          lastResortNotice(),
          data.career.offers.length
            ? h("div", { class: "stack" }, data.career.offers.map(offerCard))
            : h("div", { class: "empty" }, t("No offers.")))),
      supportLine());
  }

  /** One quiet line under the season's end, and nowhere else in a career. */
  function supportLine() {
    return h("div", { class: "row faint", style: { justifyContent: "center", gap: "10px", marginTop: "24px", fontSize: "12px" } },
      h("span", {}, t("Factory Seat is free and always will be.")),
      h("button", { class: "btn ghost small", title: t("Opens Ko-fi in your browser"), onclick: () => window.open("https://ko-fi.com/factoryseatlmuapp") },
        t("Buy me a coffee ☕")));
  }

  /**
   * After a missed target: a nudge toward an AI Strength the driver can beat. A career never ends
   * for results, so the way out of a slump is a fairer fight. New Game+ fixes the AI, so not there.
   */
  function difficultyTip() {
    if (data.career.newGamePlus && !data.career.newGamePlus.endedAt) return null;
    const seasons = [...data.career.pastSeasons, season()].reverse();
    const missed = seasons.findIndex((s) => !s.review || s.review.targetMet);
    const run = missed < 0 ? seasons.length : missed;
    return h("div", { class: "notice", style: { marginBottom: "12px" } },
      h("b", {}, t("Tune the AI")),
      h("div", {}, run >= 2
        ? t("That's {n} seasons in a row short of the target. Try a few points less AI Strength in the sim: targets within reach make for a better career, and nothing here holds it against you.", { n: run })
        : t("If the AI felt too quick, a few points less AI Strength in the sim can put next season's target within reach. Nothing here holds it against you.")));
  }

  /** A career from before 1.3 picks its road to Hypercar once, here; its offers are made again to match. */
  function pathChoice() {
    // Factory Seat careers began after the roads did; outside LMU they have none to pick.
    if (data.career.path || data.career.gteClassic || data.career.kind === "FactorySeat") return null;
    const pick = async (path) => {
      const name = path === "gt" ? t("GT road") : t("Prototype road");
      if (!await confirmDialog(t("Take the {road}?", { road: name }),
        t("This is picked once and can't be changed. Your offers for next season are made again for this road."), { confirm: t("Take it") })) return;
      const result = await attempt(call("choosePath", { id, path }));
      if (result) { data = result; show("briefing"); }
    };
    return h("div", { class: "notice info", style: { marginBottom: "18px" } },
      h("b", {}, t("Pick your road to Hypercar")),
      h("div", {}, t("Careers now run on one of two roads. This career started before them: pick its road once, now. Your offers change to match.")),
      h("div", { class: "grid-2", style: { marginTop: "12px" } },
        [["gt", t("GT road"), "GT3", t("LMGT3, then the factory Hypercar of a make you've been loyal to.")],
          ["prototype", t("Prototype road"), "LMP3", t("LMP3, LMP2, then Hypercar, with teams that take their drivers up.")]]
          .map(([value, title, start, text]) => h("div", { class: "card quiet clickable", onclick: () => pick(value) },
            h("div", { class: "row" }, h("h3", {}, title), h("div", { class: "spacer" }), chip(start)),
            h("div", { class: "faint", style: { marginTop: "6px" } }, text)))),
      h("div", { style: { marginTop: "10px" } }, h("button", { class: "btn ghost small", onclick: openGuide }, t("How careers work"))));
  }

  /** Championship only: the season's result, then on to any car for the next one. */
  function championshipOffSeason() {
    const review = season().review;
    put(view,
      h("div", { class: "hero" },
        h("div", { class: "hero-mark" }, t("Season {number}", { number: season().number })),
        h("div", {},
          h("h1", { class: "hero-title" }, t("Season complete")),
          h("div", { class: "hero-sub" }, review.championshipPosition === 1 ? t("Champion") : review.championshipPosition ? t("Championship P{n}", { n: review.championshipPosition }) : t("Not classified"))),
        h("div", { class: "spacer" }),
        recapButton(season().number)),
      h("div", { class: "grid-2", style: { gridTemplateColumns: "1fr 1fr", alignItems: "start" } },
        h("div", {},
          h("div", { class: "section-title" }, t("Season review")),
          h("div", { class: "notice " + (review.targetMet ? "good" : "bad") },
            h("b", {}, review.targetMet ? t("Target met") : t("Target missed")),
            h("div", {}, t("{team} asked for: {target}.", { team: teamName() || t("The team"), target: midSentence(target(review.targetPosition)) }))),
          h("div", { class: "faint", style: { marginTop: "10px" } }, t("The full table is on the Standings tab."))),
        h("div", {},
          h("div", { class: "section-title" }, t("Season {n}", { n: season().number + 1 })),
          h("div", { class: "card clickable offer", onclick: () => go(`#/next/${id}/free`) },
            h("h3", {}, t("Build the next season")),
            h("div", { class: "muted" }, t("Any class, any car, your calendar.")),
            h("div", { class: "row", style: { marginTop: "10px" } }, h("div", { class: "spacer" }), h("span", { class: "btn small" }, t("Start")))))),
      supportLine());
  }

  /** The season card: the season as a picture to save or share. */
  function recapButton(seasonNumber) {
    return h("button", { class: "btn", onclick: () => openRecapCard({ careerId: id, season: seasonNumber, carName, achievements: data.achievements }) },
      t("Season card"));
  }

  /** Where the talks stand, for the card's corner: walked away, agreed, final offer, last resort. */
  function talksBadge(offer) {
    if (offer.walkedAway) return h("span", { class: "talks-badge bad" }, t("Walked away"));
    if (offer.early === "Signed") return h("span", { class: "talks-badge good" }, t("Signed early"));
    if (offer.agreed) return h("span", { class: "talks-badge good" }, t("Agreed"));
    if (offer.finalOffer) return h("span", { class: "talks-badge warn" }, t("Final offer"));
    if (offer.lastResort) return h("span", { class: "talks-badge" }, t("Take it or leave it"));
    return null;
  }

  // 2.0: the seat's series by name, since one GT3 car races the ELMS, the WEC, GTD and GTD Pro.
  // The names say IMSA too, so the IMSA chip is for LMU careers.
  function seatLine(offer) {
    const names = data.seats?.[offer.id]?.names;
    return names?.length ? h("div", { class: "offer-seat" }, t("Seat: {series}", { series: names.join(" + ") })) : null;
  }

  function imsaChip(offer) {
    if (!offer.imsaTeam || data.seats) return null;
    return h("span", { class: "chip pack" }, offer.imsaTeam === offer.teamName ? t("+ IMSA") : t("+ IMSA with {team}", { team: offer.imsaTeam }));
  }

  function offerCard(offer) {
    const car = cat.cars.find((c) => c.folder === offer.carFolder);
    const gone = offer.walkedAway;
    return h("div", {
      class: "card offer" + (gone ? " gone" : " clickable") + (offer.kind === "Promotion" ? " promotion" : ""),
      onclick: gone ? null : async () => {
        if (await confirmBurn(offer)) go(`#/next/${id}/${offer.id}`);
      },
    },
      h("div", { class: "row" },
        h("span", { class: "offer-kind" }, offer.underContract ? t("Contract") : kindName(offer.lateral ? "Lateral" : offer.kind)),
        offer.seasons > 1 ? h("span", { class: "offer-kind" }, tn(offer.seasons, "{n} season", "{n} seasons")) : null,
        chip(offer.carClass),
        simTag(offer.carClass),
        h("div", { class: "spacer" }),
        talksBadge(offer),
        h("span", { class: "faint" }, tierName(offer.tier))),
      h("div", { class: "row", style: { margin: "8px 0 4px" } },
        h("h3", {}, offer.teamName),
        offer.status ? h("span", { class: `status-chip ${offer.status}` }, teamStatusName(offer.status, imsaBesideWec((simOf(offer.carClass) ?? "Lmu") === "Lmu", data.seats?.[offer.id]?.championship))) : null,
        imsaChip(offer)),
      seatLine(offer),
      h("div", { class: "muted" }, offerFacts(offer, car).filter((f) => f !== tierName(offer.tier)).join(" · ")),
      offerWarnings(offer),
      offer.perks?.length ? h("div", { class: "offer-perks" }, offer.perks.map((p) =>
        h("div", {}, h("b", {}, perkName(p)), " ", h("span", { class: "faint" }, perkStory(p))))) : null,
      offer.reply ? h("div", { class: "offer-reply" }, t("{team}: {reply}", { team: offer.teamName, reply: saved(offer.reply, "") })) : null,
      askedNote(offer),
      h("div", { class: "row", style: { marginTop: "10px" } },
        h("span", { class: "faint", style: { fontSize: "12px" } }, pitch(offer, car)),
        h("div", { class: "spacer" }),
        canCounter(offer) ? h("button", { class: "btn ghost small", onclick: (e) => { e.stopPropagation(); negotiate(offer); } }, t("Talk terms")) : null,
        gone ? null : h("span", { class: "btn small" }, offer.early === "Signed" ? t("Build the next season") : t("Sign"))),
      termsNote(offer));
  }

  /** Your form against what a team expects: what the talks run on. */
  function formRead(offer) {
    const midSeason = !season().review;
    const position = midSeason ? data.championshipPosition : season().review.championshipPosition;
    const leverage = offer.targetPosition - (position ?? offer.targetPosition + 6);
    if (midSeason) {
      if (leverage >= 3) return t("You're well ahead of what they'd expect: they won't want to lose you.");
      if (leverage >= 0) return t("Your form so far matches what they expect: a fair hand to play.");
      return t("Your form so far is short of what they expect: push too hard and they may walk away.");
    }
    if (leverage >= 3) return t("You beat what they'd expect by a distance: they won't want to lose you.");
    if (leverage >= 0) return t("Your season matched what they expect: a fair hand to play.");
    return t("Your season fell short of what they expect: push too hard and they may walk away.");
  }

  /**
   * 1.5: haggling over an offer. Gains and losses (×0.8 to ×1.5, steps of 0.1) and up to 3 perks;
   * 2 counters, the team's last reply is final. Asking past what the team can ever do is refused
   * with no counter used. Talking never costs reputation.
   */
  function negotiate(offer) {
    const ask = { gain: offer.gainModifier, loss: offer.lossModifier, perks: new Set(offer.perks ?? []) };
    const left = 2 - offer.counters;
    const body = h("div", {});
    const fixed = (v) => Math.round(v * 10) / 10;
    const stepper = (label, key, hint) => h("div", { class: "setting" },
      h("div", { class: "label" }, label, h("div", { class: "faint", style: { fontSize: "12px" } }, hint)),
      h("div", { class: "value row", style: { gap: "6px" } },
        h("button", { class: "btn ghost small", disabled: ask[key] <= 0.8, onclick: () => { ask[key] = fixed(ask[key] - 0.1); render(); } }, "−"),
        h("b", { style: { minWidth: "44px", textAlign: "center" } }, `×${number(ask[key], 1)}`),
        h("button", { class: "btn ghost small", disabled: ask[key] >= 1.5, onclick: () => { ask[key] = fixed(ask[key] + 0.1); render(); } }, "+")));

    function render() {
      put(clear(body),
        h("p", { class: "muted" }, formRead(offer)),
        h("div", { class: "rows" },
          // A mid-season offer's deal starts next season; an off-season one's is the season about to start.
          offer.early != null
            ? [stepper(t("Gains"), "gain", t("Every reputation gain next season is multiplied by this.")),
              stepper(t("Losses"), "loss", t("Every reputation loss next season is multiplied by this."))]
            : [stepper(t("Gains"), "gain", t("Every reputation gain this season is multiplied by this.")),
              stepper(t("Losses"), "loss", t("Every reputation loss this season is multiplied by this."))]),
        h("div", { class: "section-title", style: { marginTop: "14px" } }, t("Perks (up to {n})", { n: 3 })),
        h("div", { class: "offer-perks" }, Object.keys(PERKS).filter((p) => data.guestDrives || p !== "GuestDrivePriority").map((p) => {
          const on = ask.perks.has(p);
          return h("label", { class: "perk-pick" + (on ? " on" : "") },
            h("input", {
              type: "checkbox", checked: on, disabled: !on && ask.perks.size >= 3,
              onchange: () => { if (on) ask.perks.delete(p); else ask.perks.add(p); render(); },
            }),
            h("b", {}, perkName(p)), " ", h("span", { class: "faint" }, perkStory(p)));
        })),
        termsNote({ gainModifier: ask.gain, lossModifier: ask.loss }),
        h("div", { class: "faint", style: { fontSize: "12px", marginTop: "10px" } },
          tn(left, "{n} counter left. Each one risks the team walking away. Talking never costs reputation.",
            "{n} counters left. Each one risks the team walking away. Talking never costs reputation.")));
    }

    const send = async () => {
      const result = await attempt(call("counterOffer", { id, offerId: offer.id, gain: ask.gain, loss: ask.loss, perks: [...ask.perks] }));
      if (!result) return;
      closeModal();
      data = result;
      // A mid-season offer is talked over in the inbox; an off-season one on the off-season page.
      const early = offer.early != null;
      const message = early ? data.career.inbox.findLast((m) => m.offerId === offer.id) : null;
      if (message) openMessage = message.id;
      show(early ? "inbox" : "briefing");
      const updated = (early ? data.career.earlyOffers : data.career.offers).find((o) => o.id === offer.id);
      if (!updated?.reply) return;
      const said = t("{team}: {reply}", { team: offer.teamName, reply: saved(updated.reply, "") });
      const countered = !updated.agreed && !updated.walkedAway;
      toast(countered
        ? `${said} ${t("Their offer: gains {gain} · losses {loss}{perks}.", {
          gain: `×${number(updated.gainModifier, 1)}`, loss: `×${number(updated.lossModifier, 1)}`,
          perks: updated.perks.length ? `, ${updated.perks.map(perkName).join(", ")}` : "",
        })}`
        : said);
    };

    render();
    showModal([
      h("h2", {}, t("Talk terms with {team}", { team: offer.teamName })),
      body,
      h("div", { class: "modal-actions" },
        h("button", { class: "btn ghost", onclick: closeModal }, t("Cancel")),
        h("button", { class: "btn", onclick: send }, t("Send counter"))),
    ], { wide: true });
  }

  /** 1.5: only back-marker seats left after a season that fell short: take one, or retire. */
  function lastResortNotice() {
    if (!data.atLastResort) return null;
    const retire = async () => {
      const text = data.canRetire
        ? t("The career stops racing for good and goes into the Hall of Fame. This can't be undone.")
        : t("The career stops racing for good. It hasn't met the Hall of Fame rule (a season of {n} or more races), so it retires with no Hall of Fame place: \"Retired, no seat\". This can't be undone.", { n: 5 });
      if (!await confirmDialog(t("Retire {name}?", { name: data.career.name }), text, { confirm: t("Retire") })) return;
      const result = await attempt(call("retireNoSeat", { id }));
      if (!result) return;
      toast(result.entry ? t("{name} is in the Hall of Fame. New Game+ is open for LMU careers on the New career screen.", { name: data.career.name })
        : t("{name} has retired.", { name: data.career.name }));
      go("#/careers");
    };
    return h("div", { class: "notice bad", style: { marginBottom: "12px" } },
      h("b", {}, t("No better seat is left")),
      h("div", {}, t("Only back-marker teams will take you after this season. No haggling: take one of these seats, or retire.")),
      h("button", { class: "btn ghost small", style: { marginTop: "8px" }, onclick: retire }, t("Retire instead")));
  }

  /** What signing does to loyalty: the bridge it burns, the standing it costs, the make that already knows you. */
  function offerWarnings(offer) {
    const note = data.offerNotes?.find((n) => n.id === offer.id);
    if (!note) return null;
    const lines = [];
    const leaving = note.leaving;
    if (note.crossing) {
      const { to, before, after } = note.crossing;
      const road = t(ROADS[to]);
      lines.push(after < before
        ? h("div", { class: "warn-text" }, t("{road}: teams there see your reputation as {after}, not {before}.", { road, before: Math.round(before), after: Math.round(after) }))
        : h("div", { class: "faint" }, t("{road}: your reputation there is {after}.", { road, after: Math.round(after) })));
    }
    if (leaving?.burns) {
      // Loud on purpose: a burned bridge is for good, and it's easy to miss among the offer's facts.
      lines.push(h("div", { class: "notice bad", style: { margin: "6px 0" } }, h("b", {}, leaving.departure === "JoinedRival"
        ? t("Burns your bridge with {name}: this is a rival.", { name: leaving.name })
        : t("Burns your bridge with {name}: you're under contract.", { name: leaving.name })),
        h("div", {}, t("They won't offer you a seat again."))));
    } else if (leaving?.departure === "WalkedAway") {
      lines.push(h("div", { class: "warn-text" }, t("{name} loyalty drops from {before} to {after}: they wanted you back.",
        { name: leaving.name, before: Math.round(leaving.before), after: Math.round(leaving.after) })));
    } else if (leaving?.departure === "LetGo") {
      lines.push(leaving.after < leaving.before
        ? h("div", { class: "warn-text" }, t("{name} loyalty drops from {before} to {after}: they let you go.",
          { name: leaving.name, before: Math.round(leaving.before), after: Math.round(leaving.after) }))
        : h("div", { class: "faint" }, t("{name} loyalty stays as it is: your contract is up.", { name: leaving.name })));
    }
    if (note.rival && leaving?.departure !== "JoinedRival") lines.push(h("div", { class: "warn-text" }, t("A rival driver's team.")));
    if (note.joining && (note.joining.burned || note.joining.stage !== "Unknown")) {
      lines.push(h("div", { class: note.joining.burned ? "faint" : "good-text" }, note.joining.burned
        ? t("{name} remembers how you left.", { name: note.joining.name })
        : t("{name} knows you: {stage}.", { name: note.joining.name, stage: stageName(note.joining.stage, note.joining.kind) })));
    }
    return lines.length ? h("div", { class: "offer-notes" }, lines) : null;
  }

  /** Signing that breaks a contract or joins a rival asks first; true to go ahead. */
  async function confirmBurn(offer) {
    const leaving = data.offerNotes?.find((n) => n.id === offer.id)?.leaving;
    if (!leaving?.burns) return true;
    return confirmDialog(t("Burn your bridge with {name}?", { name: leaving.name }),
      leaving.departure === "JoinedRival"
        ? t("{team} is a rival's team. Sign with them and {name} won't offer you a seat again.", { team: offer.teamName, name: leaving.name })
        : t("You're still under contract with {name}. Leave early for {team}, a step up included, and {name} won't offer you a seat again.", { team: offer.teamName, name: leaving.name }),
      { confirm: t("Burn it") });
  }

  function pitch(offer, car) {
    if (offer.underContract) return t("You're under contract: another season on the same terms. Leaving early for any other seat, a step up included, burns the bridge.");
    if (offer.reason) return t("They noticed {reason}.", { reason: saved(offer.reasonText, offer.reason) });
    if (offer.kind === "ReSign") return t("They want you back for another season.");
    if (offer.kind === "Promotion") return t("Your step up to {class}.", { class: className(offer.carClass) });
    return t("A seat in their {car}.", { car: car?.name ?? t("car") });
  }

  // 2.0: the ladder is the driver's own discipline, tier by tier, in LMU too: LMU's classic roads don't apply.
  function ownRoad() { return !!data.road; }

  function roadSteps() {
    const road = data.road;
    return h("div", { class: "row", style: { margin: "14px 0 4px", gap: "6px", flexWrap: "wrap" } },
      road.steps.map((step, i) => [i ? h("span", { class: "faint" }, "›") : null,
        h("span", { class: "ladder-step" + (step.tier === road.tier ? " here" : ""), title: (inLmu() ? step.series : step.classes.map(className)).join(", ") },
          step.tier === road.tier ? chip(season().car.carClass) : h("span", { class: "chip" }, t(LADDER_TIERS[step.tier])))]),
      h("div", { class: "spacer" }),
      h("span", { class: "muted" }, t(ROADS[road.discipline] ?? ROADS.OpenWheel)));
  }

  /** Only the top tier asks for a reputation, so only then does the bar get a mark. */
  function roadBar() {
    const road = data.road;
    const next = road.steps.find((s) => TIER_ORDER.indexOf(s.tier) > TIER_ORDER.indexOf(road.tier));
    return next?.tier === "Expert" ? road.topTierReputation : null;
  }

  function roadNext() {
    const road = data.road;
    const note = (text) => h("div", { class: "faint", style: { marginTop: "6px", fontSize: "12px" } }, text);
    // Once next season's seat is signed, what it takes to get one no longer matters.
    const nextSeat = (data.career.earlyOffers ?? []).find((o) => o.early === "Signed");
    if (nextSeat) return note(t("Signed with {team} for next season: {class}.", { team: nextSeat.teamName, class: className(nextSeat.carClass) }));
    const next = road.steps.find((s) => TIER_ORDER.indexOf(s.tier) > TIER_ORDER.indexOf(road.tier));
    if (!next) return note(road.tier === "Expert" ? t("You're at the top of the ladder.") : t("Nothing above your series is installed in your sims."));
    // LMU's classes span tiers (GT3 is ELMS, WEC and GTD Pro), so there the series say where the step goes.
    const lines = [t("Next: {tier} ({classes}). Meet your team's target and teams there call at the season's end.",
      { tier: t(LADDER_TIERS[next.tier]), classes: inLmu() ? next.series.join(", ") : classesBySim(next.classes) })];
    if (road.seriesRaced < road.seriesNeeded && road.seasonsAt < road.seriesNeeded) {
      lines.push(t("Your pace asks for {n} {tier} seasons first, ideally in different series. This is number {m}.",
        { n: road.seriesNeeded, tier: t(LADDER_TIERS[road.tier]), m: road.seasonsAt }));
    }
    if (next.tier === "Expert") lines.push(t("The top tier also looks for {n} reputation.", { n: road.topTierReputation }));
    return lines.map(note);
  }

  /** What it takes to move up a class from here. */
  function nextStep() {
    const ladder = data.ladder;
    if (data.career.gteClassic) return h("div", { class: "faint", style: { marginTop: "10px", fontSize: "12px" } },
      season().contract?.tier === 1 ? t("You're a factory Pro driver: the top of GTE.")
        : t("Factory Pro teams look for {n} reputation, or a GTE Am title.", { n: 35 }));
    if (!ladder.next) return h("div", { class: "faint", style: { marginTop: "10px", fontSize: "12px" } },
      season().car.carClass === "Hyper" ? t("You're at the top of the ladder.") : t("No class above yours is in the packs you own."));
    const name = className(ladder.next);
    const rep = Math.round(data.career.reputation);
    const lines = [rep >= ladder.threshold
      ? t("{name} teams are talking to you (they look for {n} reputation).", { name, n: ladder.threshold })
      : t("{name} teams look for {n} reputation. You're {m} short.", { name, n: ladder.threshold, m: ladder.threshold - rep })];
    if (ladder.next === "Hyper") {
      // The prototype road's door, then the other two.
      lines[0] = t("The prototype road: {n} reputation and {s} strong prototype seasons (target met or top 5). You have {m}.",
        { n: ladder.threshold, s: ladder.prototypeSeasonsNeeded, m: ladder.prototypeSeasons });
      lines.push(t("A factory driver of a make (or team) with a Hypercar: from {n} reputation.", { n: 50 }));
      lines.push(t("Reputation alone: from {n}, smaller Hypercar teams call.", { n: 70 }));
    }
    return h("div", { class: "faint", style: { marginTop: "10px", fontSize: "12px" } }, lines.map((l) => h("div", {}, l)));
  }

  function repBar(reputation, threshold) {
    return h("div", { class: "rep-bar" },
      h("div", { class: "rep-fill", style: { width: `${Math.min(100, reputation)}%` } }),
      threshold != null ? h("div", { class: "rep-mark", style: { left: `${threshold}%` }, title: t("{n} for the next class", { n: threshold }) }) : null);
  }

  /** Where the driver is from: local sponsors come from there. Careers from before 1.2 are asked once it's missing. */
  function nationalityCard() {
    const save = async (code) => {
      const updated = await attempt(call("setNationality", { id, nationality: code }));
      if (updated) { data = updated; show("career"); }
    };
    const nationality = data.career.nationality;
    return h("div", { class: nationality ? "card quiet" : "notice info" },
      nationality ? null : h("b", {}, t("Where's your driver from?")),
      h("div", { class: nationality ? "muted" : "" }, nationality
        ? t("Home country: {country}. Local sponsors come from there.", { country: countryName(nationality) })
        : t("Local sponsors come from your home country. Until it's set, they follow the app's language.")),
      h("div", { style: { marginTop: "8px" } }, countryPicker(nationality ?? "", save)),
      nationality ? h("div", { class: "faint", style: { fontSize: "12px", marginTop: "4px" } }, t("A change applies to offers made after it.")) : null);
  }

  /** 1.5.1: who can call, any team in any car or only the real grid's. Offers already made stay. */
  function lineupsCard() {
    const current = data.career.lineups ?? "Open";
    const pick = async (value) => {
      if (value === current) return;
      const updated = await attempt(call("setLineups", { id, lineups: value }));
      if (updated) { data = updated; show("career"); }
    };
    return h("div", { class: "card quiet" },
      h("div", { class: "muted" }, t(LINEUPS.find(([v]) => v === current)?.[2] ?? LINEUPS[0][2])),
      h("div", { class: "wx-modes" }, LINEUPS.map(([value, label]) =>
        h("button", { class: "btn small" + (value === current ? "" : " ghost"), "aria-pressed": String(value === current), onclick: () => pick(value) }, t(label)))),
      h("div", { class: "faint", style: { fontSize: "12px", marginTop: "6px" } },
        t("Offers already on the table stay; the next ones follow the new choice.")),
      data.career.kind === "FactorySeat" ? h("div", { class: "faint", style: { fontSize: "12px", marginTop: "6px" } }, t("For LMU teams only.")) : null);
  }

  /** 1.5.1: random weather for the career: off, simplified or complete. Rounds still to start roll again. */
  function weatherCard() {
    const current = data.career.weather ?? "Off";
    const pick = async (mode) => {
      if (mode === current) return;
      const updated = await attempt(call("setWeather", { id, weather: mode }));
      if (updated) { data = updated; show("career"); }
    };
    return h("div", { class: "card quiet" },
      h("div", { class: "muted" }, t(WEATHER_MODES.find(([m]) => m === current)?.[2] ?? WEATHER_MODES[0][2])),
      h("div", { class: "wx-modes" }, WEATHER_MODES.map(([mode, label]) =>
        h("button", { class: "btn small" + (mode === current ? "" : " ghost"), "aria-pressed": String(mode === current), onclick: () => pick(mode) }, t(label)))),
      h("div", { class: "faint", style: { fontSize: "12px", marginTop: "6px" } },
        t("A change rolls the rounds still to start again; a weekend already started keeps its forecast.")),
      data.career.kind === "FactorySeat" ? h("div", { class: "faint", style: { fontSize: "12px", marginTop: "6px" } }, t("For LMU rounds only: RaceRoom and rFactor 2 run their own weather.")) : null);
  }

  /** Changes which DLC packs the career counts as owned; the season already on the calendar stays as it is. */
  async function editContent() {
    let owned = [...data.career.ownedContent];
    // A Factory Seat career can race RaceRoom too, whose paid cars and tracks are ticked one by one.
    const raceRoom = data.career.kind === "FactorySeat" && state.raceRoom?.root
      ? await Promise.all([raceRoomCatalog(), call("raceRoomSeries")]).catch(() => null) : null;
    const body = h("div");
    const changed = (next) => { owned = next; render(); };
    const render = () => put(clear(body), packChecklist(lmuCat, owned, changed),
      raceRoom ? [h("div", { class: "section-title", style: { marginTop: "28px" } }, "RaceRoom"),
        raceRoomChecklist(raceRoom[0], raceRoom[1], owned, changed)] : null);
    render();
    showModal([
      h("h2", {}, t("Your content")),
      h("p", { class: "muted" }, t("Next season's offers, guest drives and default calendar only use what's ticked here. Rounds already on this season's calendar stay as they are.")),
      body,
      h("div", { class: "modal-actions" },
        h("button", { class: "btn ghost", onclick: closeModal, "data-sound": "back" }, t("Cancel")),
        h("button", { class: "btn", "data-sound": "confirm", onclick: async () => {
          if (await attempt(call("setOwnedContent", { id, ownedPacks: owned }))) { closeModal(); toast(t("Your packs are updated.")); show("career"); }
        } }, t("Save"))),
    ], { wide: true });
  }

  // ---------- Career so far ----------

  // ---------- Inbox ----------

  /** The newest unread message, as a strip that opens it. */
  function inboxStrip() {
    const newest = [...data.career.inbox].reverse().find((m) => !m.read);
    if (!newest) return null;
    const waiting = waitingOn(newest, data.career.earlyOffers);
    return h("button", { class: "inbox-strip", onclick: () => { openMessage = newest.id; show("inbox"); } },
      h("span", { class: "inbox-strip-label" }, t("Inbox")),
      h("span", { class: "faint" }, t(newest.from)),
      h("span", {}, t(newest.subject)),
      h("div", { class: "spacer" }),
      data.unread > 1 ? h("span", { class: "faint" }, tn(data.unread, "{n} unread", "{n} unread")) : null,
      h("span", { class: "inbox-strip-open" }, waiting ? t("Answer") : t("Read")));
  }

  /** Mid-season offers that lapse once this race counts: the last chance to answer them. */
  function lastCallStrip() {
    const offers = (data.lastCall ?? []).map((offerId) => data.career.earlyOffers.find((o) => o.id === offerId)).filter(Boolean);
    return offers.map((offer) => {
      const message = data.career.inbox.findLast((m) => m.offerId === offer.id);
      return message ? h("button", { class: "inbox-strip", onclick: () => { openMessage = message.id; show("inbox"); } },
        h("span", { class: "inbox-strip-label" }, t("Last call")),
        h("span", {}, t("{team} wants an answer before this race counts.", { team: offer.teamName })),
        h("div", { class: "spacer" }),
        h("span", { class: "inbox-strip-open" }, t("Answer"))) : null;
    });
  }

  /** "Season 2, round 3", or "Season 2, test day". */
  function mailRound(m) {
    const s = [...data.career.pastSeasons, season()].find((x) => x.number === m.season);
    const round = s?.rounds.find((r) => r.number === m.round);
    if (round?.test) return t("Season {season}, test day", { season: m.season });
    return t("Season {season}, round {round}", { season: m.season, round: round ? raceNumber(round, s) : m.round });
  }

  function inbox() {
    const messages = [...data.career.inbox].reverse();
    if (!messages.length) {
      put(view, h("div", { class: "empty" }, t("No mail yet. Your engineer's debrief arrives when your first race counts.")));
      return;
    }

    let selected = messages.find((m) => m.id === openMessage) ?? messages.find((m) => !m.read) ?? messages[0];
    openMessage = null;
    const list = h("div", { class: "inbox-list" });
    const detail = h("div", { class: "inbox-detail card quiet" });

    // A test day's mail carries the same offer again: only the newest asks for the answer.
    const newestAbout = (m) => m.offerId == null || messages.find((x) => x.offerId === m.offerId) === m;

    const drawList = () => put(clear(list), messages.map((m) =>
      h("button", { class: "inbox-item" + (m.read ? "" : " unread") + (m === selected ? " active" : ""), "data-kind": m.kind, onclick: () => select(m) },
        h("div", { class: "inbox-from" }, t(m.from)),
        h("div", { class: "inbox-subject" }, t(m.subject)),
        h("div", { class: "inbox-meta" }, mailRound(m),
          waitingOn(m, data.career.earlyOffers) && newestAbout(m) ? h("span", { class: "inbox-waiting" }, " · " + t("Waiting for your answer")) : null))));

    const drawDetail = () => put(clear(detail),
      h("div", { class: "faint" }, `${t(selected.from)} · ${dateTime(selected.at)}`),
      h("h2", { class: "inbox-title" }, t(selected.subject)),
      selected.interview ? null : selected.body.map((line) => h("p", { class: "inbox-line" }, t(line))),
      selected.interview ? interviewBlock(selected) : null,
      selected.approach ? approachBlock(selected) : null,
      selected.offerId ? teamOfferBlock(selected) : null,
      selected.kind === "Debrief" ? debriefTables(data.debriefs?.[`${selected.season}-${selected.round}`]) : null);

    /**
     * The question, and either the answers to pick from or the one given. What each answer does is
     * hidden unless the player shows it (Settings, or a peek here); with the dice, it's every way the
     * answer could land.
     */
    function interviewBlock(m) {
      const q = m.interview;
      const chosen = q.options.find((o) => o.tone === q.answer);
      const rolled = state.settings.rollAnswers;
      const effect = (o) => rolled && o.outcomes?.length > 1
        ? o.outcomes.map((x) => h("div", {}, t("{chance}%: {effect}", { chance: x.chance, effect: t(x.effect) })))
        : t(o.effect);
      const block = h("div", { class: "interview" + (state.settings.showAnswerOutcomes ? "" : " outcomes-hidden") });
      return put(block,
        h("p", { class: "interview-question" }, `“${t(q.question)}”`),
        chosen ? h("div", { class: "notice good" }, h("b", {}, t("You said")), h("div", {}, `“${t(chosen.line)}”`),
          h("div", { class: "faint" }, t((q.landed ?? chosen).effect)))
        : q.lapsed ? h("div", { class: "notice" }, t("You didn't answer before your next race counted. The moment's gone."))
        : [
          h("div", { class: "row faint", style: { marginBottom: "8px" } },
            h("span", {}, rolled
              ? t("Pick one. How it lands is down to the paddock; it's paid in reputation at the season review.")
              : t("Pick one. It's paid in reputation at the season review.")),
            h("span", { class: "spacer" }),
            state.settings.showAnswerOutcomes ? null : h("button", { class: "btn ghost small", onclick: (e) => {
              block.classList.toggle("outcomes-hidden");
              e.currentTarget.textContent = block.classList.contains("outcomes-hidden") ? t("Show outcomes") : t("Hide outcomes");
            } }, t("Show outcomes"))),
          q.options.map((o) => h("button", { class: "interview-option", onclick: () => answer(m, o.tone) },
            h("span", { class: "interview-tone" }, t(TONES[o.tone])),
            h("span", { class: "interview-line" }, `“${t(o.line)}”`),
            h("span", { class: "interview-effect" }, effect(o)))),
          data.payShare < 1 || data.costShare < 1 ? h("div", { class: "faint interview-effect", style: { fontSize: "12px" } },
            t("This season, gains pay about {g}% of those numbers and losses about {l}%.", { g: Math.round(data.payShare * 100), l: Math.round(data.costShare * 100) })) : null,
        ]);
    }

    /** A sponsor's offer: sign it or turn it down while it's open, or what became of it. */
    function approachBlock(m) {
      const a = m.approach;
      const status = {
        Signed: [h("b", {}, t("Signed")), h("div", {}, t("It's with your other deals on the Next race page, and pays at the season review if you meet it."))],
        Declined: [h("b", {}, t("Turned down")), h("div", {}, t("No harm done."))],
        Lapsed: [h("b", {}, t("Lapsed")), h("div", {}, t("Your next race counted before you answered."))],
      }[a.status];
      if (status) return h("div", { class: "notice" + (a.status === "Signed" ? " good" : "") }, status);
      const full = data.sponsors.length >= data.maxSponsors;
      const reply = async (sign) => {
        const updated = await attempt(call("answerApproach", { id, messageId: m.id, sign }));
        if (!updated) return;
        if (sign) toast(t("Signed with {name}.", { name: sponsorName(a.deal) }));
        openMessage = m.id;
        show("inbox");
      };
      return h("div", { class: "approach" },
        h("div", { class: "card quiet offer" },
          h("div", { class: "row" }, h("span", { class: "offer-kind" }, sponsorKind(a.deal.sponsorId)), h("div", { class: "spacer" }),
            h("span", { class: "faint" }, t("+{n} rep", { n: number(Math.round(a.deal.reward * data.payShare * 10) / 10) }))),
          h("h3", { style: { margin: "8px 0 4px" } }, sponsorName(a.deal))),
        full ? h("div", { class: "faint" }, t("You already carry {n} personal sponsors this season.", { n: data.maxSponsors })) : null,
        h("div", { class: "row", style: { gap: "10px" } },
          h("button", { class: "btn", disabled: full, "data-sound": "confirm", onclick: () => reply(true) }, t("Sign")),
          h("button", { class: "btn ghost", "data-sound": "back", onclick: () => reply(false) }, t("No thanks"))));
    }

    /**
     * 1.5: a team's mid-season offer for next season: the card (story, perks, terms footnote), then
     * sign early, talk terms or turn it down while it's open; or what became of it.
     */
    /** A test day still to run that could move this offer up a step. */
    function swayTestNote(offer) {
      if (offer.early !== "Open" || offer.walkedAway) return null;
      const test = season().rounds.find((r) => r.test?.offerId === offer.id && (r.state === "Upcoming" || r.state === "Armed"));
      return test ? h("div", { class: "faint" }, t("Test day at {track} before the deadline: impress them and the offer goes up a step.", { track: test.trackCourse })) : null;
    }

    function teamOfferBlock(m) {
      const offer = data.career.earlyOffers?.find((o) => o.id === m.offerId);
      if (!offer) return null;
      const car = cat.cars.find((c) => c.folder === offer.carFolder);
      const current = teamName() || t("your team");
      const card = h("div", { class: "card quiet offer" + (offer.walkedAway ? " gone" : "") + (offer.kind === "Promotion" ? " promotion" : "") },
        h("div", { class: "row" },
          h("span", { class: "offer-kind" }, kindName(offer.kind)),
          offer.seasons > 1 ? h("span", { class: "offer-kind" }, tn(offer.seasons, "{n} season", "{n} seasons")) : null,
          chip(offer.carClass),
          simTag(offer.carClass),
          h("div", { class: "spacer" }),
          talksBadge(offer),
          h("span", { class: "faint" }, tierName(offer.tier))),
        h("div", { class: "row", style: { margin: "8px 0 4px" } },
          h("h3", {}, offer.teamName),
          imsaChip(offer)),
        seatLine(offer),
        h("div", { class: "muted" }, offerFacts(offer, car).filter((f) => f !== tierName(offer.tier)).join(" · ")),
        offerWarnings(offer),
        offer.perks?.length ? h("div", { class: "offer-perks" }, offer.perks.map((p) =>
          h("div", {}, h("b", {}, perkName(p)), " ", h("span", { class: "faint" }, perkStory(p))))) : null,
        offer.reply ? h("div", { class: "offer-reply" }, t("{team}: {reply}", { team: offer.teamName, reply: saved(offer.reply, "") })) : null,
        offer.swayed ? h("div", { class: "offer-reply" }, t("Improved after your test day.")) : swayTestNote(offer),
        askedNote(offer),
        termsNote(offer));

      const status = offer.walkedAway ? null : {
        Signed: [h("b", {}, t("Signed early")), h("div", {}, t("Announced. You finish this season with {team}; the new deal starts next season.", { team: current }))],
        Declined: [h("b", {}, t("Turned down")), h("div", {}, t("No harm done."))],
        Lapsed: [h("b", {}, t("Lapsed")), h("div", {}, t("{team} moved on and signed someone else.", { team: offer.teamName }))],
      }[offer.early];
      if (offer.walkedAway || status) {
        return h("div", { class: "approach" }, card,
          status ? h("div", { class: "notice" + (offer.early === "Signed" ? " good" : "") }, status) : null);
      }

      const reply = async (sign) => {
        if (sign && !await confirmBurn(offer)) return;
        const change = seasonSwitch(data.seasonSim, simOf(offer.carClass), season().number + 1);
        if (sign && !await confirmDialog(t("Sign with {team} for next season?", { team: offer.teamName }), [
          switchBanner(change),
          h("p", { class: "muted" }, t("It's announced now and can't be undone. You finish this season with {current}; any other offer still open is turned down. Signing early costs no reputation.", { current }))],
          { confirm: t("Sign early") })) return;
        const updated = await attempt(call("answerTeamOffer", { id, offerId: offer.id, sign }));
        if (!updated) return;
        data = updated;
        if (sign) toast(t("Signed with {team} for next season.", { team: offer.teamName }));
        openMessage = m.id;
        show("inbox");
      };
      return h("div", { class: "approach" }, card,
        h("div", { class: "row", style: { gap: "10px" } },
          h("button", { class: "btn", "data-sound": "confirm", onclick: () => reply(true) }, t("Sign early")),
          canCounter(offer) ? h("button", { class: "btn ghost", onclick: () => negotiate(offer) }, t("Talk terms")) : null,
          h("button", { class: "btn ghost", "data-sound": "back", onclick: () => reply(false) }, t("No thanks"))));
    }

    async function answer(m, tone) {
      const updated = await attempt(call("answerInterview", { id, messageId: m.id, tone }));
      if (updated) { openMessage = m.id; show("inbox"); }
    }

    async function select(m) {
      selected = m;
      drawList();
      drawDetail();
      if (m.read) return;
      m.read = true;
      drawList();
      const updated = await call("readMessage", { id, messageId: m.id }).catch(() => null);
      if (updated) { data = updated; chrome(); }
    }

    async function readAll() {
      messages.forEach((m) => { m.read = true; });
      drawList();
      const updated = await call("readMessage", { id }).catch(() => null);
      if (updated) { data = updated; chrome(); }
    }

    put(view,
      h("div", { class: "row", style: { alignItems: "baseline", marginBottom: "14px" } },
        h("div", { class: "section-title", style: { margin: 0 } }, t("Inbox")),
        h("div", { class: "spacer" }),
        h("button", { class: "btn ghost small", onclick: readAll }, t("Mark all read"))),
      h("div", { class: "inbox" }, list, detail));
    select(selected);
  }

  /** A lap time as LMU shows it: 2:04.951, or 58.204 under a minute. */
  function lapTime(seconds) {
    if (seconds == null) return "–";
    const minutes = Math.floor(seconds / 60);
    const rest = seconds - minutes * 60;
    return minutes > 0 ? `${minutes}:${number(rest, 3).padStart(6, "0")}` : number(rest, 3);
  }

  function signedGap(gap) {
    return gap == null ? "–" : `${gap > 0 ? "+" : gap < 0 ? "−" : "±"}${number(Math.abs(gap), 3)}`;
  }

  /** The numbers behind the engineer's notes: the race in figures, sectors against the AI, and each stint. */
  function debriefTables(r) {
    if (!r) return null;
    const fact = (label, value) => h("div", { class: "debrief-fact" }, h("div", { class: "faint" }, label), h("b", {}, value));
    const finishText = r.finishPosition ? t("P{n}", { n: r.finishPosition }) : { Dnf: t("DNF"), Dq: t("DQ") }[r.status] ?? t("NC");
    const gapClass = (gap) => (gap == null ? "" : gap <= 0 ? "good-text" : "bad-text");

    return h("div", { class: "debrief" },
      h("div", { class: "debrief-facts" },
        fact(t("Grid"), r.gridPosition ? t("P{n}", { n: r.gridPosition }) : "–"),
        fact(t("Lap 1"), r.lap1Position ? t("P{n}", { n: r.lap1Position }) : "–"),
        fact(t("Finish"), finishText),
        fact(t("Laps"), r.laps),
        fact(t("Stops"), r.pitStops),
        fact(t("Best lap"), lapTime(r.bestLap)),
        fact(t("Fastest AI"), lapTime(r.aiBestLap))),
      r.sectors.length ? h("table", { class: "table debrief-table" },
        h("thead", {}, h("tr", {}, h("th", {}, t("Sector")), h("th", { class: "num" }, t("You")), h("th", { class: "num" }, t("Best AI")), h("th", { class: "num" }, t("Gap")))),
        h("tbody", {}, r.sectors.map((s) => h("tr", {},
          h("td", {}, t("S{n}", { n: s.sector })),
          h("td", { class: "num" }, s.mine == null ? "–" : number(s.mine, 3)),
          h("td", { class: "num" }, s.aiBest == null ? "–" : number(s.aiBest, 3)),
          h("td", { class: "num " + gapClass(s.gap) }, signedGap(s.gap)))))) : null,
      r.stints.some((s) => s.average != null) ? h("table", { class: "table debrief-table" },
        h("thead", {}, h("tr", {},
          h("th", {}, t("Stint")), h("th", {}, t("Laps")), h("th", { class: "num" }, t("Average")), h("th", { class: "num" }, t("Best")),
          h("th", { class: "num", title: t("Its last clean laps against its first: plus is slower") }, t("Drop-off")), h("th", {}, t("Tires")))),
        h("tbody", {}, r.stints.map((s) => h("tr", {},
          h("td", { class: "pos" }, s.number),
          h("td", { class: "muted" }, s.firstLap === s.lastLap ? `${s.firstLap}` : `${s.firstLap}–${s.lastLap}`),
          h("td", { class: "num" }, lapTime(s.average)),
          h("td", { class: "num" }, lapTime(s.best)),
          h("td", { class: "num " + (s.dropOff >= 1 ? "bad-text" : "") }, s.dropOff == null ? "–" : signedGap(s.dropOff)),
          h("td", { class: "muted" }, s.compound ? lmu(s.compound) : "–"))))) : null,
      r.hasDetail ? null : h("div", { class: "faint", style: { fontSize: "12px" } },
        t("Sector times, stints and incidents are kept for races counted in 1.2 or later, and for older races whose results file was still in LMU's folder.")));
  }

  /** Achievements earned since the player last saw: one pop-up each, or a note for ones a career from before 1.4 already had. */
  function popAchievements() {
    const unseen = data.career.achievements.filter((a) => !a.seen);
    if (unseen.length === 0) return;
    unseen.forEach((a) => { a.seen = true; });
    call("seeAchievements", { id }).catch(() => {});
    const backfilled = unseen.filter((a) => a.backfilled).length;
    if (backfilled > 0) {
      toast(tn(backfilled, "Achievements are here, and this career has already earned one. See it on the Career tab.",
        "Achievements are here, and this career has already earned {n}. See them on the Career tab."));
    }
    popUnlocks(unseen.filter((a) => !a.backfilled), data.achievements.all, { onOpen: openAchievements, factorySeat: data.career.kind === "FactorySeat" });
  }

  function openAchievements() {
    const { earned, total } = achievementCount(data.career, data.achievements);
    showModal([
      h("h2", {}, t("Achievements")),
      h("p", { class: "muted" }, t("{earned} of {total} earned in this career.", { earned, total })),
      achievementList(data.career, data.achievements, carName),
      h("div", { class: "modal-actions" }, h("button", { class: "btn", onclick: closeModal }, t("Close"))),
    ], { wide: true });
  }

  /** A retired career races no more: its tab points to the Hall of Fame and New Game+. */
  function retiredBriefing() {
    put(view,
      h("div", { class: "hero" },
        h("div", { class: "hero-mark" }, t("Retired")),
        h("div", {},
          h("h1", { class: "hero-title" }, t("Career over")),
          h("div", { class: "hero-sub" }, t("Retired {date}", { date: dateTime(data.career.retiredAt) })))),
      h("div", { class: "card quiet", style: { maxWidth: "720px" } },
        h("div", { class: "muted" }, data.career.retiredNoSeat
          ? t("Retired, no seat. No team would give this career a better seat, and it walked away before reaching the Hall of Fame. Its seasons and standings stay here to look back on.")
          : t("This career is in the Hall of Fame. Its seasons, standings and trophies stay here to look back on. To race again, start a New Game+ career: the ladder again, on a raised floor, with the head starts this one unlocked.")),
        h("div", { class: "row", style: { marginTop: "14px" } },
          h("button", { class: "btn", onclick: () => go("#/new") }, t("Start a New Game+ career")),
          h("button", { class: "btn ghost", onclick: showHallEntry }, t("Hall of Fame")))));
  }

  /** This career's Hall of Fame entry, with the way to the rest of them. */
  async function showHallEntry() {
    const hall = await call("hallOfFame");
    const entry = hall.entries.find((e) => e.careerId === data.career.id);
    showModal([
      h("h2", {}, t("Hall of Fame")),
      entry ? hallCard(entry) : h("p", { class: "muted" }, t("This career isn't in the Hall of Fame.")),
      h("div", { class: "modal-actions" },
        h("button", { class: "btn ghost", onclick: () => { closeModal(); go("#/careers"); } }, t("The whole Hall of Fame")),
        h("button", { class: "btn", onclick: closeModal }, t("Close"))),
    ]);
  }

  /** Retiring: the career goes into the Hall of Fame and its achievements unlock New Game+ head starts. */
  function retireCard() {
    if (data.career.retiredAt) {
      return [h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Retired")),
        h("div", { class: "card quiet muted" }, data.career.retiredNoSeat
          ? t("Retired, no seat, on {date}. Its records stay here.", { date: dateTime(data.career.retiredAt) })
          : t("This career retired on {date}. Its records stay here and in the Hall of Fame.", { date: dateTime(data.career.retiredAt) }))];
    }
    if (!data.canRetire) return null;
    const retire = async () => {
      if (!await confirmDialog(t("Retire {name}?", { name: data.career.name }),
        t("The career stops racing for good and goes into the Hall of Fame. Its achievements unlock head starts for a New Game+ career. This can't be undone."),
        { confirm: t("Retire") })) return;
      const result = await attempt(call("retireCareer", { id }));
      if (!result) return;
      toast(t("{name} is in the Hall of Fame. New Game+ is open for LMU careers on the New career screen.", { name: data.career.name }));
      go("#/careers");
    };
    return [
      h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Retire")),
      h("div", { class: "card quiet" },
        h("div", { class: "muted", style: { marginBottom: "10px" } },
          data.career.kind === "FactorySeat"
            ? t("Done with this career? Retire it into the Hall of Fame. Its achievements unlock head starts for New Game+, which is for LMU careers.")
            : t("Done with this career? Retire it into the Hall of Fame. Its achievements unlock head starts for New Game+: the ladder again, on a raised floor.")),
        h("button", { class: "btn ghost small", onclick: retire }, t("Retire this career")))];
  }

  function trophyCard() {
    const wins = [...data.career.pastSeasons, season()].flatMap((s) => s.rounds)
      .filter((r) => r.state === "Completed" && !r.test && playerEntry(r)?.classified && playerEntry(r)?.classRank === 1).length;
    const open = async (e) => {
      const button = e.currentTarget;
      button.disabled = true;
      try {
        const rooms = await attempt(call("trophyRoom", {}));
        if (!rooms) return;
        const { openTrophyRoom } = await import("../trophyRoom.js");
        await openTrophyRoom({ rooms, careerId: id, tracks: cat.tracks, carName,
          upcoming: data.road ? season().rounds.filter((r) => !r.test).map((r) => r.trackFolder) : null });
      } finally {
        button.disabled = false;
      }
    };
    return [
      h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Trophy room")),
      h("div", { class: "card quiet" },
        h("div", { class: "muted", style: { marginBottom: "10px" } }, wins
          ? tn(wins, "One class win so far: a plate on that track's trophy.", "{n} class wins so far, each a plate on that track's trophy.")
          : t("A trophy for every track, and a plate on it for every class win. Titles go on the top shelf.")),
        h("button", { class: "btn ghost small", onclick: open }, t("Enter the trophy room")))];
  }

  function achievementsCard() {
    const { earned, total } = achievementCount(data.career, data.achievements);
    const kinds = new Map(data.achievements.all.map((a) => [a.id, a.secret ? "secret" : "normal"]));
    return [
      h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Achievements")),
      h("div", { class: "card quiet" },
        h("div", { class: "rep-figures", style: { fontSize: "32px" } }, h("b", {}, earned), h("span", { class: "muted" }, t("of {n}", { n: total }))),
        earned > 0
          ? h("div", { class: "ach-summary" }, data.career.achievements.filter((a) => kinds.has(a.id)).map((a) => achievementTile(a.id, kinds.get(a.id))))
          : h("div", { class: "faint", style: { fontSize: "12px", margin: "6px 0 10px" } }, t("Count your first race to earn your first one.")),
        h("button", { class: "btn ghost small", onclick: openAchievements }, t("View all")))];
  }

  function history() {
    const seasons = [...data.career.pastSeasons, season()];
    const carName = (carType, folder = null) => (folder && cat.cars.find((c) => c.folder === folder)?.name)
      ?? cat.cars.find((c) => c.carTypes.includes(carType))?.name ?? (carType || "");
    // Only LMU's packs: RaceRoom's ticks are single cars and tracks, not DLC packs.
    const packs = data.career.ownedContent.filter((p) => lmuCat.packs.some((k) => k.id === p)).length;
    const raceRoomTicks = data.career.ownedContent.length - packs;

    put(view,
      h("div", { class: "grid-2", style: { gridTemplateColumns: "320px 1fr", alignItems: "start" } },
        h("div", {},
          h("div", { class: "section-title" }, data.career.championshipOnly ? t("Championship only") : t("Reputation")),
          data.career.championshipOnly
            ? h("div", { class: "card quiet muted" }, t("Seasons and points: no reputation, sponsors, offers or interviews. You pick the car for each season."))
            : h("div", { class: "card quiet" },
            h("div", { class: "rep-figures", style: { fontSize: "44px" } }, h("b", {}, Math.round(data.career.reputation)),
              h("span", { class: "muted" }, standing(data.career.reputation))),
            repBar(data.career.reputation, ownRoad() ? roadBar() : data.ladder.threshold),
            data.projectedReputation != null ? h("div", { class: "muted", style: { marginTop: "8px" } },
              data.projectedReputation === 0 && data.career.reputation >= 100 ? t("Already at the maximum: a good season keeps it there.")
              : t("This season so far: {change}, paid at the season review", { change: `${data.projectedReputation > 0 ? "+" : data.projectedReputation < 0 ? "−" : "±"}${number(Math.abs(data.projectedReputation))}` })) : null,
            ownRoad() ? roadSteps() : h("div", { class: "row", style: { margin: "14px 0 4px", gap: "6px" } },
              ladderFor(data.career).map((c, i) => [i ? h("span", { class: "faint" }, "›") : null,
                h("span", { class: "ladder-step" + (c === season().car.carClass ? " here" : "") }, chip(c))]),
              h("div", { class: "spacer" }),
              h("span", { class: "muted" }, roadLabel())),
            h("div", { class: "faint", style: { fontSize: "12px" } },
              t("Driver rating: {n}", { n: RATINGS[data.career.rating] ? t(RATINGS[data.career.rating]) : data.career.rating })),
            ownRoad() ? roadNext() : nextStep()),
          data.career.championshipOnly ? null : [
            h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Your team")),
            teamCard()],
          trophyCard(),
          retireCard(),
          // Nationality only picks local sponsors, which a championship-only career doesn't have.
          data.career.championshipOnly ? null : [
            h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Nationality")),
            nationalityCard()],
          h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Weather")),
          weatherCard(),
          // Who can call: a career's offers only (GTE Classic is the 2023 grid already).
          data.career.championshipOnly || data.career.gteClassic ? null : [
            h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Teams and cars")),
            lineupsCard()],
          achievementsCard(),
          h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Your content")),
          h("div", { class: "card quiet" },
            h("div", { class: "muted" }, (data.career.kind === "FactorySeat" ? "Le Mans Ultimate: " : "") + (packs
              ? tn(packs, "{n} DLC pack plus the base game.", "{n} DLC packs plus the base game.")
              : t("The base game only."))),
            data.career.kind === "FactorySeat" && data.career.raceRoom ? h("div", { class: "muted" }, "RaceRoom: " + (raceRoomTicks
              ? tn(raceRoomTicks, "{n} paid car or track ticked, plus the free content.", "{n} paid cars and tracks ticked, plus the free content.")
              : t("The free content only."))) : null,
            data.career.kind === "FactorySeat" && data.career.rf2Content ? h("div", { class: "muted" },
              "rFactor 2: " + t("whatever you have installed counts.")) : null,
            h("div", { class: "faint", style: { fontSize: "12px", margin: "4px 0 10px" } },
              t("Bought a pack since you started? Tick it and future offers, guest drives and calendars can use it.")),
            h("button", { class: "btn ghost small", onclick: editContent }, t("Edit packs")))),
        h("div", {},
          h("div", { class: "section-title" }, t("Seasons")),
          h("div", { class: "card quiet", style: { padding: "4px 8px", overflowX: "auto" } },
            h("table", { class: "table" },
              h("thead", {}, h("tr", {},
                h("th", {}, t("Season")), h("th", {}, t("Class")), h("th", {}, t("Car")), h("th", {}, t("Team")),
                h("th", { class: "num" }, t("Rounds")), h("th", { class: "num" }, t("Champ.")), h("th", {}, t("Target")),
                data.career.championshipOnly ? null : h("th", { class: "num" }, t("Rep.")))),
              h("tbody", {}, seasons.map((s) => {
                // Test days are optional, so only races count here.
                const races = s.rounds.filter((r) => !r.test);
                const done = races.filter((r) => r.state === "Completed").length;
                const r = s.review;
                const lmuSeries = ["Hyper", "LMP2", "LMP3", "GT3", "GTE"].includes(s.car.carClass) ? data.seasonSeries?.[s.number] : null;
                const past = s !== season();
                return h("tr", { class: past ? "clickable" : "me", title: past ? t("Final standings") : null,
                  onclick: past ? () => openSeasonStandings(s.number) : null },
                  h("td", { class: "pos" }, s.number),
                  h("td", {}, chip(s.car.carClass), lmuSeries ? h("span", { class: "muted", style: { marginLeft: "6px" } },
                    lmuSeries.championship === "IMSA" ? lmuSeries.name : lmuSeries.championship) : null),
                  h("td", {}, carName(s.car.carType, s.car.folder)),
                  h("td", { class: "muted" }, s.contract?.teamName || s.car.teamName || "–"),
                  h("td", { class: "num" }, `${done}/${races.length}`),
                  h("td", { class: "num" }, r?.championshipPosition ? t("P{n}", { n: r.championshipPosition }) : r ? t("NC") : "–"),
                  h("td", {}, r ? h("span", { style: { color: r.targetMet ? "var(--good)" : "var(--bad)" } },
                    r.targetMet ? t("Met (top {n})", { n: r.targetPosition }) : t("Missed (top {n})", { n: r.targetPosition }))
                    : h("span", { class: "faint" }, t("Top {n}", { n: s.contract?.targetPosition ?? 6 }))),
                  data.career.championshipOnly ? null
                    : h("td", { class: "num" }, r ? (r.reputationBefore >= 100 && r.reputationAfter >= 100 ? t("max") : signed(r.reputationAfter - r.reputationBefore))
                      : h("span", { class: "faint" }, t("in progress"))));
              }))),
            seasons.length > 1 ? h("div", { class: "faint", style: { fontSize: "12px", padding: "6px 8px" } },
              t("Click a past season for its final standings.")) : null),
          data.career.championshipOnly ? null : [
            h("div", { class: "row", style: { marginTop: "24px", alignItems: "baseline" } },
              h("div", { class: "section-title" }, t("Loyalty")), h("div", { class: "spacer" }),
              h("button", { class: "btn ghost small guide-button", onclick: openGuide }, t("Career guide"))),
            loyaltyCard()],
          h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Rivals")),
          rivalsCard())));
  }

  /** A championship's name: IMSA, or the season's own (the ELMS for LMP3 and LMP2, else the WEC). */
  function seriesName(seriesId) {
    if (seriesId === "imsa") return "IMSA";
    return ["LMP3", "LMP2"].includes(season().car.carClass) ? "ELMS" : "WEC";
  }

  /** The road the career is on: its path, GTE Am or Pro, or a reminder that the pick comes at the season's end. */
  function roadLabel() {
    const career = data.career;
    if (career.championshipOnly) return null;
    if (career.gteClassic) return season().contract?.tier === 1 ? t("GTE Pro") : t("GTE Am");
    return pathName(career.path) ?? t("Road picked at the season's end");
  }

  /**
   * rFactor 2 and RaceRoom grids name no teams, so a junior seat stays nameless unless the player
   * names it. LMU learns the name from the first race, so it's only asked there if that didn't.
   */
  function nameTeamField() {
    const raced = season().rounds.some((r) => r.state === "Completed");
    if (teamName() || (inLmu() && !raced)) return null;
    const input = h("input", { class: "input", style: { flex: "1", minWidth: "0" }, maxlength: "60", placeholder: t("Your team's name") });
    const save = async () => {
      if (!input.value.trim()) return input.focus();
      const updated = await attempt(call("nameTeam", { id, name: input.value }));
      if (updated) { data = updated; show("career"); }
    };
    input.addEventListener("keydown", (e) => { if (e.key === "Enter") save(); });
    return h("div", { style: { marginTop: "8px" } },
      h("div", { class: "muted" }, t("This series' grid doesn't name teams. Name yours: it's used in your results, standings and offers.")),
      h("div", { class: "row", style: { marginTop: "8px", gap: "8px", flexWrap: "nowrap" } }, input, h("button", { class: "btn small", onclick: save }, t("Save"))));
  }

  function teamCard() {
    const status = data.teamStatus;
    return h("div", { class: "card quiet team-card" },
      h("div", { class: "row" },
        h("b", {}, teamName() || (inLmu() ? t("Learned from your first race") : t("Unnamed team"))),
        h("div", { class: "spacer" }),
        status ? h("span", { class: `status-chip ${status}` }, teamStatusName(status, imsaBesideWec(inLmu(), data.seasonSeries?.[season().number]?.championship))) : null),
      tierName(season().contract?.tier ?? 2) ? h("div", { class: "faint", style: { fontSize: "12px", marginTop: "4px" } }, tierName(season().contract?.tier ?? 2)) : null,
      status ? h("div", { class: "muted", style: { marginTop: "8px" } }, teamStatusHint(status, imsaBesideWec(inLmu(), data.seasonSeries?.[season().number]?.championship))) : null,
      nameTeamField());
  }

  function loyaltyCard() {
    const rows = data.loyalty ?? [];
    if (rows.length === 0) {
      return h("div", { class: "card quiet muted loyalty-empty" },
        inLmu()
          ? t("Race a season with a make (or, in LMP3 and LMP2, a team) and they start to know you. Results make it grow faster.")
          : t("Race a season with a team and they start to know you. Results make it grow faster."));
    }
    return h("div", { class: "card quiet loyalty" }, rows.map((l) => {
      const notes = [
        l.burned ? h("span", { class: "bad-text" }, t("Bridge burned")) : null,
        l.left ? h("span", { class: "faint" }, departureName(l.left)) : null,
        l.stage === "FactoryDriver" && l.hypercar ? h("span", { class: "good-text" }, t("Their Hypercar team can call from reputation 50")) : null,
      ].filter(Boolean);
      return h("div", { class: "loyalty-row" },
        h("div", { class: "row" },
          h("b", {}, l.name),
          h("span", { class: "chip pack" }, l.kind === "Brand" ? t("Make") : t("Team")),
          h("div", { class: "spacer" }),
          h("span", { class: "loyalty-stage " + l.stage }, stageName(l.stage, l.kind))),
        // The whole scale, with a mark where each stage starts.
        h("div", { class: "rep-bar" },
          h("div", { class: "rep-fill", style: { width: `${Math.min(100, l.points)}%` } }),
          Object.entries(STAGE_AT).filter(([, at]) => at > 0).map(([stage, at]) =>
            h("div", { class: "rep-mark", style: { left: `${at}%` }, title: stageName(stage, l.kind) }))),
        notes.length ? h("div", { class: "row", style: { gap: "12px", fontSize: "12px", marginTop: "4px" } }, notes) : null);
    }));
  }

  function rivalsCard() {
    const rivals = data.career.rivals ?? [];
    if (rivals.length === 0) {
      return h("div", { class: "card quiet muted" },
        t("None yet. A driver you keep making contact with, or keep finishing next to, becomes one."));
    }
    return h("div", { class: "card quiet", style: { padding: "4px 8px" } },
      h("table", { class: "table" },
        h("tbody", {}, rivals.map((r) => h("tr", {},
          h("td", {}, h("b", {}, r.name)),
          h("td", { class: "muted" }, r.teamName || "–"),
          h("td", { class: "faint" }, r.kind === "Contact" ? t("Kept making contact") : t("Kept finishing side by side")),
          h("td", { class: "num faint" }, t("Since season {n}", { n: r.since })))))));
  }

  function openGuide() {
    showModal([
      h("h2", {}, t("How careers work")),
      careerGuide({ factorySeat: data.career.kind === "FactorySeat", lmu: inLmu() }),
      h("div", { class: "modal-actions" }, h("button", { class: "btn", onclick: closeModal }, t("Close"))),
    ], { wide: true });
  }
  // ---------- Calendar ----------

  function paceOf(round) {
    return data.roundPace.find((p) => p.roundNumber === round.number);
  }

  function calendar() {
    put(view,
      h("div", { class: "section-title" }, t("Season {n} calendar", { n: season().number })),
      h("div", { class: "faint", style: { margin: "-4px 2px 10px" } },
        t("Want different tracks? You build each new season's calendar at the beginning of the season: shuffle it, reorder it, or add events.")),
      h("div", { class: "card quiet", style: { padding: 0 } },
        season().rounds.map((r) => {
          const me = playerEntry(r);
          const month = events.get(r.eventId)?.month ?? r.month;
          const map = mapFor(r);
          const pace = paceOf(r);
          const results = h("div", { class: "round-results", hidden: true });
          const toggle = me ? h("button", { class: "btn ghost small", onclick: (e) => {
            results.hidden = !results.hidden;
            if (!results.hidden && !results.firstChild) put(results, fullResults(r));
            e.currentTarget.textContent = results.hidden ? t("Results") : t("Hide");
          } }, t("Results")) : null;
          return h("div", {}, h("div", { class: "round-row", style: { gridTemplateColumns: "34px 56px 44px 1fr auto auto auto" } },
            h("div", { class: "round-num" }, r.test ? "–" : raceNumber(r)),
            h("div", { class: "round-month" }, month ? monthName(month) : ""),
            h("div", { class: "mini-map" }, map ? trackSvg(map) : null),
            h("div", {},
              h("div", { class: "round-name" }, r.test ? t("Test day: {team}", { team: r.test.teamName }) : eventTitle(r),
                r.test ? [" ", h("span", { class: "chip pack" }, t("TEST")), " ", chip(r.test.carClass)]
                  : r.guest ? [" ", h("span", { class: "chip pack", title: t("Guest drive for {team}", { team: r.guestCar?.teamName }) }, t("GUEST")), " ", chip(r.guestCar?.carClass)]
                  : r.seriesId ? [" ", h("span", { class: "chip pack" }, seriesName(r.seriesId))] : null),
              h("div", { class: "round-meta" }, r.test
                ? `${r.trackCourse} · ${layoutName(r)} · ${tn(r.test.minLaps, "{n} lap or more in practice", "{n} laps or more in practice")}`
                : `${r.trackCourse} · ${layoutName(r)} · ${formatMinutes(r.raceMinutes)}`,
                r.test?.result ? [" · ", h("span", { class: r.test.result.passed ? "good-text" : "faint" }, r.test.result.passed ? t("impressed") : t("not this time"))] : "",
                r.pointsWeight !== 1 && !r.guest ? t(" · points x{n}", { n: number(r.pointsWeight) }) : "")),
            h("div", { class: "round-settings" },
              me ? h("span", {}, h("b", { style: { fontSize: "18px", fontFamily: "Barlow Condensed" } }, finish(me)),
                t(" · {points} pts", { points: number(driverPoints(me)) }), r.result.quitEarly ? t(" · quit early") : "",
                pace ? h("span", { class: "faint", title: t("Your best lap against the fastest AI in class") },
                  ` · ${pace.gap > 0 ? "+" : "−"}${number(Math.abs(pace.gap), 1)} s`) : null) : null),
            h("span", { class: `state ${r.state}` }, ROUND_STATES[r.state] ? t(ROUND_STATES[r.state]) : r.state),
            toggle ?? h("span")), results);
        })));
  }

  /** A counted round's classification, class by class with the player's first, from what the round saved. */
  function fullResults(r) {
    const entries = r.result.entries;
    const mine = playerEntry(r)?.entry.carClass;
    const classes = [...new Set(entries.map((e) => e.entry.carClass))].sort((a, b) => (a === mine ? -1 : b === mine ? 1 : 0));
    const lapsText = (n) => tn(n, "+{n} lap", "+{n} laps");
    const gapText = (e, leader) => {
      if (e.entry.status === "Dnf") return t("DNF");
      if (e.entry.status === "Dq") return t("DQ");
      if (!e.classRank) return t("NC");
      if (e === leader) return tn(e.entry.laps, "{n} lap", "{n} laps");
      if (e.entry.laps < leader.entry.laps) return lapsText(leader.entry.laps - e.entry.laps);
      const gap = e.entry.finishTimeSeconds != null && leader.entry.finishTimeSeconds != null ? e.entry.finishTimeSeconds - leader.entry.finishTimeSeconds : null;
      return gap == null ? "–" : `+${number(gap, 3)}`;
    };
    return h("div", { class: "results-panel" },
      h("div", { class: "row", style: { alignItems: "center", marginBottom: "6px" } },
        h("div", { class: "faint" }, t("Full classification")),
        h("div", { class: "spacer" }),
        h("button", { class: "btn small", onclick: () => openAnalysis(season().number, r.number) }, t("Lap analysis"))),
      classes.map((c) => {
        const rows = entries.filter((e) => e.entry.carClass === c)
          .sort((a, b) => (a.classRank ?? 999) - (b.classRank ?? 999) || a.entry.classPosition - b.entry.classPosition);
        const leader = rows.find((e) => e.classRank === 1) ?? rows[0];
        return h("div", { style: { overflowX: "auto", marginBottom: "10px" } },
          h("div", { style: { margin: "8px 0 4px" } }, chip(c)),
          h("table", { class: "table results-table" },
            h("thead", {}, h("tr", {},
              h("th", {}, t("Pos")), h("th", {}, t("No.")), h("th", {}, t("Driver")), h("th", {}, t("Team")), h("th", {}, t("Car")),
              h("th", { class: "num" }, t("Gap")), h("th", { class: "num" }, t("Best lap")), h("th", { class: "num" }, t("Stops")), h("th", { class: "num" }, t("Pts")))),
            h("tbody", {}, rows.map((e) => h("tr", { class: e.entry.isPlayer ? "me" : "" },
              h("td", { class: "pos" }, e.classRank ?? "–"),
              h("td", { class: "muted" }, e.entry.carNumber ? `#${e.entry.carNumber}` : ""),
              h("td", {}, nameOf(e.entry, e.entry.isPlayer), e.classPole ? h("span", { class: "faint", title: t("Class pole") }, " ●") : null),
              h("td", { class: "muted" }, e.entry.teamName),
              h("td", { class: "muted" }, carName(e.entry.carType)),
              h("td", { class: "num" }, gapText(e, leader)),
              h("td", { class: "num" }, lapTime(e.entry.bestLapSeconds)),
              h("td", { class: "num muted" }, e.entry.pitstops),
              h("td", { class: "num" }, points(e) ? number(points(e)) : ""))))));
      }));
  }

  /** The player's laps in a counted round: every lap's time and sectors, with the bests marked, and the debrief's figures. */
  async function openAnalysis(seasonNumber, roundNumber) {
    const a = await attempt(call("roundAnalysis", { id, season: seasonNumber, round: roundNumber }));
    if (!a) return;
    const laps = a.laps;
    const timed = laps.filter((l) => l.lapTimeSeconds > 0);
    const myBest = (pick) => Math.min(...timed.map(pick).filter((v) => v > 0));
    const pb = { lap: myBest((l) => l.lapTimeSeconds), s1: myBest((l) => l.sector1), s2: myBest((l) => l.sector2), s3: myBest((l) => l.sector3) };
    const ai = a.classBest ?? {};
    const highlight = (value, mine, aiBest) => (value == null || !(value > 0) ? ""
      : aiBest && value <= aiBest && value === mine ? "best-class" : value === mine ? "best-mine" : "");
    const cell = (value, cls, digits = 3) => h("td", { class: "num " + cls }, value == null ? "–" : number(value, digits));
    const hasEnergy = laps.some((l) => l.energy != null);
    const r = a.report;

    showModal([
      h("h2", {}, t("Lap analysis: {event}", { event: a.eventName })),
      r ? debriefTables(r) : null,
      r && r.hasDetail ? h("div", { class: "debrief-facts" },
        [[t("Penalties"), r.penalties], [t("Track limits strikes"), r.trackLimitStrikes], [t("Laps deleted"), r.invalidatedLaps],
          [t("Contacts"), r.contacts.filter((c) => c.impact >= 500).length]]
          .map(([label, value]) => h("div", { class: "debrief-fact" }, h("div", { class: "faint" }, label), h("b", {}, value)))) : null,
      h("div", { class: "row faint", style: { gap: "16px", margin: "10px 0 6px", fontSize: "12px" } },
        h("span", {}, h("span", { class: "swatch best-class" }), " ", t("Quicker than the best AI in class")),
        h("span", {}, h("span", { class: "swatch best-mine" }), " ", t("Your best"))),
      h("div", { style: { maxHeight: "50vh", overflow: "auto" } },
        h("table", { class: "table laps-table" },
          h("thead", {}, h("tr", {},
            h("th", { class: "num" }, t("Lap")), h("th", { class: "num" }, t("Pos")), h("th", { class: "num" }, t("Time")),
            h("th", { class: "num" }, t("S1")), h("th", { class: "num" }, t("S2")), h("th", { class: "num" }, t("S3")),
            h("th", { class: "num" }, t("km/h")), h("th", { class: "num" }, t("Fuel")), hasEnergy ? h("th", { class: "num" }, t("Energy")) : null,
            h("th", { class: "num", title: t("Tread left, average of the four tires") }, t("Tires")), h("th", {}, t("Compound")), h("th", {}, ""))),
          h("tbody", {}, laps.map((l) => h("tr", { class: l.pit ? "pit-lap" : "" },
            h("td", { class: "num" }, l.number),
            h("td", { class: "num muted" }, l.classPosition ?? "–"),
            h("td", { class: "num " + highlight(l.lapTimeSeconds, pb.lap, ai.lapSeconds) }, lapTime(l.lapTimeSeconds)),
            cell(l.sector1, highlight(l.sector1, pb.s1, ai.sector1)),
            cell(l.sector2, highlight(l.sector2, pb.s2, ai.sector2)),
            cell(l.sector3, highlight(l.sector3, pb.s3, ai.sector3)),
            cell(l.topSpeedKph, "muted", 1),
            h("td", { class: "num muted" }, l.fuel == null ? "–" : `${Math.round(l.fuel * 100)}%`),
            hasEnergy ? h("td", { class: "num muted" }, l.energy == null ? "–" : `${Math.round(l.energy * 100)}%`) : null,
            h("td", { class: "num muted" }, l.wear ? `${Math.round(((l.wear.frontLeft + l.wear.frontRight + l.wear.rearLeft + l.wear.rearRight) / 4) * 100)}%` : "–"),
            h("td", { class: "muted" }, l.frontCompound ? lmu(l.frontCompound) : "–"),
            h("td", { class: "pit-flag" }, l.pit ? t("PIT") : "")))))),
      laps.length && !laps.some((l) => l.sector1 != null)
        ? h("div", { class: "faint", style: { fontSize: "12px", marginTop: "8px" } },
          t("Sector times, fuel and tires are kept for races counted in 1.2 or later, and for older races whose results file was still in LMU's folder."))
        : null,
      h("div", { class: "modal-actions" }, h("button", { class: "btn", onclick: closeModal }, t("Close"))),
    ], { wide: true });
  }

  // ---------- Standings ----------

  /** A class's drivers' and teams' tables, with the player and their team highlighted; a final table marks the champions. */
  function standingsTables(table, rounds, myTeam, { final = false } = {}) {
    const champion = (i) => final && i === 0 ? [" ", h("span", { class: "chip champion" }, t("Champion"))] : null;
    return [
      h("div", { class: "section-title", style: { marginTop: "18px" } }, t("Drivers")),
      h("div", { class: "card quiet", style: { padding: "4px 8px", overflowX: "auto" } },
        h("table", { class: "table" },
          h("thead", {}, h("tr", {},
            h("th", {}, t("Pos")), h("th", {}, t("Driver")), h("th", {}, t("Team")),
            rounds.map((r) => h("th", { class: "num", title: r.eventName }, t("R{n}", { n: r.number }))),
            h("th", { class: "num" }, t("Wins")), h("th", { class: "num" }, t("Poles")), h("th", { class: "num" }, t("Points")))),
          h("tbody", {}, table.drivers.map((d, i) => h("tr", { class: d.isPlayer ? "me" : "" },
            h("td", { class: "pos" }, i + 1),
            h("td", {}, nameOf(d, d.isPlayer), champion(i)), h("td", { class: "muted" }, d.teamName),
            d.roundRanks.map((rank, n) => h("td", { class: "num" + (rank === 1 ? "" : " muted") }, rank ?? { Dnf: t("DNF"), Dq: t("DQ") }[d.roundStatuses?.[n]] ?? "–")),
            h("td", { class: "num" }, d.wins), h("td", { class: "num" }, d.poles),
            h("td", { class: "num", style: { fontWeight: 700 } }, number(+d.points.toFixed(1)))))))),
      table.wildcards ? h("div", { class: "faint", style: { marginTop: "6px" } },
        t("{n} entries are registered for this championship. Any extra cars on the grid are wildcard entries: they race for the win, but they don't score championship points.", { n: table.drivers.length })) : null,
      h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Teams")),
      h("div", { class: "card quiet", style: { padding: "4px 8px", maxWidth: "620px" } },
        h("table", { class: "table" },
          h("thead", {}, h("tr", {}, h("th", {}, t("Pos")), h("th", {}, t("Team")), h("th", { class: "num" }, t("Wins")), h("th", { class: "num" }, t("Points")))),
          h("tbody", {}, table.teams.map((team, i) => h("tr", { class: team.teamName === myTeam ? "me" : "" },
            h("td", { class: "pos" }, i + 1), h("td", {}, team.teamName, champion(i)),
            h("td", { class: "num" }, team.wins), h("td", { class: "num", style: { fontWeight: 700 } }, number(+team.points.toFixed(1))))))))];
  }

  /** A finished season's final standings, opened from the Career tab's season list. */
  async function openSeasonStandings(seasonNumber) {
    const s = await attempt(call("seasonStandings", { id, season: seasonNumber }));
    if (!s) return;
    const classes = s.standings.map((c) => c.carClass);
    let shown = classes.includes(s.carClass) ? s.carClass : classes[0];
    const body = h("div");
    const render = () => {
      const table = s.standings.find((c) => c.carClass === shown);
      put(clear(body), table ? standingsTables(table, s.rounds, s.teamName, { final: true }) : h("div", { class: "empty" }, t("No rounds counted yet.")));
    };
    showModal([
      h("div", { class: "row" },
        h("h2", { style: { margin: 0 } }, t("Season {n} final standings", { n: s.season })),
        h("div", { class: "spacer" }),
        classes.length > 1 ? h("div", { class: "pills" }, classes.map((c) =>
          h("button", { class: "pill" + (c === shown ? " active" : ""), onclick: (e) => {
            shown = c;
            e.currentTarget.parentElement.querySelectorAll(".pill").forEach((p) => p.classList.toggle("active", p === e.currentTarget));
            render();
          } }, chip(c).textContent))) : null),
      body,
      h("div", { class: "modal-actions" }, recapButton(s.season), h("button", { class: "btn", onclick: closeModal }, t("Close"))),
    ], { wide: true });
    render();
  }

  /** The season's own championship, or the other series while only that one has counted a round. */
  function firstStandings() {
    const counted = season().rounds.filter((r) => r.state === "Completed" && !r.guest).map((r) => r.seriesId ?? "");
    return counted.includes("") ? "" : counted[0] ?? "";
  }

  /** The season's own championship ("") or one raced beside it (IMSA). */
  function standings(series = firstStandings()) {
    const tablesFor = () => (series ? data.seriesStandings?.[series] ?? [] : data.standings);
    const carFor = () => (series ? season().series.find((s) => s.id === series)?.car : null) ?? season().car;
    const myClass = carFor().carClass;
    const classes = tablesFor().map((s) => s.carClass);
    let shown = classes.includes(myClass) ? myClass : classes[0];
    const body = h("div");

    // Guest drives sit outside the championship, so they get no column; nor do another series' rounds.
    const done = () => season().rounds.filter((r) => r.state === "Completed" && !r.guest && (r.seriesId ?? "") === series);

    function render() {
      clear(body);
      const table = tablesFor().find((s) => s.carClass === shown);
      if (!table) { put(body, h("div", { class: "empty" }, t("No rounds counted yet."))); return; }
      put(body, standingsTables(table, done().map((r) => ({ number: raceNumber(r), eventName: r.eventName })), carFor().teamName));
    }

    const seriesPills = season().series?.length
      ? h("div", { class: "pills", style: { marginRight: "12px" } },
        [["", seriesName("")], ...season().series.map((s) => [s.id, seriesName(s.id)])].map(([value, label]) =>
          h("button", { class: "pill" + (value === series ? " active" : ""), onclick: () => {
            clear(view);
            put(view, carStrip());
            standings(value);
          } }, label)))
      : null;

    put(view,
      h("div", { class: "row" },
        h("div", { class: "section-title", style: { margin: 0 } }, t("Season {n} standings", { n: season().number })),
        h("div", { class: "spacer" }),
        seriesPills,
        h("div", { class: "pills" }, classes.map((c) =>
          h("button", { class: "pill" + (c === shown ? " active" : ""), onclick: (e) => {
            shown = c;
            e.currentTarget.parentElement.querySelectorAll(".pill").forEach((p) => p.classList.toggle("active", p === e.currentTarget));
            render();
          } }, chip(c).textContent)))),
      done().length ? null : h("div", { class: "faint" }, t("Standings fill in as rounds are counted.")),
      body);
    render();
  }
}
