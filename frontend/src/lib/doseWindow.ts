import type { Dose } from "../api";
import { scheduledAt } from "./dates";

/**
 * Where a dose sits relative to the API's action window.
 *
 * The API accepts Take/Skip from a short while before the scheduled time (people often take
 * medicine a little early) until one hour after it (see `DoseService` on the backend). The UI
 * mirrors the rule so buttons only show when they'll work. The server stays authoritative.
 *
 * - `upcoming`: too early to record.
 * - `early`: can already be taken or skipped, but the scheduled time hasn't come yet.
 * - `open`: due now.
 * - `locked`: the window has closed.
 */
export type DoseWindow = "upcoming" | "early" | "open" | "locked";

/**
 * Length of the action window after the scheduled time, in minutes. Set from the server's
 * setting at sign-in (`configureDoseWindow`), so buttons show exactly when the API accepts them.
 */
export let ACTION_WINDOW_MINUTES = 12 * 60;

/**
 * Minutes before the scheduled time from which a dose can be taken or skipped
 * (matches the server's `Doses:EarlyActionMinutes`, default 30; set `VITE_EARLY_ACTION_MINUTES`).
 */
export let EARLY_ACTION_MINUTES = (() => {
  const v = Number(import.meta.env.VITE_EARLY_ACTION_MINUTES);
  return Number.isFinite(v) && v >= 0 && v <= 120 ? v : 30;
})();

/** When a dose first becomes recordable (scheduled time minus the early window). */
export const opensAt = (date: string, dose: Pick<Dose, "time">): Date =>
  new Date(scheduledAt(date, dose.time).getTime() - EARLY_ACTION_MINUTES * 60_000);

/**
 * Classifies a dose as upcoming (too early), open (actionable) or locked (window closed).
 * @param date - The date being viewed (`YYYY-MM-DD`); doses do not carry their own date.
 * @param dose - The dose to classify.
 * @param now - Current time (injectable for tests).
 */
export function doseWindow(date: string, dose: Pick<Dose, "time">, now = new Date()): DoseWindow {
  const at = scheduledAt(date, dose.time).getTime();
  if (now.getTime() < at - EARLY_ACTION_MINUTES * 60_000) return "upcoming";
  if (now.getTime() < at) return "early";
  if (now.getTime() > at + ACTION_WINDOW_MINUTES * 60_000) return "locked";
  return "open";
}

/**
 * Applies the server's dose window (from `GET /doses/window`).
 * @param earlyMinutes - Minutes before the scheduled time a dose can be recorded.
 * @param windowHours - Hours after the scheduled time it can still be recorded.
 */
export function configureDoseWindow(earlyMinutes: number, windowHours: number) {
  if (Number.isFinite(earlyMinutes) && earlyMinutes >= 0) EARLY_ACTION_MINUTES = earlyMinutes;
  if (Number.isFinite(windowHours) && windowHours > 0) ACTION_WINDOW_MINUTES = windowHours * 60;
}
