import { useEffect, useMemo, useState } from "react";
import { AlertTriangle, ChevronRight, PackageX, Search, UserRoundPlus } from "lucide-react";
import { api, type AccountCreated, type OrgPatient, type Organization } from "../../api";
import { PageHeader } from "../../components/PageHeader";
import { SkeletonList } from "../../components/Skeleton";
import { Avatar } from "../../components/Avatar";
import { useCare } from "../../hooks/CareAppContext";
import { err } from "../../lib/errors";
import { PatientFormModal } from "./PatientForm";
import { ROLE_LABEL, SetupCodeDialog, isManager } from "./shared";

/** The organisation's patients (all for owners and managers; assigned ones for doctors and caregivers). */
export function OrgPatients({ org, onOpen }: { org: Organization; onOpen: (id: string) => void }) {
  const app = useCare();
  const [rows, setRows] = useState<OrgPatient[] | null>(null);
  const [q, setQ] = useState("");
  const [adding, setAdding] = useState(false);
  const [created, setCreated] = useState<{
    name: string;
    identifier: string;
    result: AccountCreated;
  } | null>(null);
  const manager = isManager(org.myRole);
  const load = () => api.orgPatients(org.id).then(setRows).catch(app.fail);
  useEffect(() => {
    void load();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [org.id]);
  const shown = useMemo(
    () =>
      (rows || []).filter(
        (p) =>
          !q.trim() ||
          `${p.name} ${p.mobile} ${p.email} ${p.conditions.join(" ")}`
            .toLowerCase()
            .includes(q.trim().toLowerCase()),
      ),
    [rows, q],
  );

  return (
    <div className="page-scroll">
      <PageHeader
        kicker={org.name}
        title={manager ? "Patients" : "My patients"}
        description={
          manager
            ? "Everyone in your care, with their care team and today's doses."
            : "Patients you're assigned to."
        }
        actions={
          manager ? (
            <button className="btn primary" onClick={() => setAdding(true)}>
              <UserRoundPlus size={16} aria-hidden="true" /> Add patient
            </button>
          ) : undefined
        }
      />
      <div className="search-row">
        <Search size={16} aria-hidden="true" />
        <input
          className="input"
          aria-label="Search patients"
          placeholder="Search by name, mobile or condition"
          value={q}
          onChange={(e) => setQ(e.target.value)}
        />
      </div>
      {!rows ? (
        <SkeletonList rows={4} />
      ) : shown.length === 0 ? (
        <section className="card empty-card">
          <p className="muted">
            {rows.length === 0
              ? manager
                ? "No patients yet. Add your first patient to start their plan."
                : "No patients are assigned to you yet. Your manager assigns them."
              : "No patients match your search."}
          </p>
        </section>
      ) : (
        <ul className="org-patient-list">
          {shown.map((p) => (
            <li key={p.id}>
              <button
                type="button"
                className="card org-patient-row"
                onClick={() => onOpen(p.id)}
                aria-label={`Open ${p.name}`}
              >
                <Avatar name={p.name} size="md" />
                <span className="org-patient-main">
                  <b>{p.name}</b>
                  <small className="muted">
                    {[p.conditions.join(", "), p.mobile, p.email].filter(Boolean).join(" · ") ||
                      "No details yet"}
                  </small>
                  <small>
                    {p.careTeam.length ? (
                      p.careTeam.map((t) => `${t.name} (${ROLE_LABEL[t.role]})`).join(", ")
                    ) : (
                      <span className="warn">No care team assigned</span>
                    )}
                  </small>
                </span>
                <span className="org-patient-stats">
                  <span>
                    <b>{p.takenToday}</b>/{p.dueToday} taken
                  </span>
                  {p.missedToday > 0 && (
                    <span className="bad">
                      <AlertTriangle size={13} aria-hidden="true" /> {p.missedToday} missed
                    </span>
                  )}
                  {p.lowStock > 0 && (
                    <span className="warn">
                      <PackageX size={13} aria-hidden="true" /> {p.lowStock} low
                    </span>
                  )}
                </span>
                <ChevronRight size={18} aria-hidden="true" />
              </button>
            </li>
          ))}
        </ul>
      )}
      {adding && (
        <PatientFormModal
          onClose={() => setAdding(false)}
          onSave={async (v) => {
            try {
              const r = await api.createOrgPatient(org.id, v);
              setAdding(false);
              app.flash(`${r.patient.name} added`);
              await load();
              if (r.login)
                setCreated({
                  name: r.patient.name,
                  identifier: v.email?.trim() || v.mobile?.trim() || "",
                  result: r.login,
                });
              return null;
            } catch (e) {
              return err(e);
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
