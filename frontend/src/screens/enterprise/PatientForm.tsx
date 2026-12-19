import { useState } from "react";
import type { OrgPatient, OrgPatientInput } from "../../api";
import { Modal } from "../../components/Modal";
import { Field } from "../../components/Field";
import { InlineError } from "../../components/InlineError";
import { focusFirstInvalid } from "../../components/FieldError";
import { today } from "../../lib/dates";
import { isEmail, isIndianMobile } from "./shared";

type Errors = Partial<Record<"name" | "contact" | "mobile" | "email" | "dob", string>>;

/** Checks a patient form: name, and a valid Indian mobile number or an email. */
export function validatePatient(v: OrgPatientInput): Errors {
  const e: Errors = {};
  if (v.name.trim().length < 2)
    e.name = "Enter the patient's full name, for example Kamala Sharma.";
  const mobile = (v.mobile || "").trim();
  const email = (v.email || "").trim();
  if (mobile && !isIndianMobile(mobile))
    e.mobile = "Enter a valid Indian mobile number: 10 digits starting with 6, 7, 8 or 9.";
  if (email && !isEmail(email))
    e.email = "Enter a full email address, for example name@example.com.";
  if (!mobile && !email)
    e.contact =
      "Enter a mobile number or an email. One of them is needed so the patient can sign in.";
  if (v.dob && v.dob > today()) e.dob = "The date of birth can't be in the future.";
  return e;
}

/** Add or edit an organisation patient. A valid Indian mobile number or an email is required. */
export function PatientFormModal({
  initial,
  onClose,
  onSave,
}: {
  initial?: OrgPatient;
  onClose: () => void;
  onSave: (v: OrgPatientInput) => Promise<string | null>;
}) {
  const [v, setV] = useState<OrgPatientInput>({
    name: initial?.name || "",
    dob: initial?.dob || "",
    mobile: initial?.mobile || "",
    email: initial?.email || "",
    conditions: initial?.conditions || [],
    notes: initial?.notes || "",
    doctor: initial?.doctor || "",
    medicalHistory: initial?.medicalHistory || "",
    createLogin: !initial,
    canMarkOwnDoses: initial?.canMarkOwnDoses || false,
  });
  const [errors, setErrors] = useState<Errors>({});
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const set = <K extends keyof OrgPatientInput>(k: K, x: OrgPatientInput[K]) => {
    const next = { ...v, [k]: x };
    setV(next);
    // Messages clear as soon as the field is fixed.
    setErrors((old) => {
      const now = validatePatient(next);
      return Object.fromEntries(
        Object.keys(old)
          .filter((key) => now[key as keyof Errors])
          .map((key) => [key, now[key as keyof Errors]]),
      );
    });
  };
  const submit = async () => {
    const e = validatePatient(v);
    setErrors(e);
    if (Object.keys(e).length)
      return requestAnimationFrame(() =>
        focusFirstInvalid(document.querySelector(".org-patient-modal")),
      );
    setBusy(true);
    setError("");
    const problem = await onSave(v);
    setBusy(false);
    if (problem) setError(problem);
  };
  return (
    <Modal
      title={initial ? `Edit ${initial.name}` : "Add patient"}
      className="org-patient-modal"
      onClose={onClose}
      actions={
        <>
          <button className="btn soft" onClick={onClose} disabled={busy}>
            Cancel
          </button>
          <button className="btn primary" onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : initial ? "Save changes" : "Add patient"}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field label="Full name" required full error={errors.name}>
          <input
            className="input"
            value={v.name}
            maxLength={100}
            onChange={(e) => set("name", e.target.value)}
            placeholder="e.g. Kamala Sharma"
          />
        </Field>
        <Field label="Mobile number (India)" error={errors.mobile || errors.contact}>
          <input
            className="input"
            type="tel"
            inputMode="tel"
            value={v.mobile}
            onChange={(e) => set("mobile", e.target.value)}
            placeholder="98450 12345"
          />
        </Field>
        <Field label="Email" error={errors.email}>
          <input
            className="input"
            type="email"
            value={v.email}
            onChange={(e) => set("email", e.target.value)}
            placeholder="name@example.com"
          />
        </Field>
        <p className="field-hint full-field">
          A mobile number or an email is required; the patient signs in with either.
        </p>
        <Field label="Date of birth" hint="optional" error={errors.dob}>
          <input
            className="input"
            type="date"
            max={today()}
            value={v.dob || ""}
            onChange={(e) => set("dob", e.target.value)}
          />
        </Field>
        <Field label="Doctor" hint="optional">
          <input
            className="input"
            value={v.doctor}
            onChange={(e) => set("doctor", e.target.value)}
          />
        </Field>
        <Field label="Conditions" hint="comma-separated" full>
          <input
            className="input"
            value={v.conditions.join(", ")}
            onChange={(e) =>
              set(
                "conditions",
                e.target.value.split(",").map((c) => c.trimStart()),
              )
            }
            placeholder="Diabetes, Hypertension"
          />
        </Field>
        <Field label="Medical history" hint="optional" full>
          <textarea
            className="input textarea"
            value={v.medicalHistory}
            onChange={(e) => set("medicalHistory", e.target.value)}
          />
        </Field>
        <Field label="Care notes" hint="optional" full>
          <textarea
            className="input textarea"
            value={v.notes}
            onChange={(e) => set("notes", e.target.value)}
          />
        </Field>
        {!initial && (
          <label className="check-row full-field">
            <input
              type="checkbox"
              checked={v.createLogin}
              onChange={(e) => set("createLogin", e.target.checked)}
            />
            <span>
              Give the patient a read-only login{" "}
              <small className="muted">(they get a one-time setup code)</small>
            </span>
          </label>
        )}
        <label className="check-row full-field">
          <input
            type="checkbox"
            checked={v.canMarkOwnDoses}
            onChange={(e) => set("canMarkOwnDoses", e.target.checked)}
          />
          <span>Let the patient mark their own doses as taken</span>
        </label>
      </div>
      {error && <InlineError>{error}</InlineError>}
    </Modal>
  );
}
