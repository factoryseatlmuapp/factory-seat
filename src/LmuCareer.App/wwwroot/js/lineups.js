// 1.5.1: who can call the player (carbdaymau's season notes). The filter is in the app (Lineups.cs); this names it.
import { mark } from "./i18n.js";

/** The career's lineup options, with what each means. */
export const LINEUPS = [
  ["Open", mark("Open"), mark("Any team on LMU's grids can call, in any car LMU has for it, whatever the year.")],
  ["TrueToLife", mark("True to life"), mark("Only the real grid: teams and cars that raced this year. Guest drives at IMSA races come in cars that ran in IMSA.")],
];
