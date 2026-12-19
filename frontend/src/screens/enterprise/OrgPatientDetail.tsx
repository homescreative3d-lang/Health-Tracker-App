import { useEffect, useState } from "react";
import { ArrowLeft, KeyRound, Pencil, Plus, Trash2, UserMinus, UserPlus } from "lucide-react";
import {
  api,
  type AccountCreated,
  type Dose,
  type Medicine,
  type OrgMember,
  type OrgPatient,
  type OrgRole,
  type Organization,
} from "../../api";
import { PageHeader } from "../../components/PageHeader";
import { SkeletonList } from "../../components/Skeleton";
import { DoseRow, type DoseAction } from "../../components/DoseRow";
import { MedicineWizard } from "../modals/MedicineWizard";
import { confirmAction } from "../../components/ConfirmHost";
import { useCare } from "../../hooks/CareAppContext";
import { blank, frequencyLabel } from "../../constants/options";
import { fmtTime, today } from "../../lib/dates";
import { err } from "../../lib/errors";
import { PatientFormModal } from "./PatientForm";
import { OrgActivity } from "./OrgActivity";
import { ROLE_LABEL, RoleChip, SetupCodeDialog, isManager } from "./shared";

/**
 * One organisation patient: details, care team, today's doses and medicines, and the patient's
 * audit log. What the viewer can change follows their role (owner and manager: everything;
 * doctor: medicines; caregiver: doses).
 */
export function OrgPatientDetail({
  org,
  patientId,
  onBack,
}: {
  org: Organization;
  patientId: string;
  onBack: () => void;
}) {
  const app = useCare();
  const [p, setP] = useState<OrgPatient | null>(null);
  const [meds, setMeds] = useState<Medicine[]>([]);
  const [doses, setDoses] = useState<Dose[]>([]);
  const [staff, setStaff] = useState<OrgMember[]>([]);
  const [editing, setEditing] = useState(false);
  const [wizard, setWizard] = useState<Medicine | "new" | null>(null);
  const [assign, setAssign] = useState<{ userId: string; role: OrgRole }>({
    userId: "",
    role: "caregiver",
  });
  const [code, setCode] = useState<AccountCreated | null>(null);
  const [tab, setTab] = useState<"today" | "medicines" | "audit">("today");
  const day = today();

  const role = p?.myRole || org.myRole;
  const manager = isManager(org.myRole);
  const canPrescribe = manager || role === "doctor";

  const load = async () => {
    try {
      const [pp, m, d] = await Promise.all([
        api.orgPatient(org.id, patientId),
        api.getMedicines(patientId),
        api.getDoses(day, patientId),
      ]);
      setP(pp);
      setMeds(m);
      setDoses(d);
      if (manager) setStaff(await api.orgMembers(org.id));
    } catch (e) {
      app.fail(e);
    }
  };
  useEffect(() => {
    void load();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [patientId]);

  const onDose = async (d: Dose, action: DoseAction) => {
    try {
      const updated =
        action === "taken"
          ? await api.take(d.id)
          : action === "skip"
            ? await api.skip(d.id, "Skipped by staff")
            : await api.undo(d.id);
      setDoses((x) => x.map((v) => (v.id === updated.id ? updated : v)));
      setMeds(await api.getMedicines(patientId));
      app.flash(
        action === "taken"
          ? `${d.medName} marked as taken`
          : action === "skip"
            ? `${d.medName} skipped`
            : `${d.medName} reset`,
      );
    } catch (e) {
      app.fail(e);
    }
  };

  if (!p)
    return (
      <div className="page-scroll">
        <SkeletonList rows={4} />
      </div>
    );

  const assignedIds = new Set(p.careTeam.map((t) => t.userId));
  const assignable = staff.filter((s) => s.role !== "owner" && !assignedIds.has(s.userId));

  return (
    <div className="page-scroll">
      <button className="btn ghost sm back-link" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" /> All patients
      </button>
      <PageHeader
        kicker={org.name}
        title={p.name}
        description={[
          p.conditions.join(", "),
          p.dob ? `Born ${p.dob}` : "",
          p.doctor ? `Doctor: ${p.doctor}` : "",
        ]
          .filter(Boolean)
          .join(" · ")}
        actions={
          manager ? (
            <>
              <button className="btn soft" onClick={() => setEditing(true)}>
                <Pencil size={16} aria-hidden="true" /> Edit
              </button>
              <button
                className="btn danger-ghost"
                onClick={async () => {
                  const ok = await confirmAction({
                    title: `Remove ${p.name}?`,
                    message:
                      "They'll be removed from the organisation and their care team loses access. Records are kept for the audit log.",
                    confirmLabel: "Remove patient",
                    tone: "danger",
                  });
                  if (!ok) return;
                  try {
                    await api.archiveOrgPatient(org.id, p.id);
                    app.flash(`${p.name} removed`);
                    onBack();
                  } catch (e) {
                    app.fail(e);
                  }
                }}
              >
                <Trash2 size={16} aria-hidden="true" /> Remove
              </button>
            </>
          ) : undefined
        }
      />

      <div className="enterprise-columns">
        <section className="card">
          <h2 className="section-title">Contact and login</h2>
          <dl className="detail-list">
            <dt>Mobile</dt>
            <dd>{p.mobile || "—"}</dd>
            <dt>Email</dt>
            <dd>{p.email || "—"}</dd>
            <dt>Patient login</dt>
            <dd>
              {p.hasLogin
                ? p.loginPendingSetup
                  ? "Created, setup code not used yet"
                  : "Active (read-only)"
                : "None"}
              {p.canMarkOwnDoses ? " · can mark own doses" : ""}
            </dd>
          </dl>
          {manager && (!p.hasLogin || p.loginPendingSetup) && (
            <button
              className="btn soft sm"
              onClick={async () => {
                try {
                  setCode(await api.orgPatientLogin(org.id, p.id));
                  await load();
                } catch (e) {
                  app.flash(err(e), true);
                }
              }}
            >
              <KeyRound size={14} aria-hidden="true" />{" "}
              {p.hasLogin ? "New setup code" : "Create login"}
            </button>
          )}
          {p.notes && (
            <>
              <h3 className="small-title">Care notes</h3>
              <p>{p.notes}</p>
            </>
          )}
          {p.medicalHistory && (
            <>
              <h3 className="small-title">Medical history</h3>
              <p>{p.medicalHistory}</p>
            </>
          )}
        </section>

        <section className="card">
          <h2 className="section-title">Care team</h2>
          {p.careTeam.length === 0 ? (
            <p className="muted">No one is assigned yet.</p>
          ) : (
            <ul className="care-team-list">
              {p.careTeam.map((t) => (
                <li key={t.id}>
                  <span>
                    <b>{t.name}</b> <RoleChip role={t.role} />
                  </span>
                  {manager && (
                    <button
                      className="btn ghost sm"
                      aria-label={`Remove ${t.name} from ${p.name}'s care team`}
                      onClick={async () => {
                        const ok = await confirmAction({
                          title: `Remove ${t.name}?`,
                          message: `${t.name} will no longer see ${p.name} or get their reminders.`,
                          confirmLabel: "Remove",
                          tone: "danger",
                        });
                        if (!ok) return;
                        try {
                          await api.unassignStaff(org.id, p.id, t.id);
                          await load();
                        } catch (e) {
                          app.fail(e);
                        }
                      }}
                    >
                      <UserMinus size={14} aria-hidden="true" /> Remove
                    </button>
                  )}
                </li>
              ))}
            </ul>
          )}
          {manager && (
            <div className="assign-row">
              <select
                className="input"
                aria-label="Staff member to assign"
                value={assign.userId}
                onChange={(e) => {
                  const m = staff.find((s) => s.userId === e.target.value);
                  setAssign({
                    userId: e.target.value,
                    role: (m?.role === "owner" ? "manager" : m?.role) || "caregiver",
                  });
                }}
              >
                <option value="">
                  {assignable.length ? "Choose staff…" : "Everyone is already assigned"}
                </option>
                {assignable.map((s) => (
                  <option key={s.userId} value={s.userId}>
                    {s.name} ({ROLE_LABEL[s.role]})
                  </option>
                ))}
              </select>
              <select
                className="input"
                aria-label="Role for this patient"
                value={assign.role}
                onChange={(e) => setAssign((a) => ({ ...a, role: e.target.value as OrgRole }))}
              >
                <option value="doctor">Doctor</option>
                <option value="caregiver">Caregiver</option>
                <option value="manager">Manager</option>
              </select>
              <button
                className="btn primary sm"
                disabled={!assign.userId}
                onClick={async () => {
                  try {
                    await api.assignStaff(org.id, p.id, assign.userId, assign.role);
                    setAssign({ userId: "", role: "caregiver" });
                    await load();
                  } catch (e) {
                    app.flash(err(e), true);
                  }
                }}
              >
                <UserPlus size={14} aria-hidden="true" /> Assign
              </button>
            </div>
          )}
        </section>
      </div>

      <div className="segmented" role="tablist" aria-label="Patient sections">
        {(
          [
            ["today", "Today's doses"],
            ["medicines", "Medicines"],
            ["audit", "Audit log"],
          ] as const
        ).map(([k, label]) => (
          <button
            key={k}
            type="button"
            role="tab"
            aria-selected={tab === k}
            className={tab === k ? "selected" : ""}
            onClick={() => setTab(k)}
          >
            {label}
          </button>
        ))}
      </div>

      {tab === "today" && (
        <section className="card dose-list">
          {doses.length === 0 ? (
            <p className="muted">No doses today.</p>
          ) : (
            [...doses]
              .sort((a, b) => a.time.localeCompare(b.time))
              .map((d) => <DoseRow key={d.id} d={d} date={day} onDose={onDose} canAct />)
          )}
        </section>
      )}

      {tab === "medicines" && (
        <section className="card">
          <div className="section-row">
            <h2 className="section-title">Medicines</h2>
            {canPrescribe && (
              <button className="btn primary sm" onClick={() => setWizard("new")}>
                <Plus size={14} aria-hidden="true" /> Add medicine
              </button>
            )}
          </div>
          {meds.filter((m) => !m.endedOn || m.endedOn > day).length === 0 ? (
            <p className="muted">No medicines yet.</p>
          ) : (
            <ul className="org-med-list">
              {meds
                .filter((m) => !m.endedOn || m.endedOn > day)
                .map((m) => (
                  <li key={m.id}>
                    <span>
                      <b>
                        {m.name} {m.strength}
                      </b>
                      <small className="muted">
                        {m.doseAmount ? `${m.doseAmount} · ` : ""}
                        {frequencyLabel(m)} · {m.times.map(fmtTime).join(", ")}
                      </small>
                      <small className={m.stockStatus === "ok" ? "muted" : "warn"}>
                        {m.stockQuantity ?? m.supplyCount} {m.stockUnit || "doses"} left
                        {m.runOutDate ? ` · runs out ${m.runOutDate}` : ""}
                      </small>
                    </span>
                    {canPrescribe && (
                      <span className="row-actions">
                        <button
                          className="btn ghost sm"
                          onClick={() => setWizard(m)}
                          aria-label={`Edit ${m.name}`}
                        >
                          <Pencil size={14} aria-hidden="true" /> Edit
                        </button>
                        <button
                          className="btn danger-ghost sm"
                          aria-label={`Remove ${m.name}`}
                          onClick={async () => {
                            const ok = await confirmAction({
                              title: `Remove ${m.name}?`,
                              message:
                                "No further doses or reminders will be created. Past history is kept.",
                              confirmLabel: "Remove medicine",
                              tone: "danger",
                            });
                            if (!ok) return;
                            try {
                              await api.deleteMedicine(m.id, patientId);
                              await load();
                            } catch (e) {
                              app.fail(e);
                            }
                          }}
                        >
                          <Trash2 size={14} aria-hidden="true" />
                        </button>
                      </span>
                    )}
                  </li>
                ))}
            </ul>
          )}
          {!canPrescribe && (
            <p className="muted small">
              Only the patient's doctor or a manager can change medicines.
            </p>
          )}
        </section>
      )}

      {tab === "audit" && <OrgActivity org={org} patientId={p.id} />}

      {editing && (
        <PatientFormModal
          initial={p}
          onClose={() => setEditing(false)}
          onSave={async (v) => {
            try {
              setP(await api.updateOrgPatient(org.id, p.id, v));
              setEditing(false);
              app.flash("Patient details saved");
              return null;
            } catch (e) {
              return err(e);
            }
          }}
        />
      )}
      {wizard && (
        <MedicineWizard
          initial={wizard === "new" ? blank() : wizard}
          isEdit={wizard !== "new"}
          patientName={p.name}
          onClose={() => setWizard(null)}
          onSave={async (m) => {
            try {
              if (wizard === "new") await api.createMedicine(m, patientId);
              else await api.updateMedicine(wizard.id, m, patientId);
              app.flash(wizard === "new" ? `${m.name} added` : `${m.name} updated`);
              setWizard(null);
              await load();
            } catch (e) {
              app.fail(e);
            }
          }}
        />
      )}
      {code && (
        <SetupCodeDialog
          personName={p.name}
          identifier={p.email || p.mobile}
          result={code}
          onClose={() => setCode(null)}
        />
      )}
    </div>
  );
}
