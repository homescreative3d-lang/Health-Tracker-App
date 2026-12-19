import { useEffect, useState } from "react";
import {
  AlertTriangle,
  CheckCircle2,
  Clock3,
  PackageX,
  UserRoundPlus,
  UsersRound,
  XCircle,
} from "lucide-react";
import { api, type OrgDashboard, type Organization } from "../../api";
import { PageHeader } from "../../components/PageHeader";
import { SkeletonList } from "../../components/Skeleton";
import { useCare } from "../../hooks/CareAppContext";
import type { OrgSection } from "./EnterpriseApp";
import { ROLE_LABEL, isManager } from "./shared";
import { AuditList } from "./OrgActivity";

/** Organisation home: today's doses across patients, staff, and what needs attention. */
export function OrgDashboardView({
  org,
  onOpenPatient,
  onGo,
}: {
  org: Organization;
  onOpenPatient: (id: string) => void;
  onGo: (s: OrgSection) => void;
}) {
  const app = useCare();
  const [d, setD] = useState<OrgDashboard | null>(null);
  useEffect(() => {
    api.orgDashboard(org.id).then(setD).catch(app.fail);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [org.id]);

  const manager = isManager(org.myRole);
  const pct =
    d && d.takenToday + d.missedToday + d.skippedToday > 0
      ? Math.round((d.takenToday / (d.takenToday + d.missedToday + d.skippedToday)) * 100)
      : null;

  return (
    <div className="page-scroll">
      <PageHeader
        kicker={org.name}
        title={`Good ${new Date().getHours() < 12 ? "morning" : new Date().getHours() < 17 ? "afternoon" : "evening"}, ${app.user?.displayName?.split(" ")[0] || ""}`}
        description={
          manager ? "Everything across your organisation today." : "Your assigned patients today."
        }
        actions={
          manager ? (
            <button className="btn primary" onClick={() => onGo("patients")}>
              <UserRoundPlus size={16} aria-hidden="true" /> Add patient
            </button>
          ) : undefined
        }
      />
      {!d ? (
        <SkeletonList rows={4} />
      ) : (
        <>
          <div className="kpi-grid">
            <div className="card kpi">
              <UsersRound size={20} aria-hidden="true" />
              <b>{d.patients}</b>
              <span>{manager ? "Patients" : "My patients"}</span>
              {manager && d.unassignedPatients > 0 && (
                <small className="warn">{d.unassignedPatients} without a care team</small>
              )}
            </div>
            <div className="card kpi">
              <Clock3 size={20} aria-hidden="true" />
              <b>{d.dosesToday}</b>
              <span>Doses today</span>
              <small>{pct === null ? "None recorded yet" : `${pct}% taken so far`}</small>
            </div>
            <div className="card kpi ok">
              <CheckCircle2 size={20} aria-hidden="true" />
              <b>{d.takenToday}</b>
              <span>Taken</span>
              <small>{d.skippedToday} skipped</small>
            </div>
            <div className={d.missedToday ? "card kpi bad" : "card kpi"}>
              <XCircle size={20} aria-hidden="true" />
              <b>{d.missedToday}</b>
              <span>Missed today</span>
            </div>
          </div>

          <div className="enterprise-columns">
            <section className="card">
              <h2 className="section-title">Needs attention</h2>
              {d.needsAttention.length === 0 ? (
                <p className="muted">Nothing needs attention right now.</p>
              ) : (
                <ul className="attention-list">
                  {d.needsAttention.map((a, i) => (
                    <li key={i} className={`attention-${a.kind}`}>
                      {a.kind === "missed" ? (
                        <AlertTriangle size={16} aria-hidden="true" />
                      ) : a.kind === "low_stock" ? (
                        <PackageX size={16} aria-hidden="true" />
                      ) : (
                        <UserRoundPlus size={16} aria-hidden="true" />
                      )}
                      <span>
                        <b>{a.title}</b>
                        <small className="muted">{a.detail}</small>
                      </span>
                      {a.patientId && (
                        <button
                          className="btn ghost sm"
                          onClick={() => onOpenPatient(a.patientId!)}
                        >
                          Open
                        </button>
                      )}
                    </li>
                  ))}
                </ul>
              )}
            </section>
            <section className="card">
              <h2 className="section-title">Staff</h2>
              <ul className="staff-counts">
                {(Object.keys(d.staffByRole) as (keyof typeof d.staffByRole)[]).map((r) => (
                  <li key={r}>
                    <span>{ROLE_LABEL[r]}s</span>
                    <b>{d.staffByRole[r]}</b>
                  </li>
                ))}
              </ul>
              {d.pendingSetup > 0 && (
                <p className="muted small">
                  {d.pendingSetup} haven't signed in with their setup code yet.
                </p>
              )}
              {manager && (
                <button className="btn soft sm" onClick={() => onGo("people")}>
                  Manage staff
                </button>
              )}
            </section>
          </div>

          <section className="card">
            <div className="section-row">
              <h2 className="section-title">Recent activity</h2>
              <button className="btn ghost sm" onClick={() => onGo("activity")}>
                Full audit log
              </button>
            </div>
            <AuditList rows={d.recentActivity} />
          </section>
        </>
      )}
    </div>
  );
}
