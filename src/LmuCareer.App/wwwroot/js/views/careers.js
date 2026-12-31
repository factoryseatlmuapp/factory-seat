import { call } from "../api.js";
import { h, put, chip } from "../dom.js";
import { setChrome, go, attempt, allCatalogs, confirmDialog, showModal, closeModal, toast } from "../app.js";
import { t, dateTime } from "../i18n.js";
import { hallCard } from "../newGamePlus.js";
import { runTour, tourRunning, tourSeen, markTours } from "../tour.js";

// Home: continue a career, or start a new one. Laid out like LMU's Race Weekend screen.

export async function careersView(view) {
  setChrome({ crumb: t("Careers") });
  const careers = await call("listCareers");
  const hall = await call("hallOfFame").catch(() => ({ entries: [] }));
  const cat = await allCatalogs();
  // rF2's name in results can be just the version ("Cup"), so the folder, when known, names it.
  const carName = (carType, folder) => (folder && cat.cars.find((c) => c.folder === folder)?.name)
    ?? cat.cars.find((c) => c.carTypes.includes(carType))?.name ?? carType;

  const list = careers.length === 0
    ? h("div", { class: "empty" }, t("No careers yet. Start one on the right."))
    : careers.map(careerCard);

  put(view,
    h("div", { class: "row", style: { alignItems: "flex-start", gap: "24px" } },
      h("div", { style: { flex: "0 0 400px" } },
        h("div", { class: "row" },
          h("div", { class: "section-title" }, t("Continue")),
          h("div", { class: "spacer" }),
          h("button", { class: "btn ghost small", onclick: importCareer }, t("Import"))),
        h("div", { class: "stack" }, list)),
      h("div", { style: { flex: "1" } },
        h("div", { class: "section-title" }, t("New career")),
        h("div", { class: "card clickable new-card", onclick: () => go("#/new") },
          h("div", { class: "row", style: { marginBottom: "auto", justifyContent: "flex-end" } },
            // 2.0: careers run across three sims, not just LMU's classes.
            ["Le Mans Ultimate", "rFactor 2", "RaceRoom"].map((sim) => h("span", { class: "offer-kind" }, sim))),
          h("div", { class: "card-title" }, t("Start a career")),
          h("div", { class: "muted" }, hall.entries.length
            ? t("From a junior seat to the top of the ladder, one season at a time. New Game+ is open for LMU careers: pick it on the first step.")
            : t("From a junior seat to the top of the ladder, one season at a time."))),
        hall.entries.length ? [
          h("div", { class: "section-title", style: { marginTop: "24px" } }, t("Hall of Fame")),
          h("div", { class: "stack" }, [...hall.entries].sort((a, b) => b.retiredAt.localeCompare(a.retiredAt)).map(hallCard))] : null)));

  // New in 2.0, once, for a player who already has careers. With none yet there's nothing to compare it to.
  if (!tourSeen("home")) {
    if (careers.length === 0) markTours("home");
    else startTour();
  }

  function startTour() {
    if (tourRunning() || !view.isConnected || !document.querySelector(".new-card")) return;
    if (document.getElementById("intro") || document.querySelector(".modal")) return setTimeout(startTour, 500);
    runTour([
      { target: () => document.querySelector(".new-card"),
        title: t("New in 2.0: three sims, one career"),
        text: t("A Factory Seat career takes one driver from a junior seat to the top, across Le Mans Ultimate, RaceRoom and rFactor 2. It only offers seats in the sims you have. Start one here.") },
      careers.some((c) => c.kind !== "FactorySeat") ? { target: () => document.querySelector(".lmu-career"),
        title: t("Your LMU careers are safe"),
        text: t("They're still LMU careers, and they open right where you left them.") } : null,
    ].filter(Boolean), () => markTours("home"));
  }

  function careerCard(c) {
    const done = c.roundsTotal > 0 ? Math.round((100 * c.roundsDone) / c.roundsTotal) : 0;
    return h("div", { class: "card clickable" + (c.kind === "FactorySeat" ? "" : " lmu-career"), onclick: () => go(`#/career/${c.id}`) },
      h("div", { class: "row" },
        h("h3", {}, c.name),
        h("div", { class: "spacer" }),
        c.newGamePlus ? h("span", { class: "ngp-chip" }, t("NG+")) : null,
        c.kind === "FactorySeat" ? h("span", { class: "ngp-chip" }, t("Factory Seat")) : null,
        c.retired ? h("span", { class: "faint" }, c.retiredNoSeat ? t("Retired, no seat") : t("Retired")) : null,
        chip(c.carClass)),
      h("div", { class: "muted", style: { marginTop: "4px" } },
        [carName(c.carType, c.carFolder), t("Season {number}", { number: c.seasonNumber }),
          t("{roundsDone} of {roundsTotal} rounds", { roundsDone: c.roundsDone, roundsTotal: c.roundsTotal }),
          t("Reputation {n}", { n: Math.round(c.reputation) })].filter(Boolean).join(" · ")),
      h("div", { style: { height: "3px", background: "var(--border-soft)", margin: "10px 0 8px" } },
        h("div", { style: { width: `${done}%`, height: "100%", background: "var(--good)" } })),
      h("div", { class: "row" },
        h("span", { class: "faint", style: { fontSize: "12px" } }, t("Last played {date}", { date: dateTime(c.lastPlayedAt) })),
        h("div", { class: "spacer" }),
        h("button", { class: "btn ghost small", onclick: (e) => { e.stopPropagation(); rename(c); } }, t("Rename")),
        h("button", { class: "btn ghost small", onclick: (e) => { e.stopPropagation(); exportCareer(c); } }, t("Export")),
        h("button", { class: "btn ghost small", onclick: (e) => { e.stopPropagation(); remove(c); } }, t("Delete"))));
  }

  function rename(c) {
    const input = h("input", { class: "input big", value: c.name, maxlength: "40" });
    const save = async () => {
      if (await attempt(call("renameCareer", { id: c.id, name: input.value }))) { closeModal(); go("#/careers"); }
    };
    showModal([
      h("h2", {}, t("Rename career")),
      input,
      h("div", { class: "modal-actions" },
        h("button", { class: "btn ghost", onclick: closeModal, "data-sound": "back" }, t("Cancel")),
        h("button", { class: "btn", onclick: save, "data-sound": "confirm" }, t("Save"))),
    ]);
    input.addEventListener("keydown", (e) => { if (e.key === "Enter") save(); });
    input.select();
  }

  async function exportCareer(c) {
    const result = await attempt(call("exportCareer", { id: c.id }));
    if (result?.exported) toast(t("Exported \"{name}\".", { name: c.name }));
  }

  async function importCareer() {
    const result = await attempt(call("importCareer"));
    if (result?.imported) { toast(t("Career imported.")); go("#/careers"); }
  }

  async function remove(c) {
    const ok = await confirmDialog(t("Delete career?"),
      t("\"{name}\" and its backups will be deleted. Races it counted become free for other careers. This can't be undone.", { name: c.name }),
      { confirm: t("Delete"), danger: true });
    if (ok && (await attempt(call("deleteCareer", { id: c.id }))) !== undefined) go("#/careers");
  }
}
