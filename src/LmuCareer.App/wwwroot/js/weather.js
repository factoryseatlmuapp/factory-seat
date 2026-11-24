// 1.5.1: random weather (Mauro's idea). The weather is rolled in the app (Weather.cs); this names it.
import { h } from "./dom.js";
import { t, lmu, mark } from "./i18n.js";

/** The career's weather options, with what each means. */
export const WEATHER_MODES = [
  ["Off", mark("Off"), mark("Set LMU's weather however you like.")],
  ["Simplified", mark("Simplified"), mark("Each session dry or wet, rolled from how often it really rains there.")],
  ["Complete", mark("Complete"), mark("A sky and a temperature for each of the five parts of every session, for LMU's weather editor.")],
];

/** LMU's skies by number, as its weather editor lists them: 0–4 dry, 5–10 rain. */
const SKIES = [mark("Clear"), mark("Light Clouds"), mark("Partially Cloudy"), mark("Mostly Cloudy"), mark("Overcast"),
  mark("Cloudy & Drizzle"), mark("Cloudy & Light Rain"), mark("Overcast & Light Rain"), mark("Overcast & Rain"),
  mark("Overcast & Heavy Rain"), mark("Overcast & Storm")];

export const isWet = (sky) => sky > 4;
export const skyName = (sky) => (SKIES[sky] ? lmu(SKIES[sky]) : String(sky));

/** A temperature LMU stores in °C, in the player's LMU units. */
export function temperature(celsius, fahrenheit) {
  return fahrenheit ? `${Math.round(celsius * 9 / 5 + 32)} °F` : `${celsius} °C`;
}

/** One session's five parts as chips: sky, then temperature. */
export function weatherSlots(slots, fahrenheit) {
  return h("div", { class: "wx-slots" }, slots.map((s, i) =>
    h("div", { class: "wx-slot" + (isWet(s.sky) ? " wet" : ""), title: t("Part {n} of {total}", { n: i + 1, total: slots.length }) },
      h("span", { class: "wx-part" }, String(i + 1)),
      h("b", {}, skyName(s.sky)),
      h("small", {}, temperature(s.temperature, fahrenheit)))));
}
