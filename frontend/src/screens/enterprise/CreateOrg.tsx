import { useState } from "react";
import { Building2 } from "lucide-react";
import { api, type Organization } from "../../api";
import { InlineError } from "../../components/InlineError";
import { focusFirstInvalid } from "../../components/FieldError";
import { err } from "../../lib/errors";
import { OrgFields, blankOrg, validateOrg } from "./shared";

/** Creates an organisation; the creator becomes its owner. */
export function CreateOrg({
  first,
  onCreated,
  onCancel,
}: {
  first: boolean;
  onCreated: (o: Organization) => Promise<void>;
  onCancel?: () => void;
}) {
  const [v, setV] = useState(blankOrg());
  const [errors, setErrors] = useState<ReturnType<typeof validateOrg>>({});
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const submit = async () => {
    const e = validateOrg(v);
    setErrors(e);
    if (Object.keys(e).length)
      return requestAnimationFrame(() => focusFirstInvalid(document.querySelector(".create-org")));
    setBusy(true);
    setError("");
    try {
      await onCreated(await api.createOrg(v));
    } catch (x) {
      setError(err(x));
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="card create-org">
      <span className="enterprise-badge">
        <Building2 size={16} aria-hidden="true" /> Tended Enterprise
      </span>
      <h1>{first ? "Set up your organisation" : "New organisation"}</h1>
      <p className="muted">
        You'll be its owner. Next, add your staff (managers, doctors, caregivers) and your patients.
      </p>
      <OrgFields
        value={v}
        onChange={(x) => {
          setV(x);
          setErrors((old) => {
            const now = validateOrg(x);
            return Object.fromEntries(
              Object.keys(old)
                .filter((k) => now[k as keyof typeof now])
                .map((k) => [k, now[k as keyof typeof now]]),
            );
          });
        }}
        errors={errors}
      />
      {error && <InlineError>{error}</InlineError>}
      <div className="modal-actions">
        {onCancel && (
          <button className="btn soft" onClick={onCancel} disabled={busy}>
            Cancel
          </button>
        )}
        <button className="btn primary" onClick={() => void submit()} disabled={busy}>
          {busy ? "Creating…" : "Create organisation"}
        </button>
      </div>
    </section>
  );
}
