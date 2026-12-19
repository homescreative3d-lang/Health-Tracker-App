import { useEffect, useState } from "react";
import { Eye, PencilLine } from "lucide-react";
import { api, type AuditEntry, type Organization } from "../../api";
import { PageHeader } from "../../components/PageHeader";
import { SkeletonList } from "../../components/Skeleton";
import { useCare } from "../../hooks/CareAppContext";

/** Audit rows: who did or viewed what, and when. */
export function AuditList({ rows }: { rows: AuditEntry[] }) {
  if (!rows.length) return <p className="muted">No activity yet.</p>;
  return (
    <ol className="audit-list">
      {rows.map((r) => {
        const view = r.action.startsWith("viewed");
        return (
          <li key={r.id} className={view ? "is-view" : ""}>
            {view ? (
              <Eye size={15} aria-hidden="true" />
            ) : (
              <PencilLine size={15} aria-hidden="true" />
            )}
            <span>
              <b>{r.summary}</b>
              {r.reason && <small> · Reason: {r.reason}</small>}
              <small className="muted">
                {new Date(r.at).toLocaleString(undefined, {
                  day: "numeric",
                  month: "short",
                  hour: "numeric",
                  minute: "2-digit",
                })}
              </small>
            </span>
          </li>
        );
      })}
    </ol>
  );
}

/**
 * The organisation's audit log: every change to patients, prescriptions, staff and
 * assignments, and every view of patient details, prescriptions and medical records.
 */
export function OrgActivity({ org, patientId }: { org: Organization; patientId?: string }) {
  const app = useCare();
  const [kind, setKind] = useState<"" | "changes" | "views">("");
  const [rows, setRows] = useState<AuditEntry[] | null>(null);
  useEffect(() => {
    setRows(null);
    api
      .orgActivity(org.id, { patientId, kind: kind || undefined })
      .then(setRows)
      .catch(app.fail);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [org.id, patientId, kind]);
  const body = (
    <>
      <div className="segmented" role="tablist" aria-label="Filter audit log">
        {(
          [
            ["", "Everything"],
            ["changes", "Changes"],
            ["views", "Views"],
          ] as const
        ).map(([k, label]) => (
          <button
            key={k}
            type="button"
            role="tab"
            aria-selected={kind === k}
            className={kind === k ? "selected" : ""}
            onClick={() => setKind(k)}
          >
            {label}
          </button>
        ))}
      </div>
      {rows ? <AuditList rows={rows} /> : <SkeletonList rows={4} />}
    </>
  );
  if (patientId) return <section className="card">{body}</section>;
  return (
    <div className="page-scroll">
      <PageHeader
        kicker={org.name}
        title="Audit log"
        description="Every change, and every time someone viewed a patient's records or prescriptions."
      />
      <section className="card">{body}</section>
    </div>
  );
}
