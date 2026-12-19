import type { MedicineInput } from "../api";
import { today } from "../lib/dates";

/** Conditions offered in pickers. "Other" lets users track medicines for unlisted conditions. */
export const conditions = [
  "Type 2 diabetes",
  "Type 1 diabetes",
  "Hypertension (high blood pressure)",
  "High cholesterol",
  "Asthma",
  "COPD",
  "Chronic kidney disease",
  "Osteoarthritis",
  "Depression",
  "Anxiety disorder",
  "Hypothyroidism",
  "GERD / acid reflux",
  "Chronic pain",
  "Other",
];

/** Caregiver-to-patient relationships. */
export const relationships = [
  "Parent",
  "Spouse",
  "Child",
  "Sibling",
  "Grandparent",
  "Relative",
  "Friend",
  "Professional caregiver",
  "Other",
];

/** Medicine forms (drives the icon shown on dose rows). */
export const forms = ["Pill", "Injection", "Syrup", "Drops", "Inhaler", "Powder", "Other"];

/** Weekday codes accepted by the API for `specificDays` schedules. */
export const days = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

/** Liquids a medicine can be taken with. */
export const liquids = ["No liquid needed", "Lukewarm water", "Milk", "Juice"];

/** The device's own IANA time zone (e.g. "Asia/Kolkata"), or undefined if the browser doesn't say. */
export const deviceTimeZone = (): string | undefined => {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || undefined;
  } catch {
    return undefined;
  }
};

/** Short "UTC+05:30" style offset for a zone, for list labels. */
const offsetLabel = (zone: string): string => {
  try {
    const part = new Intl.DateTimeFormat("en-US", { timeZone: zone, timeZoneName: "longOffset" })
      .formatToParts(new Date())
      .find((p) => p.type === "timeZoneName")?.value;
    return part === "GMT" ? "UTC+00:00" : (part || "").replace("GMT", "UTC");
  } catch {
    return "";
  }
};

/**
 * Every IANA time zone the browser knows (falls back to a short list on old browsers),
 * with the device's zone first.
 */
export const timeZones: { id: string; label: string }[] = (() => {
  const intl = Intl as unknown as { supportedValuesOf?: (key: string) => string[] };
  let ids: string[] = [];
  try {
    ids = intl.supportedValuesOf?.("timeZone") ?? [];
  } catch {
    ids = [];
  }
  if (!ids.length) ids = ["Asia/Kolkata", "UTC", "America/New_York", "Europe/London"];
  if (!ids.includes("UTC")) ids = [...ids, "UTC"];
  const device = deviceTimeZone();
  if (device && !ids.includes(device)) ids = [device, ...ids];
  const list = ids.map((id) => {
    const offset = offsetLabel(id);
    return { id, label: `${id.replace(/_/g, " ")}${offset ? ` (${offset})` : ""}` };
  });
  return device
    ? [
        ...list
          .filter((z) => z.id === device)
          .map((z) => ({ ...z, label: `${z.label} · this device` })),
        ...list.filter((z) => z.id !== device),
      ]
    : list;
})();

/** Returns a fresh medicine draft with sensible defaults for the wizard. */
export const blank = (): MedicineInput => ({
  name: "",
  strength: "",
  form: "Pill",
  condition: "",
  frequencyPattern: "daily",
  specificDays: [],
  cycleEvery: 1,
  cycleUnit: "days",
  times: [], // no default time: the user must choose each dose time
  doseAmount: "", // required: chosen per medicine form
  liquid: "No liquid needed",
  withFood: false,
  startDate: today(),
  durationType: "ongoing",
  durationValue: 30,
  durationUnit: "days",
  supplyCount: 30,
  refillThreshold: 7,
  isRecurring: true,
});

/**
 * Describes a medicine's frequency in plain words.
 * @param m - Medicine (only schedule fields are read).
 */
export function frequencyLabel(
  m: Pick<MedicineInput, "frequencyPattern" | "specificDays" | "cycleEvery" | "cycleUnit">,
): string {
  switch (m.frequencyPattern) {
    case "daily":
      return "Every day";
    case "everyOtherDay":
      return "Every other day";
    case "specificDays":
      return (m.specificDays || []).join(", ") || "Specific days";
    default:
      return `Every ${m.cycleEvery} ${m.cycleUnit}`;
  }
}

/**
 * True when a medicine record is no longer current because its schedule was rescheduled
 * into a newer record (from `endedOn`).
 * @param m - Medicine.
 * @param date - Date to test, defaults to today.
 */
export function isEnded(m: { endedOn?: string | null }, date = today()): boolean {
  return !!m.endedOn && m.endedOn <= date;
}

/**
 * True when the medicine is paused on the given date.
 * @param m - Medicine with optional pause range.
 * @param date - Date to test (`YYYY-MM-DD`), defaults to today.
 */
export function isPausedOn(
  m: { pauseStartDate?: string | null; pauseEndDate?: string | null },
  date = today(),
): boolean {
  return (
    !!m.pauseStartDate && m.pauseStartDate <= date && (!m.pauseEndDate || m.pauseEndDate >= date)
  );
}

/**
 * The schedule version in force on a date (falls back to the medicine's current times).
 * @param m - Medicine with its `scheduleHistory`.
 * @param date - `YYYY-MM-DD`; defaults to today.
 */
export function scheduleOn(
  m: {
    times: string[];
    scheduleHistory?: { validFrom: string; validTo?: string | null; times: string[] }[] | null;
  },
  date = today(),
): { validFrom?: string; validTo?: string | null; times: string[] } {
  const versions = m.scheduleHistory ?? [];
  return (
    versions.find((v) => v.validFrom <= date && (!v.validTo || date < v.validTo)) ??
    versions[0] ?? { times: m.times }
  );
}
