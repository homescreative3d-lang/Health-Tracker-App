import { useEffect, useState, type KeyboardEvent } from "react";
import { Check, ChevronLeft, ChevronRight, Info, Sparkles } from "lucide-react";
import type { Medicine, MedicineInput } from "../../api";
import { DAY_PARTS, fmtTime, longDate, part, scheduledAt, today } from "../../lib/dates";
import { conditions, days, forms, frequencyLabel, liquids } from "../../constants/options";
import { Field } from "../../components/Field";
import { FieldError, focusFirstInvalid } from "../../components/FieldError";
import { Modal } from "../../components/Modal";
import { TimePicker } from "../../components/TimePicker";
import { DoseAmountPicker } from "../../components/DoseAmountPicker";
import { parseDose } from "../../lib/doseQuantity";
import { MedicineArt } from "../../components/art/MedicineArt";

type MedicineWizardProps = {
  /** Starting values (blank for new medicines, the medicine itself when editing). */
  initial: Medicine | MedicineInput;
  /** True when editing an existing medicine. */
  isEdit: boolean;
  /** Patient the medicine belongs to (shown for context). */
  patientName?: string;
  onClose: () => void;
  /** Context shown at the top (e.g. when adding medicines from a prescription). */
  hint?: string;
  /** Saves; the controller closes the wizard on success. */
  onSave: (m: MedicineInput) => Promise<void>;
};

const STEPS = ["Details", "Schedule", "Supply"] as const;

/** Number fields here never take a sign or exponent ("-5", "1e3"): counts are 0 or more. */
const noSign = (e: KeyboardEvent<HTMLInputElement>) => {
  if (["-", "+", "e", "E"].includes(e.key)) e.preventDefault();
};

/** Validation messages by field. */
type Errors = Partial<
  Record<
    | "name"
    | "strength"
    | "condition"
    | "conditionOther"
    | "doseAmount"
    | "times"
    | "specificDays"
    | "cycleEvery"
    | "startDate"
    | "stock"
    | "durationValue"
    | "untilDate"
    | "refillThreshold",
    string
  >
>;

/**
 * Live preview of which pill-organizer compartments the chosen dose times fall into,
 * so users see how the medicine will appear on the Today screen.
 */
function CompartmentPreview({ times }: { times: string[] }) {
  return (
    <div className="compartment-preview full-field" aria-label="Where these doses appear on Today">
      {DAY_PARTS.map((p) => {
        const hits = times.filter((t) => part(t) === p);
        return (
          <div
            key={p}
            className={`compartment part-${p.toLowerCase()}${hits.length ? " filled" : ""}`}
          >
            <span className="compartment-name">{p}</span>
            {hits.length ? hits.map((t) => <b key={t}>{fmtTime(t)}</b>) : <small>—</small>}
          </div>
        );
      })}
    </div>
  );
}

/**
 * Three-step add/edit medicine dialog: details → schedule → supply & review.
 * Each step validates before continuing; Save is disabled while the request runs so a
 * double click can't create two medicines.
 */
export function MedicineWizard({
  initial,
  isEdit,
  patientName,
  hint,
  onClose,
  onSave,
}: MedicineWizardProps) {
  const { id: _id, ...start } = initial as Medicine;
  const [m, setM] = useState<MedicineInput>({ ...(start as MedicineInput) });
  const [step, setStep] = useState(0);
  // Field → message for the problems found on the last Continue/Save (cleared as fields are fixed).
  const [errors, setErrors] = useState<Errors>({});
  const [saving, setSaving] = useState(false);

  /** Updates one field of the draft. */
  const set = <K extends keyof MedicineInput>(k: K, v: MedicineInput[K]) =>
    setM((x) => ({ ...x, [k]: v }));

  // Condition dropdown choice; "Other" reveals a text box for a condition that isn't listed.
  const [conditionChoice, setConditionChoice] = useState(
    !m.condition ? "" : conditions.includes(m.condition) ? m.condition : "Other",
  );
  // A new medicine starting today simply skips dose times that have already passed today
  // (the server does the same); they're listed in an info note, not treated as an error.
  const pastTimes =
    !isEdit && m.startDate === today()
      ? m.times.filter((t) => scheduledAt(m.startDate, t).getTime() <= Date.now())
      : [];
  const laterToday = m.times.filter((t) => !pastTimes.includes(t));

  // Stock is entered in units (tablets, ml…), matching how medicines are bought.
  const { perDose, unit } = parseDose(m.doseAmount, m.form);
  const [stockQty, setStockQty] = useState<number | "">(
    (initial as Medicine).stockQuantity ?? (isEdit ? m.supplyCount * perDose : ""),
  );
  const stock = stockQty === "" ? 0 : stockQty;
  // How long to give it: ongoing, for N days, or until a date.
  const [giveMode, setGiveMode] = useState<"ongoing" | "days" | "until">(
    m.durationType === "ongoing" ? "ongoing" : "days",
  );
  const [untilDate, setUntilDate] = useState("");

  /** Every problem on one step, keyed by field (all at once, not one per click). */
  const problemsOn = (s: number): Errors => {
    const e: Errors = {};
    if (s === 0) {
      if (!m.name.trim()) e.name = "Enter the medicine name, for example Metformin.";
      else if (m.name.trim().length > 100)
        e.name = "Keep the medicine name to 100 characters or fewer.";
      if (!m.strength.trim()) e.strength = "Enter the strength, for example 500 mg or 5 ml.";
      if (!conditionChoice)
        e.condition =
          'Choose the condition this medicine treats. Pick "Other" if it isn\'t listed.';
      else if (conditionChoice === "Other" && !m.condition.trim())
        e.conditionOther = "Type the condition this medicine is for.";
      if (!(m.doseAmount || "").trim())
        e.doseAmount = "Choose how much to take each time, for example 1 tablet.";
    }
    if (s === 1) {
      if (!m.times.length)
        e.times = "Add at least one dose time. Pick the hour, minute and AM/PM, then tap Add time.";
      if (m.frequencyPattern === "specificDays" && !m.specificDays.length)
        e.specificDays = "Choose at least one day of the week.";
      if (
        m.frequencyPattern === "recurringCycle" &&
        (!Number.isInteger(m.cycleEvery) || m.cycleEvery < 1)
      )
        e.cycleEvery = "Repeat every must be a whole number, 1 or more.";
      if (!m.startDate) e.startDate = "Choose a start date.";
      else if (!isEdit && m.startDate < today())
        e.startDate = "The start date can't be in the past. Pick today or a later date.";
    }
    if (s === 2) {
      if (stockQty === "")
        e.stock = `Enter how many ${unit}s you have now. Enter 0 if you have none.`;
      else if (stock < 0) e.stock = `The number of ${unit}s can't be negative. Enter 0 or more.`;
      if (giveMode === "days" && (!Number.isInteger(m.durationValue) || m.durationValue < 1))
        e.durationValue = "Enter how many days to give this medicine, 1 or more.";
      if (giveMode === "until" && (!untilDate || untilDate < m.startDate))
        e.untilDate = `The end date must be on or after the start date (${longDate(m.startDate)}).`;
      if (m.isRecurring && (!Number.isInteger(m.refillThreshold) || m.refillThreshold < 1))
        e.refillThreshold =
          "Enter how many doses left should trigger the refill reminder, 1 or more.";
    }
    return e;
  };

  // Once a step has been checked, each message disappears as soon as its field is fixed
  // (new problems only appear on the next Continue/Save).
  useEffect(() => {
    setErrors((prev) => {
      const keys = Object.keys(prev) as (keyof Errors)[];
      if (!keys.length) return prev;
      const now = problemsOn(step);
      const next: Errors = {};
      for (const k of keys) if (now[k]) next[k] = now[k];
      return keys.length === Object.keys(next).length && keys.every((k) => next[k] === prev[k])
        ? prev
        : next;
    });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [m, stockQty, giveMode, untilDate, conditionChoice, step]);

  /** Shows the problems and brings the first one into view (focused). */
  const report = (e: Errors) => {
    setErrors(e);
    requestAnimationFrame(() => focusFirstInvalid(document.querySelector(".medicine-modal")));
  };

  /** Moves to the next step when the current one is valid. */
  const next = () => {
    const e = problemsOn(step);
    if (Object.keys(e).length) return report(e);
    setErrors({});
    setStep(step + 1);
  };

  /** Validates everything and saves. */
  const save = async () => {
    // Re-check every step; jump back to the first one with a problem.
    for (let i = 0; i < STEPS.length; i++) {
      const e = problemsOn(i);
      if (Object.keys(e).length) {
        setStep(i);
        return report(e);
      }
    }
    setErrors({});
    setSaving(true);
    try {
      await onSave({
        ...m,
        name: m.name.trim(),
        strength: m.strength.trim(),
        refillThreshold: m.isRecurring ? m.refillThreshold : 0,
        stockQuantity: stock,
        supplyCount: Math.floor(stock / perDose),
        ...(giveMode === "ongoing"
          ? { durationType: "ongoing" }
          : giveMode === "days"
            ? { durationType: "fixed", durationUnit: "days" }
            : {
                durationType: "fixed",
                durationUnit: "days",
                durationValue:
                  Math.round(
                    (new Date(untilDate).getTime() - new Date(m.startDate).getTime()) / 86400000,
                  ) + 1,
              }),
        times: [...new Set(m.times.map((x) => x.trim()).filter(Boolean))].sort(),
      });
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal
      title={isEdit ? `Edit ${initial.name || "medicine"}` : "Add a medicine"}
      kicker={patientName ? `For ${patientName}` : undefined}
      icon={<MedicineArt form={m.form} size={40} />}
      onClose={onClose}
      closeOnBackdrop={false}
      className="medicine-modal"
      actions={
        <>
          {step > 0 ? (
            <button
              className="btn soft"
              onClick={() => {
                setErrors({});
                setStep(step - 1);
              }}
            >
              <ChevronLeft size={17} aria-hidden="true" />
              Back
            </button>
          ) : (
            <button className="btn soft" onClick={onClose}>
              Cancel
            </button>
          )}
          {step < STEPS.length - 1 ? (
            <button className="btn primary" onClick={next}>
              Continue
              <ChevronRight size={17} aria-hidden="true" />
            </button>
          ) : (
            <button className="btn primary" onClick={save} disabled={saving}>
              {saving ? "Saving…" : isEdit ? "Save changes" : "Add medicine"}
              {!saving && <Check size={17} aria-hidden="true" />}
            </button>
          )}
        </>
      }
    >
      <ol className="progress-steps" aria-label="Steps">
        {STEPS.map((label, i) => (
          <li
            key={label}
            className={i < step ? "done" : i === step ? "current" : ""}
            aria-current={i === step ? "step" : undefined}
          >
            <span>{label}</span>
          </li>
        ))}
      </ol>

      {hint && (
        <div className="notice info">
          <Sparkles size={18} aria-hidden="true" />
          <p>{hint}</p>
        </div>
      )}
      {step === 0 && (
        <div className="form-grid step-panel" key="s0">
          <Field label="Medicine name" required error={errors.name}>
            <input
              className="input"
              value={m.name}
              onChange={(e) => set("name", e.target.value)}
              placeholder="e.g. Metformin"
            />
          </Field>
          <Field label="Strength" required error={errors.strength}>
            <input
              className="input"
              value={m.strength}
              onChange={(e) => set("strength", e.target.value)}
              placeholder="e.g. 500 mg"
            />
          </Field>
          <Field label="Form">
            <select className="input" value={m.form} onChange={(e) => set("form", e.target.value)}>
              {forms.map((x) => (
                <option key={x}>{x}</option>
              ))}
            </select>
          </Field>
          <Field label="Used for" required error={errors.condition}>
            <select
              className="input"
              value={conditionChoice}
              onChange={(e) => {
                setConditionChoice(e.target.value);
                set("condition", e.target.value === "Other" ? "" : e.target.value);
              }}
            >
              <option value="">Choose a condition</option>
              {conditions.map((x) => (
                <option key={x}>{x}</option>
              ))}
            </select>
          </Field>
          {conditionChoice === "Other" && (
            <Field label="Which condition?" full required error={errors.conditionOther}>
              <input
                className="input"
                value={m.condition}
                maxLength={80}
                autoFocus
                onChange={(e) => set("condition", e.target.value)}
                placeholder="Type the condition, e.g. Migraine"
              />
            </Field>
          )}
          <div className={errors.doseAmount ? "field full-field has-error" : "field full-field"}>
            <span className="field-label">
              How much per dose <em>required</em>
            </span>
            <DoseAmountPicker
              form={m.form}
              value={m.doseAmount || ""}
              onChange={(v) => set("doseAmount", v)}
            />
            {errors.doseAmount && <FieldError>{errors.doseAmount}</FieldError>}
          </div>
        </div>
      )}

      {step === 1 && (
        <div className="form-grid step-panel" key="s1">
          <Field label="How often">
            <select
              className="input"
              value={m.frequencyPattern}
              onChange={(e) => set("frequencyPattern", e.target.value)}
            >
              <option value="daily">Every day</option>
              <option value="everyOtherDay">Every other day</option>
              <option value="specificDays">Specific days</option>
              <option value="recurringCycle">Every few days/weeks</option>
            </select>
          </Field>
          <Field label="Start date" required error={errors.startDate}>
            <input
              className="input"
              type="date"
              min={isEdit ? undefined : today()}
              value={m.startDate}
              onChange={(e) => set("startDate", e.target.value)}
            />
          </Field>
          {m.frequencyPattern === "specificDays" && (
            <fieldset
              className={errors.specificDays ? "field full-field has-error" : "field full-field"}
            >
              <legend className="field-label">
                Days <em>required</em>
              </legend>
              <div className="chips">
                {days.map((x) => (
                  <button
                    type="button"
                    aria-pressed={m.specificDays.includes(x)}
                    className={m.specificDays.includes(x) ? "chip selected" : "chip"}
                    key={x}
                    onClick={() =>
                      set(
                        "specificDays",
                        m.specificDays.includes(x)
                          ? m.specificDays.filter((v) => v !== x)
                          : [...m.specificDays, x],
                      )
                    }
                  >
                    {x}
                  </button>
                ))}
              </div>
              {errors.specificDays && <FieldError>{errors.specificDays}</FieldError>}
            </fieldset>
          )}
          {m.frequencyPattern === "recurringCycle" && (
            <>
              <Field label="Repeat every" required error={errors.cycleEvery}>
                <input
                  className="input"
                  type="number"
                  inputMode="numeric"
                  min={1}
                  step={1}
                  onKeyDown={noSign}
                  value={m.cycleEvery}
                  onChange={(e) => set("cycleEvery", Number(e.target.value))}
                />
              </Field>
              <Field label="Unit">
                <select
                  className="input"
                  value={m.cycleUnit}
                  onChange={(e) => set("cycleUnit", e.target.value)}
                >
                  <option value="days">Days</option>
                  <option value="weeks">Weeks</option>
                  <option value="months">Months</option>
                </select>
              </Field>
            </>
          )}
          <div className={errors.times ? "field full-field has-error" : "field full-field"}>
            <span className="field-label">
              Dose times <em>required</em>
            </span>
            <TimePicker
              times={m.times}
              onChange={(times) => set("times", times)}
              highlight={!m.times.length}
            />
            {errors.times && <FieldError>{errors.times}</FieldError>}
          </div>
          {pastTimes.length > 0 && (
            <div className="notice info full-field" role="status">
              <Info size={18} aria-hidden="true" />
              <p>
                Today's {pastTimes.map(fmtTime).join(", ")} dose
                {pastTimes.length === 1 ? " has" : "s have"} passed, so{" "}
                {laterToday.length
                  ? `the first dose will be ${laterToday[0] >= "17:00" ? "tonight" : "today"} at ${fmtTime(laterToday[0])}.`
                  : `the first dose will be tomorrow at ${fmtTime(m.times[0])}.`}
              </p>
            </div>
          )}
          <CompartmentPreview times={m.times} />
          <label className="check-row full-field">
            <input
              type="checkbox"
              checked={m.withFood}
              onChange={(e) => set("withFood", e.target.checked)}
            />
            Take with food
          </label>
        </div>
      )}

      {step === 2 && (
        <div className="form-grid step-panel" key="s2">
          <label className="check-row full-field">
            <input
              type="checkbox"
              checked={m.isRecurring}
              onChange={(e) => set("isRecurring", e.target.checked)}
            />
            Ongoing medicine (repeats on the schedule)
          </label>
          <Field label={`How many ${unit}s do you have?`} required error={errors.stock}>
            <input
              className="input"
              type="number"
              inputMode="decimal"
              min={0}
              step="any"
              onKeyDown={noSign}
              value={stockQty}
              onChange={(e) => setStockQty(e.target.value === "" ? "" : Number(e.target.value))}
            />
            {!errors.stock && (
              <small className="field-hint">
                {stockQty === 0
                  ? `You have no ${unit}s left. Add stock now, or you'll get a refill reminder straight away.`
                  : `≈ ${Math.max(0, Math.floor(stock / perDose))} doses of ${m.doseAmount || `1 ${unit}`}`}
                {isEdit ? ". Changing this is recorded as a stock correction." : ""}
              </small>
            )}
          </Field>
          <Field label="Prescribed by" hint="optional">
            <input
              className="input"
              value={m.prescribedBy || ""}
              onChange={(e) => set("prescribedBy", e.target.value)}
              placeholder="e.g. Dr. Rao"
            />
          </Field>
          <fieldset
            className={
              errors.durationValue || errors.untilDate
                ? "field full-field has-error"
                : "field full-field"
            }
          >
            <legend className="field-label">Give it until</legend>
            <div className="chips">
              {(
                [
                  ["ongoing", "Ongoing"],
                  ["days", "For a number of days"],
                  ["until", "Until a date"],
                ] as const
              ).map(([v, label]) => (
                <button
                  type="button"
                  key={v}
                  aria-pressed={giveMode === v}
                  className={giveMode === v ? "chip selected" : "chip"}
                  onClick={() => setGiveMode(v)}
                >
                  {label}
                </button>
              ))}
            </div>
            {giveMode === "days" && (
              <input
                className="input"
                type="number"
                inputMode="numeric"
                min={1}
                step={1}
                onKeyDown={noSign}
                aria-label="Number of days"
                aria-invalid={!!errors.durationValue}
                value={m.durationValue || ""}
                onChange={(e) => set("durationValue", Number(e.target.value))}
              />
            )}
            {errors.durationValue && <FieldError>{errors.durationValue}</FieldError>}
            {giveMode === "until" && (
              <input
                className="input"
                type="date"
                min={m.startDate}
                aria-label="Last day"
                aria-invalid={!!errors.untilDate}
                value={untilDate}
                onChange={(e) => setUntilDate(e.target.value)}
              />
            )}
            {errors.untilDate && <FieldError>{errors.untilDate}</FieldError>}
          </fieldset>
          <Field label="Remind me to refill at (doses left)" error={errors.refillThreshold}>
            <input
              className="input"
              disabled={!m.isRecurring}
              type="number"
              inputMode="numeric"
              min={1}
              step={1}
              onKeyDown={noSign}
              value={m.isRecurring ? m.refillThreshold : 0}
              onChange={(e) => set("refillThreshold", Number(e.target.value))}
            />
          </Field>
          <Field label="Take with" full>
            <select
              className="input"
              value={m.liquid}
              onChange={(e) => set("liquid", e.target.value)}
            >
              {liquids.map((x) => (
                <option key={x}>{x}</option>
              ))}
            </select>
          </Field>
          <div className="review-box full-field">
            <b>Review</b>
            <span>
              {m.name || "Unnamed"} {m.strength} · {m.form}
            </span>
            <span>
              {frequencyLabel(m)} at {m.times.map(fmtTime).join(", ") || "no time set"}
            </span>
          </div>
        </div>
      )}
    </Modal>
  );
}
