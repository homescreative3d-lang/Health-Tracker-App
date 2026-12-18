import { useEffect, useState } from "react";
import { ArrowRight, CalendarClock, Info, Repeat } from "lucide-react";
import type { Dose, Medicine } from "../../api";
import { addDays, dateLabel, fmtTime, longDate, today } from "../../lib/dates";
import { Field } from "../../components/Field";
import { InlineError } from "../../components/InlineError";
import { FieldError, focusFirstInvalid } from "../../components/FieldError";
import { Modal } from "../../components/Modal";
import { TimePicker } from "../../components/TimePicker";
import { MedicineArt } from "../../components/art/MedicineArt";

type Mode = "dose" | "schedule";

/** Validation messages by field. */
type Errors = Partial<
  Record<"date" | "time" | "effective" | "times" | "reason" | "general", string>
>;

type RescheduleDialogProps = {
  /** The dose being moved (absent when opened from a medicine card: schedule mode only). */
  dose?: Dose | null;
  /** The medicine (required for schedule mode). */
  medicine?: Medicine | null;
  /** Today's doses for the patient (when loaded), to explain when a same-day change starts tomorrow. */
  todayDoses?: Dose[];
  onClose: () => void;
  /** Moves one dose; resolves true on success. */
  onRescheduleDose: (d: Dose, date: string, time: string, reason: string) => Promise<boolean>;
  /** Changes the medicine's times from a date; resolves true on success. */
  onRescheduleMedicine: (
    m: Medicine,
    effectiveDate: string,
    times: string[],
    reason: string,
  ) => Promise<boolean>;
};

/**
 * Reschedule flow with two options:
 * - **Just this dose**: move one occurrence to another date/time. The original shows
 *   "Moved to …", the new one is badged "Rescheduled", and the care team is notified.
 * - **Whole schedule**: change the medicine's dose times from a date onwards; earlier history
 *   stays as it was and the medicine is marked "Rescheduled".
 * A before → after preview shows exactly what will change before confirming.
 */
export function RescheduleDialog({
  dose,
  medicine,
  todayDoses,
  onClose,
  onRescheduleDose,
  onRescheduleMedicine,
}: RescheduleDialogProps) {
  const [mode, setMode] = useState<Mode>(dose ? "dose" : "schedule");
  const [date, setDate] = useState(dose?.date && dose.date >= today() ? dose.date : today());
  const [time, setTime] = useState<string[]>([]); // no default time
  const [effective, setEffective] = useState(today());
  const [times, setTimes] = useState<string[]>(medicine?.times ? [...medicine.times] : []);
  // Field → message from the last submit; each clears as soon as its field is fixed.
  const [errors, setErrors] = useState<Errors>({});
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const name = dose?.medName || medicine?.name || "Medicine";
  const form = dose?.form || medicine?.form || "Pill";

  // A whole-schedule change from today keeps today as it was when today's dose under the old
  // times is already recorded (or none of the new times is still ahead today): no double dose.
  const nowHHmm = new Date().toTimeString().slice(0, 5);
  const recordedToday = (todayDoses || []).filter(
    (d) => d.medicineId === medicine?.id && (d.status === "taken" || d.status === "skipped"),
  );
  const startsTomorrow =
    mode === "schedule" &&
    effective === today() &&
    times.length > 0 &&
    (recordedToday.length > 0 || !times.some((t) => t > nowHHmm));

  /** Every problem with the current input, keyed by field. */
  const problems = (): Errors => {
    const e: Errors = {};
    if (mode === "dose") {
      if (!date) e.date = "Choose a date.";
      if (!time[0]) e.time = "Choose the new time, then press Set time.";
      else if (date && new Date(`${date}T${time[0]}:00`).getTime() <= Date.now())
        e.time = "Choose a time later than now.";
    } else {
      if (!times.length) e.times = "Add at least one dose time.";
      if (effective < today()) e.effective = "The new schedule can't start in the past.";
      else if (
        times.length &&
        [...times].sort().join() === [...(medicine?.times || [])].sort().join()
      )
        e.times = "Nothing has changed. Pick a different start date or dose time.";
    }
    if (reason.trim().length < 3)
      e.reason = "Add a short reason. It's saved in the change history.";
    return e;
  };

  useEffect(() => {
    setErrors((prev) => {
      const keys = Object.keys(prev) as (keyof Errors)[];
      if (!keys.length) return prev;
      const now = problems();
      const next: Errors = {};
      for (const k of keys) if (now[k] && k !== "general") next[k] = now[k];
      return next;
    });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [mode, date, time, effective, times, reason]);

  /** Validates the active mode and submits it. */
  const submit = async () => {
    if (mode === "schedule" && !medicine)
      return setErrors({ general: "This medicine couldn't be found. Refresh and try again." });
    const e = problems();
    if (Object.keys(e).length) {
      setErrors(e);
      requestAnimationFrame(() => focusFirstInvalid(document.querySelector(".reschedule-modal")));
      return;
    }
    setErrors({});
    setBusy(true);
    const ok =
      mode === "dose"
        ? !!dose && (await onRescheduleDose(dose, date, time[0], reason.trim()))
        : await onRescheduleMedicine(medicine!, effective, times, reason.trim());
    setBusy(false);
    if (ok) onClose();
  };

  return (
    <Modal
      title={`Reschedule ${name}`}
      kicker={dose ? `${dose.patientName}` : undefined}
      icon={<MedicineArt form={form} size={40} />}
      onClose={onClose}
      className="reschedule-modal"
      actions={
        <>
          <button className="btn soft" onClick={onClose}>
            Cancel
          </button>
          <button className="btn primary" onClick={submit} disabled={busy}>
            <CalendarClock size={16} aria-hidden="true" />
            {busy ? "Rescheduling…" : mode === "dose" ? "Move this dose" : "Change schedule"}
          </button>
        </>
      }
    >
      {dose && (
        <div className="segmented resched-tabs" role="tablist" aria-label="What to reschedule">
          <button
            role="tab"
            aria-selected={mode === "dose"}
            className={mode === "dose" ? "selected" : ""}
            onClick={() => setMode("dose")}
          >
            <CalendarClock size={15} aria-hidden="true" /> Just this dose
          </button>
          <button
            role="tab"
            aria-selected={mode === "schedule"}
            className={mode === "schedule" ? "selected" : ""}
            onClick={() => setMode("schedule")}
            disabled={!medicine}
          >
            <Repeat size={15} aria-hidden="true" /> Whole schedule
          </button>
        </div>
      )}

      {mode === "dose" && dose && (
        <div className="resched-panel" key="dose">
          <div className="form-grid">
            <Field label="New date" required error={errors.date}>
              <input
                className="input"
                type="date"
                min={today()}
                value={date}
                onChange={(e) => setDate(e.target.value)}
              />
            </Field>
            <div className={errors.time ? "field full-field has-error" : "field full-field"}>
              <span className="field-label">
                New time <em>required</em>
              </span>
              <TimePicker times={time} onChange={setTime} single />
              {errors.time && <FieldError>{errors.time}</FieldError>}
            </div>
          </div>
          <div className="resched-preview" aria-live="polite">
            <div className="resched-slot from">
              <small>Now</small>
              <b>{dose.date ? dateLabel(dose.date) : "Scheduled"}</b>
              <span>{fmtTime(dose.time)}</span>
            </div>
            <ArrowRight className="resched-arrow" aria-hidden="true" />
            <div className={time[0] ? "resched-slot to ready" : "resched-slot to"}>
              <small>Moves to</small>
              <b>{date ? dateLabel(date) : "Pick a date"}</b>
              <span>{time[0] ? fmtTime(time[0]) : "Pick a time"}</span>
            </div>
          </div>
          <p className="field-hint">
            The original dose is marked “Moved”, the new one gets a “Rescheduled” badge and its own
            reminders, and everyone caring for {dose.patientName.split(" ")[0]} is notified.
          </p>
        </div>
      )}

      {mode === "schedule" && medicine && (
        <div className="resched-panel" key="schedule">
          <div className="form-grid">
            <Field label="New schedule starts" required error={errors.effective}>
              <input
                className="input"
                type="date"
                min={today()}
                value={effective}
                onChange={(e) => setEffective(e.target.value)}
              />
            </Field>
            <div className={errors.times ? "field full-field has-error" : "field full-field"}>
              <span className="field-label">
                Dose times from then on <em>required</em>
              </span>
              <TimePicker times={times} onChange={setTimes} />
              {errors.times && <FieldError>{errors.times}</FieldError>}
            </div>
          </div>
          <div className="resched-preview">
            <div className="resched-slot from">
              <small>Until {dateLabel(effective)}</small>
              <b>{(medicine.times || []).map(fmtTime).join(", ") || "—"}</b>
            </div>
            <ArrowRight className="resched-arrow" aria-hidden="true" />
            <div className={times.length ? "resched-slot to ready" : "resched-slot to"}>
              <small>From {dateLabel(effective)}</small>
              <b>{times.length ? times.map(fmtTime).join(", ") : "Add a time"}</b>
            </div>
          </div>
          {startsTomorrow && (
            <div className="notice info" role="status">
              <Info size={18} aria-hidden="true" />
              <p>
                {recordedToday.length
                  ? `Today's ${recordedToday.map((d) => fmtTime(d.time)).join(", ")} dose is already recorded`
                  : "None of the new times is still ahead today"}
                , so the new time{times.length === 1 ? "" : "s"} start
                {times.length === 1 ? "s" : ""} tomorrow, {longDate(addDays(today(), 1))}.
              </p>
            </div>
          )}
          <p className="field-hint">
            Past doses and history stay as they were. Supply, frequency and other settings carry
            over, and the medicine is marked “Rescheduled”.
          </p>
        </div>
      )}
      <label className={errors.reason ? "field reason-field has-error" : "field reason-field"}>
        <span className="field-label">
          Reason <em>required, saved in the change history</em>
        </span>
        <textarea
          aria-invalid={!!errors.reason}
          aria-describedby={errors.reason ? "resched-reason-error" : undefined}
          className="input textarea"
          rows={2}
          maxLength={300}
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          placeholder="e.g. Doctor's appointment in the morning"
        />
        {errors.reason && <FieldError id="resched-reason-error">{errors.reason}</FieldError>}
      </label>
      {errors.general && <InlineError>{errors.general}</InlineError>}
    </Modal>
  );
}
