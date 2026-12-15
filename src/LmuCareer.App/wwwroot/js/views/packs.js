import { h } from "../dom.js";
import { t, mark } from "../i18n.js";

// The DLC checklist: which packs the player owns. Used when starting a career and to change a
// career's packs later (bought one since, or ticked one by mistake).

export const PACK_GROUPS = [
  { title: mark("2024 season packs"), ids: ["2024-1", "2024-2", "2024-3", "2024-4", "2024-5"] },
  { title: mark("European Le Mans packs"), ids: ["elms-1", "elms-2", "elms-3"] },
  { title: mark("US track packs"), ids: ["us-1", "us-2", "us-3"] },
];

const ALL = PACK_GROUPS.flatMap((g) => g.ids);

/**
 * The checklist. owned: pack ids ticked. onChange(newOwned) is called with the whole new list on
 * every change; the caller re-renders.
 */
export function packChecklist(cat, owned, onChange) {
  const allOwned = ALL.every((id) => owned.includes(id));
  // The list also holds RaceRoom's ticks, so "Clear all" and "I own everything" leave those alone.
  const others = owned.filter((id) => !ALL.includes(id));
  const toggle = (id) => onChange(owned.includes(id) ? owned.filter((p) => p !== id) : [...owned, id]);

  const packRow = (id) => {
    const pack = cat.packs.find((p) => p.id === id);
    const contents = [...cat.tracks.filter((track) => track.pack === id).map((track) => track.name), ...cat.cars.filter((c) => c.pack === id).map((c) => c.name)];
    return h("div", { class: "setting clickable", onclick: () => toggle(id) },
      h("div", { class: "label" }, pack.name, h("small", {}, contents.join(" · ") || t("Not released yet"))),
      h("div", { class: "value" }, h("button", { class: "toggle" + (owned.includes(id) ? " on" : ""), "data-sound": "none", tabindex: "-1" })));
  };

  return [
    h("div", { class: "row" },
      h("button", { class: "btn ghost small", onclick: () => onChange(allOwned ? others : [...others, ...ALL]) }, allOwned ? t("Clear all") : t("I own everything")),
      h("span", { class: "faint" }, t("A Race Control Pro+ subscription unlocks every pack."))),
    h("div", { class: "rows-title" }, t("Base game"), h("span", { class: "faint", style: { fontSize: "16px" } }, t("Always included"))),
    h("div", { class: "rows" },
      h("div", { class: "setting" },
        h("div", { class: "label" }, "Le Mans Ultimate",
          h("small", {}, cat.tracks.filter((track) => track.pack === "base").map((track) => track.name).join(" · "))),
        h("div", { class: "value" }, h("button", { class: "toggle on", disabled: true })))),
    PACK_GROUPS.map((g) => [h("div", { class: "rows-title" }, t(g.title)), h("div", { class: "rows" }, g.ids.map(packRow))]),
  ];
}

const TIER_ORDER = ["Junior", "Mid", "Advanced", "Expert"];
const TIERS = { Junior: mark("Junior"), Mid: mark("Mid"), Advanced: mark("Advanced"), Expert: mark("Expert") };

/**
 * 2.0: RaceRoom's paid cars and tracks, ticked one by one as RaceRoom sells them. Cars are grouped
 * under the series they race in; free content always counts and isn't listed to tick.
 */
export function raceRoomChecklist(cat, series, owned, onChange) {
  const toggle = (id) => onChange(owned.includes(id) ? owned.filter((p) => p !== id) : [...owned, id]);
  const setAll = (ids, on) => onChange(on ? [...new Set([...owned, ...ids])] : owned.filter((p) => !ids.includes(p)));
  const paid = (x) => x.pack && x.pack !== "base";

  const row = (item, small) => h("div", { class: "setting clickable", onclick: () => toggle(item.pack) },
    h("div", { class: "label" }, item.name, small ? h("small", {}, small) : null),
    h("div", { class: "value" }, h("button", { class: "toggle" + (owned.includes(item.pack) ? " on" : ""), "data-sound": "none", tabindex: "-1" })));

  const group = (title, note, items, small) => {
    const ids = items.map((x) => x.pack);
    const all = ids.every((id) => owned.includes(id));
    return [
      h("div", { class: "rows-title", style: { gap: "12px", alignItems: "center" } }, title,
        h("span", { class: "faint", style: { fontSize: "16px" } }, note),
        h("div", { class: "spacer" }),
        h("button", { class: "btn ghost small", onclick: () => setAll(ids, !all) }, all ? t("Clear") : t("Tick all"))),
      h("div", { class: "rows" }, items.map((x) => row(x, small?.(x)))),
    ];
  };

  const free = [...cat.cars.filter((c) => !paid(c)).map((c) => c.name), ...cat.tracks.filter((tr) => !paid(tr)).map((tr) => tr.name)];
  const raced = [...series]
    .sort((a, b) => TIER_ORDER.indexOf(a.tier) - TIER_ORDER.indexOf(b.tier))
    .map((s) => ({ s, cars: cat.cars.filter((c) => c.class === s.carClass && paid(c)) }))
    .filter((x) => x.cars.length);

  const everything = [...new Set([...raced.flatMap((x) => x.cars), ...cat.tracks.filter(paid)].map((x) => x.pack))];
  const allOwned = everything.every((id) => owned.includes(id));

  return [
    h("div", { class: "row" },
      h("button", { class: "btn ghost small", onclick: () => setAll(everything, !allOwned) }, allOwned ? t("Clear all") : t("I own everything"))),
    h("div", { class: "rows-title" }, t("Free content"), h("span", { class: "faint", style: { fontSize: "16px" } }, t("Always included"))),
    h("div", { class: "rows" },
      h("div", { class: "setting" },
        h("div", { class: "label" }, "RaceRoom", h("small", {}, free.join(" · "))),
        h("div", { class: "value" }, h("button", { class: "toggle on", disabled: true })))),
    raced.map(({ s, cars }) => group(s.name, t(TIERS[s.tier] ?? s.tier), cars)),
    group(t("Tracks"), t("Paid tracks Factory Seat races at"), cat.tracks.filter(paid), (tr) => [tr.location, tr.country].filter(Boolean).join(", ")),
  ];
}
