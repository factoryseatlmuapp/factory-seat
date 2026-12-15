import { t, number } from "./i18n.js";
import { formatMinutes } from "./app.js";

// Shared by the trophy room and the season card.

/** Track folder → [the trophy's landmark, the short name on its plaque]. */
export const TRACKS = {
  LeMans_2023: ["lemans", "Le Mans"], Spa_2023: ["spa", "Spa"], Monza_2023: ["monza", "Monza"],
  Sebring_2023: ["sebring", "Sebring"], BahrainWEC_2023: ["bahrain", "Bahrain"], PortimaoWEC_2023: ["portimao", "Portimão"],
  FujiWEC_2023: ["fuji", "Fuji"], ImolaWEC_2024: ["imola", "Imola"], CotAWEC_2024: ["cota", "COTA"],
  Interlagos_2024: ["interlagos", "Interlagos"], Qatar_2024: ["qatar", "Qatar"], Silverstone_2025: ["silverstone", "Silverstone"],
  PaulRicard_2025: ["paulricard", "Paul Ricard"], Barcelona_2025: ["barcelona", "Barcelona"], Daytona_2026: ["daytona", "Daytona"],
  LagunaSeca_2026: ["laguna", "Laguna Seca"], RoadAtlanta_2026: ["roadatlanta", "Road Atlanta"], LongBeach_2026: ["longbeach", "Long Beach"],
  Indianapolis_2026: ["indianapolis", "Indianapolis"], WatkinsGlen_2026: ["watkinsglen", "Watkins Glen"],
};

/** The same circuit in the other sims, by the folder its trophy goes under: a win in any sim is a plate on the one cup. */
const SAME_CIRCUIT = {
  Spa_2023: ["SpaFrancorchamps_2020", "13255"], Monza_2023: ["Monza_2021", "1670"], Sebring_2023: ["Sebring_2018"],
  BahrainWEC_2023: ["BahrainIC_2022"], PortimaoWEC_2023: ["Portugal_2009", "1771"], ImolaWEC_2024: ["Imola18_2018"],
  Interlagos_2024: ["SaoPaulo_2013"], Silverstone_2025: ["4038"], Daytona_2026: ["Daytona_2022", "8366"],
  LagunaSeca_2026: ["LagunaSeca_2022", "1855"], LongBeach_2026: ["LongBeach_2022"], Indianapolis_2026: ["Indianapolis_2020"],
  WatkinsGlen_2026: ["9176"], Zandvoort_2020: ["10781"], Malaysia_2007: ["6340"], Nurburgring_2018: ["1690"], BrandsHatch_2021: ["9472"],
};
const CIRCUIT_OF = Object.fromEntries(Object.entries(SAME_CIRCUIT).flatMap(([circuit, folders]) => folders.map((f) => [f, circuit])));
export const circuitOf = (folder) => CIRCUIT_OF[folder] ?? folder;

/** Plaque names for circuits LMU doesn't have, where the full one is too long to read. */
const SHORT_NAMES = {
  Zandvoort_2020: "Zandvoort", Malaysia_2007: "Sepang", ISI_Montreal_2000: "Montreal", NolaMP_2016: "NOLA", Portland_2019: "Portland",
  LimeRockPark_2021: "Lime Rock", AtlantaMP_2014: "Atlanta Motorsports Park", WorldWideRaceway_2022: "World Wide Technology", Virginia18_2018: "VIR",
  Mores_2013: "Mores", Guapore_2018: "Guaporé", DiriyahFE_2020: "Riyadh", HongKong_2018: "Hong Kong", RomeFE_2020: "Rome", BerlinFE_2020: "Berlin",
  NewYorkFE_2020: "New York", LondonFE_2022: "London", Zolder_2024: "Zolder", Donington_2021: "Donington",
  6657: "Motegi", 1692: "Hockenheim", 12505: "Oschersleben",
};
export const plaqueName = (track) => TRACKS[track.folder]?.[1] ?? SHORT_NAMES[track.folder] ?? track.name;

export const CLASS_LABEL = { Hyper: "HYPERCAR", LMP2: "LMP2", LMP3: "LMP3", GT3: "GT3", GTE: "GTE" };
/** The records board, in order: name, how a value reads, and how the best is picked across careers. */
export const RECORDS = [
  ["wins-in-a-season", () => t("Most wins in a season"), (v) => (v === 1 ? t("1 win") : t("{n} wins", { n: v }))],
  ["poles-in-a-season", () => t("Most poles in a season"), (v) => (v === 1 ? t("1 pole") : t("{n} poles", { n: v }))],
  ["win-streak", () => t("Longest win streak"), (v) => t("{n} in a row", { n: v })],
  ["title-margin", () => t("Biggest title margin"), (v) => t("{n} points", { n: number(v) })],
  ["loyalty-streak", () => t("Longest loyalty streak"), (v) => (v === 1 ? t("1 season") : t("{n} seasons", { n: v }))],
  ["fastest-to-hypercar", () => t("Fastest climb to Hypercar"), (v) => t("Season {n}", { n: v }), "lowest"],
  ["longest-win", () => t("Longest race won"), (v) => formatMinutes(v)],
  ["hours-raced", () => t("Hours raced"), (v) => t("{n} h", { n: number(v) }), "sum"],
];
