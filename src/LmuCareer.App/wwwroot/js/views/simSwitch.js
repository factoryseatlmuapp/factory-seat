import { h } from "../dom.js";
import { confirmDialog } from "../app.js";
import { SIM_NAMES } from "./offers.js";
import { t } from "../i18n.js";

// A Factory Seat career moves between sims: a new season, a test day, and back again after it.
// Players won't remember which one comes next, so every crossing is shown and asked about.

/** The sim of the last round raced, test days included; null before the career's first. */
export function lastSim(career) {
  const raced = [...career.pastSeasons, career.currentSeason].flatMap((s) => s.rounds).filter((r) => r.state === "Completed");
  return raced.length ? raced.at(-1).sim ?? "Lmu" : null;
}

const names = (from, to) => ({ sim: SIM_NAMES[to], last: SIM_NAMES[from] });

/** What a round in another sim than the last one means; null when it's the same sim. */
export function roundSwitch(career, round) {
  const from = lastSim(career), to = round.sim ?? "Lmu";
  if (!from || from === to) return null;
  return { from, to, lines: [
    round.test ? t("This test day is in {sim}, not {last}.", names(from, to)) : t("This race is in {sim}, not {last}.", names(from, to)),
    t("Close {last} and open {sim} before you set it up.", names(from, to))] };
}

/** The same for a season about to be signed or started. */
export function seasonSwitch(from, to, number) {
  from ??= "Lmu"; to ??= "Lmu";
  if (from === to) return null;
  return { from, to, lines: [t("Season {number} is in {sim}, not {last}. You'll set up and drive every race there.", { number, ...names(from, to) })] };
}

export function switchBanner(change) {
  return change && h("div", { class: "sim-switch" },
    h("div", { class: "sim-switch-label" }, t("You're switching sims")),
    h("div", { class: "sim-switch-names" }, h("span", { class: "faint" }, SIM_NAMES[change.from]), " → ", SIM_NAMES[change.to]),
    change.lines.map((line) => h("div", {}, line)));
}

/** A test day looks a lot like a race: says it isn't one, and which race comes after it. */
export function testBanner(round, next) {
  return h("div", { class: "sim-switch test-day" },
    h("div", { class: "sim-switch-label" }, t("This is a test day, not a race")),
    h("div", { class: "sim-switch-names" }, t("Practice laps for {team}", { team: round.test.teamName })),
    h("div", {}, t("It doesn't count for your championship. Skip it if you like.")),
    next ? h("div", {}, t("Your next race: {event}.", { event: next })) : null);
}

/** Asks before a crossing; true to go ahead, and straight away when the sim stays the same. */
export async function confirmSwitch(change) {
  if (!change) return true;
  const sim = SIM_NAMES[change.to];
  return confirmDialog(t("Switch to {sim}?", { sim }), change.lines.map((line) => h("p", {}, line)), { confirm: t("Switch to {sim}", { sim }) });
}
