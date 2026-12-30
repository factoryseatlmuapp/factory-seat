import { h } from "../dom.js";
import { t, mark } from "../i18n.js";

// How careers work: every rule the player's choices run on, in one place. Shown on the new
// career's Path tab and, any time later, as the Career guide on the Career tab.

// 2.0: a Factory Seat career's own ladder, across sims. LMU-only sections hide when the season isn't in LMU.
const FACTORY_SEAT = [
  {
    title: mark("The ladder"),
    lines: [
      mark("Four tiers, Junior to Expert, in each kind of racing: open wheel, GT, touring and prototypes. A tier's series can be in LMU, rFactor 2 or RaceRoom, and every offer says which sim its seat is in."),
      mark("Meet your team's target and teams a tier up call at the season's end. Your pace can ask for more than one season in a tier first; while it does, teams from the tier's other series call."),
      mark("Only the top tier asks for a reputation as well."),
      mark("A team from another kind of racing can offer a seat at your tier or below, never above. Your reputation counts for half there."),
    ],
  },
];

const SECTIONS = [
  {
    lmuOnly: true,
    title: mark("Two roads to Hypercar"),
    lines: [
      mark("GT road: LMGT3 with a privateer, better GT teams, then a make's factory Hypercar."),
      mark("Prototype road: LMP3, LMP2, Hypercar. A team that races more than one class can take you up with it."),
    ],
  },
  {
    title: mark("Loyalty"),
    lines: [
      { lmu: mark("Every season with a make (LMGT3, LMGTE, Hypercar) or a team (LMP3, LMP2) builds loyalty: being there counts, results count more."),
        elsewhere: mark("Every season with a team builds loyalty: being there counts, results count more.") },
      mark("Unknown, On their radar, Development driver, then Factory driver with a make or Team leader with a team. Makes and teams that know you call more often."),
    ],
  },
  {
    title: mark("Leaving a team"),
    lines: [
      mark("Left on good terms, with your contract done: your loyalty stays where it was."),
      mark("Walked away from a new deal: it drops, more if the team was a front-runner, less if you stepped up. It fades from your second season away."),
      mark("Broke a contract, or chose a rival: the bridge is burned. Loyalty there builds back slowly."),
    ],
  },
  {
    title: mark("Reputation and team prestige"),
    lines: [
      mark("No limit on what a great season earns. What a bad one costs is capped by the team: 16 at a front-runner, 13 in the midfield, 12 at the back."),
      mark("Your deal multiplies the season's gains and losses. Teams open at their prestige: front-runners ×1.3, midfield ×1.1, the back of the grid ×1.0."),
      mark("Giant-killer: finish P7, P5 or P3 with a back-marker for +3, +5 or +8."),
      mark("Races count in full from 45 minutes; shorter races count their share (20 minutes is 44%)."),
      mark("Triple Crown: win Daytona, Sebring or Le Mans in a race of 6 hours or more for +10."),
    ],
  },
  {
    title: mark("Talking terms"),
    lines: [
      mark("Most offers can be haggled: gains, losses and up to 3 perks. You get two counters; the team's second reply is its final offer."),
      mark("Each counter risks the team walking away, more when your season fell short of what it expects. Talking never costs reputation, and other teams don't hear about it."),
      mark("After a season that fell short, with only back-marker seats left, there's no haggling: take a seat or retire."),
    ],
  },
  {
    lmuOnly: true,
    title: mark("Three doors to Hypercar"),
    lines: [
      mark("Factory driver for a make (or team) with a Hypercar: its team calls from reputation 50."),
      mark("The prototype road: reputation 60 and two strong LMP3 or LMP2 seasons."),
      mark("Reputation 70 on its own: smaller Hypercar teams call, whatever you race. The tougher road."),
    ],
  },
  {
    title: mark("Test days and guest drives"),
    lines: [
      mark("Before a season, a team a class up (or from the other road) may offer a test day: 8 laps in their car in practice, against the fastest AI lap. Impress them and they call when the season's over. Fall short and nothing's lost."),
      mark("A big win can bring a test day straight after it."),
      { lmu: mark("Guest drives at Daytona, Sebring and Petit Le Mans are one-off races in another team's car.") },
    ],
  },
  {
    lmuOnly: true,
    title: mark("Team status and IMSA"),
    lines: [
      mark("Teams are struggling, stable, growing, or front-runners with the budget. A small team that wins the title grows."),
      mark("Teams with the money also run IMSA, beside the WEC: a seat can come with both, each with its own standings. A make that rates you can place you with a partner team there."),
      mark("IMSA needs at least three of its rounds in packs you own."),
    ],
  },
  {
    title: mark("Rivals"),
    lines: [
      mark("An AI driver you keep making contact with, or keep finishing next to, becomes a rival. Choosing their team counts as joining a rival."),
    ],
  },
];

/**
 * The rules, one collapsible section each; `open` opens them all. factorySeat adds the 2.0 ladder;
 * lmu false (a season in another sim) leaves out what only LMU has.
 */
export function careerGuide({ open = false, factorySeat = false, lmu = true } = {}) {
  const pick = (line) => (typeof line === "string" ? line : lmu ? line.lmu : line.elsewhere);
  return h("div", { class: "guide" },
    [...(factorySeat ? FACTORY_SEAT : []), ...SECTIONS.filter((s) => lmu || !s.lmuOnly)].map((s) => h("details", { class: "guide-section", open },
      h("summary", {}, t(s.title)),
      s.lines.map(pick).filter(Boolean).map((line) => h("p", {}, t(line))))));
}
