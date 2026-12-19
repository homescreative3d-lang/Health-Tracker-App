import { useState } from "react";
import { LogOut, Trash2 } from "lucide-react";
import { api, type Organization } from "../../api";
import { PageHeader } from "../../components/PageHeader";
import { InlineError } from "../../components/InlineError";
import { focusFirstInvalid } from "../../components/FieldError";
import { confirmAction } from "../../components/ConfirmHost";
import { useCare } from "../../hooks/CareAppContext";
import { err } from "../../lib/errors";
import { OrgFields, ROLE_LABEL, isManager, validateOrg } from "./shared";

/** Organisation profile (owners and managers edit it), the member's own role, leaving and deleting. */
export function OrgSettings({
  org,
  onSaved,
  onLeft,
}: {
  org: Organization;
  onSaved: (o: Organization) => void;
  onLeft: () => Promise<void>;
}) {
  const app = useCare();
  const editable = isManager(org.myRole);
  const [v, setV] = useState({
    name: org.name,
    kind: org.kind,
    phone: org.phone,
    email: org.email,
    address: org.address,
    city: org.city,
    state: org.state,
    registrationNumber: org.registrationNumber,
  });
  const [errors, setErrors] = useState<ReturnType<typeof validateOrg>>({});
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const save = async () => {
    const e = validateOrg(v);
    setErrors(e);
    if (Object.keys(e).length)
      return requestAnimationFrame(() =>
        focusFirstInvalid(document.querySelector(".org-settings")),
      );
    setBusy(true);
    setError("");
    try {
      onSaved(await api.updateOrg(org.id, v));
      app.flash("Organisation details saved");
    } catch (x) {
      setError(err(x));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="page-scroll">
      <PageHeader
        kicker={org.name}
        title="Settings"
        description={`You're ${ROLE_LABEL[org.myRole].toLowerCase()} here.`}
      />
      <section className="card org-settings">
        <h2 className="section-title">Organisation profile</h2>
        <OrgFields value={v} onChange={setV} errors={errors} disabled={!editable} />
        {error && <InlineError>{error}</InlineError>}
        {editable && (
          <div className="modal-actions">
            <button className="btn primary" disabled={busy} onClick={() => void save()}>
              {busy ? "Saving…" : "Save changes"}
            </button>
          </div>
        )}
      </section>
      <section className="card">
        <h2 className="section-title">Your access</h2>
        <p className="muted">
          Signed in as {app.user?.displayName}. Leaving ends your access to {org.name}'s patients at
          once.
        </p>
        <div className="modal-actions">
          <button
            className="btn soft"
            onClick={async () => {
              const ok = await confirmAction({
                title: `Leave ${org.name}?`,
                message:
                  "You'll lose access to its patients straight away. An owner or manager can add you again.",
                confirmLabel: "Leave",
                tone: "danger",
              });
              if (!ok) return;
              try {
                const me = (await api.orgMembers(org.id)).find((m) => m.userId === app.user?.id);
                if (me) await api.removeOrgMember(org.id, me.id);
                await onLeft();
              } catch (x) {
                app.flash(err(x), true);
              }
            }}
          >
            <LogOut size={16} aria-hidden="true" /> Leave organisation
          </button>
          {org.myRole === "owner" && (
            <button
              className="btn danger-ghost"
              onClick={async () => {
                const ok = await confirmAction({
                  title: `Delete ${org.name}?`,
                  message:
                    "Every staff member and patient loses access. Records are kept for the audit trail but can't be opened. This can't be undone.",
                  confirmLabel: "Delete organisation",
                  tone: "danger",
                });
                if (!ok) return;
                try {
                  await api.deleteOrg(org.id);
                  app.flash(`${org.name} deleted`);
                  await onLeft();
                } catch (x) {
                  app.flash(err(x), true);
                }
              }}
            >
              <Trash2 size={16} aria-hidden="true" /> Delete organisation
            </button>
          )}
        </div>
      </section>
    </div>
  );
}
