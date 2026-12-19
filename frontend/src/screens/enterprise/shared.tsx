import { useState } from "react";
import { Check, Copy, KeyRound } from "lucide-react";
import type { AccountCreated, OrgRole, Organization, OrganizationInput } from "../../api";
import { Modal } from "../../components/Modal";
import { Field } from "../../components/Field";

/** Role names, what each can do, and which roles may manage the organisation. */
export const ROLE_LABEL: Record<OrgRole, string> = {
  owner: "Owner",
  manager: "Manager",
  doctor: "Doctor",
  caregiver: "Caregiver",
};
export const ROLE_HELP: Record<OrgRole, string> = {
  owner: "Everything, including deleting the organisation and managing owners.",
  manager: "Staff, patients and assignments.",
  doctor: "Prescriptions, medicines and records for assigned patients.",
  caregiver: "Sees and records doses for assigned patients.",
};
export const ORG_KINDS: { id: Organization["kind"]; label: string }[] = [
  { id: "care_home", label: "Care home" },
  { id: "clinic", label: "Clinic" },
  { id: "hospital", label: "Hospital" },
  { id: "home_care", label: "Home-care agency" },
  { id: "other", label: "Other" },
];
/** Owners and managers run the organisation. */
export const isManager = (role?: OrgRole) => role === "owner" || role === "manager";

/** A coloured chip for a role. */
export function RoleChip({ role }: { role: OrgRole }) {
  return <span className={`role-chip role-${role}`}>{ROLE_LABEL[role]}</span>;
}

/**
 * Shows a one-time setup code after creating an account, with copy and expiry. Staff read it
 * to the person or hand it over; it's shown only once.
 */
export function SetupCodeDialog({
  personName,
  identifier,
  result,
  onClose,
}: {
  personName: string;
  identifier: string;
  result: AccountCreated;
  onClose: () => void;
}) {
  const [copied, setCopied] = useState(false);
  const code = result.setupCode || "";
  return (
    <Modal
      title={result.newAccount ? `Account created for ${personName}` : `${personName} added`}
      icon={<KeyRound size={20} aria-hidden="true" />}
      onClose={onClose}
      actions={
        <button className="btn primary" onClick={onClose}>
          Done
        </button>
      }
    >
      {code ? (
        <div className="setup-code-box">
          <p>
            Give {personName} this one-time setup code. They sign in at <b>Tended → Enterprise</b>{" "}
            (or the normal sign-in) with <b>{identifier}</b>, choose{" "}
            <b>First time? Use a setup code</b>, and set their own password.
          </p>
          <div className="setup-code" aria-label={`Setup code ${code.split("").join(" ")}`}>
            {code}
          </div>
          <button
            type="button"
            className="btn soft sm"
            onClick={() => {
              void navigator.clipboard?.writeText(code);
              setCopied(true);
            }}
          >
            {copied ? (
              <Check size={14} aria-hidden="true" />
            ) : (
              <Copy size={14} aria-hidden="true" />
            )}
            {copied ? "Copied" : "Copy code"}
          </button>
          <p className="muted small">
            Shown only once.{" "}
            {result.setupCodeExpiresAt
              ? `Expires ${new Date(result.setupCodeExpiresAt).toLocaleDateString(undefined, { day: "numeric", month: "short" })}.`
              : ""}{" "}
            {result.inviteEmailed ? "We also emailed it to them." : ""}
          </p>
        </div>
      ) : (
        <p>
          {personName} already has a Tended account, so they can sign in with their own password.
          {result.inviteEmailed ? " We emailed them to let them know." : ""}
        </p>
      )}
    </Modal>
  );
}

/** Organisation profile fields (create and settings). */
export function OrgFields({
  value,
  onChange,
  errors,
  disabled,
}: {
  value: OrganizationInput;
  onChange: (v: OrganizationInput) => void;
  errors: Partial<Record<keyof OrganizationInput, string>>;
  disabled?: boolean;
}) {
  const set = <K extends keyof OrganizationInput>(k: K, v: OrganizationInput[K]) =>
    onChange({ ...value, [k]: v });
  return (
    <div className="form-grid">
      <Field label="Organisation name" required full error={errors.name}>
        <input
          className="input"
          value={value.name}
          disabled={disabled}
          maxLength={120}
          onChange={(e) => set("name", e.target.value)}
          placeholder="e.g. Sunrise Care Home"
        />
      </Field>
      <Field label="Type" required error={errors.kind}>
        <select
          className="input"
          value={value.kind}
          disabled={disabled}
          onChange={(e) => set("kind", e.target.value as Organization["kind"])}
        >
          {ORG_KINDS.map((k) => (
            <option key={k.id} value={k.id}>
              {k.label}
            </option>
          ))}
        </select>
      </Field>
      <Field label="Registration / licence no." hint="optional">
        <input
          className="input"
          value={value.registrationNumber}
          disabled={disabled}
          onChange={(e) => set("registrationNumber", e.target.value)}
        />
      </Field>
      <Field label="Phone" hint="optional" error={errors.phone}>
        <input
          className="input"
          type="tel"
          value={value.phone}
          disabled={disabled}
          onChange={(e) => set("phone", e.target.value)}
          placeholder="+91 80 4123 4567"
        />
      </Field>
      <Field label="Email" hint="optional" error={errors.email}>
        <input
          className="input"
          type="email"
          value={value.email}
          disabled={disabled}
          onChange={(e) => set("email", e.target.value)}
          placeholder="office@example.com"
        />
      </Field>
      <Field label="Address" hint="optional" full>
        <input
          className="input"
          value={value.address}
          disabled={disabled}
          onChange={(e) => set("address", e.target.value)}
        />
      </Field>
      <Field label="City" hint="optional">
        <input
          className="input"
          value={value.city}
          disabled={disabled}
          onChange={(e) => set("city", e.target.value)}
        />
      </Field>
      <Field label="State" hint="optional">
        <input
          className="input"
          value={value.state}
          disabled={disabled}
          onChange={(e) => set("state", e.target.value)}
        />
      </Field>
    </div>
  );
}

/** An empty organisation profile. */
export const blankOrg = (): OrganizationInput => ({
  name: "",
  kind: "care_home",
  phone: "",
  email: "",
  address: "",
  city: "",
  state: "",
  registrationNumber: "",
});

/** Checks an organisation profile; returns messages by field. */
export function validateOrg(v: OrganizationInput) {
  const e: Partial<Record<keyof OrganizationInput, string>> = {};
  if (v.name.trim().length < 2)
    e.name = "Enter the organisation's name, for example Sunrise Care Home.";
  if (v.email.trim() && !/^[^@\s]+@[^@\s]+\.[^@\s]{2,}$/.test(v.email.trim()))
    e.email = "Enter a full email address, for example office@example.com.";
  if (v.phone.trim() && v.phone.replace(/\D/g, "").length < 10)
    e.phone = "Enter a phone number with at least 10 digits.";
  return e;
}

/** A valid Indian mobile number (10 digits starting 6–9, optional +91 / 0). */
export const isIndianMobile = (v: string) =>
  /^(?:\+?91|0)?[6-9]\d{9}$/.test(v.replace(/[\s-]/g, ""));
export const isEmail = (v: string) => /^[^@\s]+@[^@\s]+\.[^@\s]{2,}$/.test(v.trim());
