import { useEffect, useState } from "react";
import { KeyRound, UserMinus, UserRoundPlus } from "lucide-react";
import {
  api,
  type AccountCreated,
  type OrgMember,
  type OrgRole,
  type Organization,
} from "../../api";
import { PageHeader } from "../../components/PageHeader";
import { SkeletonList } from "../../components/Skeleton";
import { Modal } from "../../components/Modal";
import { Field } from "../../components/Field";
import { InlineError } from "../../components/InlineError";
import { focusFirstInvalid } from "../../components/FieldError";
import { confirmAction } from "../../components/ConfirmHost";
import { useCare } from "../../hooks/CareAppContext";
import { err } from "../../lib/errors";
import {
  ROLE_HELP,
  ROLE_LABEL,
  RoleChip,
  SetupCodeDialog,
  isEmail,
  isIndianMobile,
} from "./shared";

const ROLES: OrgRole[] = ["owner", "manager", "doctor", "caregiver"];

/**
 * Staff management: add people by email or Indian mobile (existing accounts are added
 * directly, new ones get a setup code), change roles, re-issue setup codes and remove access.
 * Managers can't create or change owners; the last owner always stays.
 */
export function OrgPeople({ org }: { org: Organization }) {
  const app = useCare();
  const [rows, setRows] = useState<OrgMember[] | null>(null);
  const [adding, setAdding] = useState(false);
  const [created, setCreated] = useState<{
    name: string;
    identifier: string;
    result: AccountCreated;
  } | null>(null);
  const owner = org.myRole === "owner";
  const load = () => api.orgMembers(org.id).then(setRows).catch(app.fail);
  useEffect(() => {
    void load();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [org.id]);

  return (
    <div className="page-scroll">
      <PageHeader
        kicker={org.name}
        title="Staff"
        description="Who works here and what they can do. Removing someone ends their access at once."
        actions={
          <button className="btn primary" onClick={() => setAdding(true)}>
            <UserRoundPlus size={16} aria-hidden="true" /> Add staff
          </button>
        }
      />
      <section className="card role-legend">
        {ROLES.map((r) => (
          <p key={r}>
            <RoleChip role={r} /> <span className="muted">{ROLE_HELP[r]}</span>
          </p>
        ))}
      </section>
      {!rows ? (
        <SkeletonList rows={4} />
      ) : (
        <ul className="staff-list">
          {rows.map((m) => {
            const isMe = m.userId === app.user?.id;
            const locked = (m.role === "owner" && !owner) || isMe;
            return (
              <li key={m.id} className="card staff-row">
                <span className="staff-main">
                  <b>
                    {m.name}
                    {isMe ? " (you)" : ""}
                  </b>
                  <small className="muted">
                    {[m.email, m.phone, m.title].filter(Boolean).join(" · ")}
                  </small>
                  <small className="muted">
                    {m.assignedPatients} patient{m.assignedPatients === 1 ? "" : "s"}
                    {m.pendingSetup ? " · hasn't used their setup code yet" : ""}
                  </small>
                </span>
                <select
                  className="input role-select"
                  aria-label={`Role of ${m.name}`}
                  value={m.role}
                  disabled={locked}
                  onChange={async (e) => {
                    try {
                      await api.updateOrgMember(org.id, m.id, {
                        role: e.target.value as OrgRole,
                        title: m.title,
                      });
                      app.flash(
                        `${m.name} is now ${ROLE_LABEL[e.target.value as OrgRole].toLowerCase()}`,
                      );
                      await load();
                    } catch (x) {
                      app.flash(err(x), true);
                    }
                  }}
                >
                  {ROLES.filter((r) => owner || r !== "owner" || m.role === "owner").map((r) => (
                    <option key={r} value={r}>
                      {ROLE_LABEL[r]}
                    </option>
                  ))}
                </select>
                <span className="row-actions">
                  {m.pendingSetup && (
                    <button
                      className="btn ghost sm"
                      onClick={async () => {
                        try {
                          const r = await api.memberSetupCode(org.id, m.id);
                          setCreated({ name: m.name, identifier: m.email || m.phone, result: r });
                        } catch (x) {
                          app.flash(err(x), true);
                        }
                      }}
                    >
                      <KeyRound size={14} aria-hidden="true" /> New code
                    </button>
                  )}
                  {!locked && (
                    <button
                      className="btn danger-ghost sm"
                      aria-label={`Remove ${m.name}`}
                      onClick={async () => {
                        const ok = await confirmAction({
                          title: `Remove ${m.name}?`,
                          message: `${m.name} loses access to ${org.name} and all patient assignments at once. Their past actions stay in the audit log.`,
                          confirmLabel: "Remove access",
                          tone: "danger",
                        });
                        if (!ok) return;
                        try {
                          await api.removeOrgMember(org.id, m.id);
                          app.flash(`${m.name} removed`);
                          await load();
                        } catch (x) {
                          app.flash(err(x), true);
                        }
                      }}
                    >
                      <UserMinus size={14} aria-hidden="true" /> Remove
                    </button>
                  )}
                </span>
              </li>
            );
          })}
        </ul>
      )}
      {adding && (
        <AddStaffModal
          canAddOwner={owner}
          onClose={() => setAdding(false)}
          onSave={async (v) => {
            try {
              const r = await api.addOrgMember(org.id, v);
              setAdding(false);
              await load();
              setCreated({ name: v.name, identifier: v.email || v.mobile || "", result: r });
              return null;
            } catch (x) {
              return err(x);
            }
          }}
        />
      )}
      {created && (
        <SetupCodeDialog
          personName={created.name}
          identifier={created.identifier}
          result={created.result}
          onClose={() => setCreated(null)}
        />
      )}
    </div>
  );
}

type StaffInput = { name: string; email?: string; mobile?: string; role: OrgRole; title?: string };

/** Add a staff member by email or Indian mobile number. */
function AddStaffModal({
  canAddOwner,
  onClose,
  onSave,
}: {
  canAddOwner: boolean;
  onClose: () => void;
  onSave: (v: StaffInput) => Promise<string | null>;
}) {
  const [v, setV] = useState<StaffInput>({
    name: "",
    email: "",
    mobile: "",
    role: "caregiver",
    title: "",
  });
  const [errors, setErrors] = useState<
    Partial<Record<"name" | "contact" | "email" | "mobile", string>>
  >({});
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const check = (x: StaffInput) => {
    const e: typeof errors = {};
    if (x.name.trim().length < 2) e.name = "Enter their full name.";
    if (x.email?.trim() && !isEmail(x.email))
      e.email = "Enter a full email address, for example name@example.com.";
    if (x.mobile?.trim() && !isIndianMobile(x.mobile))
      e.mobile = "Enter a valid Indian mobile number: 10 digits starting with 6, 7, 8 or 9.";
    if (!x.email?.trim() && !x.mobile?.trim())
      e.contact = "Enter an email or a mobile number. They sign in with it.";
    return e;
  };
  const set = <K extends keyof StaffInput>(k: K, x: StaffInput[K]) => {
    const next = { ...v, [k]: x };
    setV(next);
    setErrors((old) => {
      const now = check(next);
      return Object.fromEntries(
        Object.keys(old)
          .filter((key) => now[key as keyof typeof now])
          .map((key) => [key, now[key as keyof typeof now]]),
      );
    });
  };
  const submit = async () => {
    const e = check(v);
    setErrors(e);
    if (Object.keys(e).length)
      return requestAnimationFrame(() =>
        focusFirstInvalid(document.querySelector(".add-staff-modal")),
      );
    setBusy(true);
    setError("");
    const problem = await onSave({
      ...v,
      email: v.email?.trim() || undefined,
      mobile: v.mobile?.trim() || undefined,
    });
    setBusy(false);
    if (problem) setError(problem);
  };
  return (
    <Modal
      title="Add staff"
      className="add-staff-modal"
      onClose={onClose}
      actions={
        <>
          <button className="btn soft" onClick={onClose} disabled={busy}>
            Cancel
          </button>
          <button className="btn primary" onClick={() => void submit()} disabled={busy}>
            {busy ? "Adding…" : "Add staff"}
          </button>
        </>
      }
    >
      <p className="muted">
        If they already use Tended, they're added to their existing account. Otherwise we create one
        and give you a one-time setup code for them.
      </p>
      <div className="form-grid">
        <Field label="Full name" required full error={errors.name}>
          <input
            className="input"
            value={v.name}
            onChange={(e) => set("name", e.target.value)}
            placeholder="e.g. Asha Nair"
          />
        </Field>
        <Field label="Email" error={errors.email || errors.contact}>
          <input
            className="input"
            type="email"
            value={v.email}
            onChange={(e) => set("email", e.target.value)}
            placeholder="asha@example.com"
          />
        </Field>
        <Field label="Mobile number (India)" error={errors.mobile}>
          <input
            className="input"
            type="tel"
            value={v.mobile}
            onChange={(e) => set("mobile", e.target.value)}
            placeholder="98450 12345"
          />
        </Field>
        <Field label="Role" required>
          <select
            className="input"
            value={v.role}
            onChange={(e) => set("role", e.target.value as OrgRole)}
          >
            {ROLES.filter((r) => canAddOwner || r !== "owner").map((r) => (
              <option key={r} value={r}>
                {ROLE_LABEL[r]}
              </option>
            ))}
          </select>
          <small className="field-hint">{ROLE_HELP[v.role]}</small>
        </Field>
        <Field label="Job title" hint="optional">
          <input
            className="input"
            value={v.title}
            onChange={(e) => set("title", e.target.value)}
            placeholder="e.g. Night nurse"
          />
        </Field>
      </div>
      {error && <InlineError>{error}</InlineError>}
    </Modal>
  );
}
