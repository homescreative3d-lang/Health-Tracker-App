import { useState } from "react";
import { ArrowLeft, BookOpen, Eye, Building2 } from "lucide-react";
import type { Dose, Medicine } from "../../api";
import { RescheduleDialog } from "../modals/RescheduleDialog";
import { ErrorBoundary } from "../../components/ErrorBoundary";
import { useCare } from "../../hooks/CareAppContext";
import { AppNav } from "../../components/navigation/AppNav";
import { PageHeader } from "../../components/PageHeader";
import { PatientContextBar } from "../../components/PatientContextBar";
import { plural } from "../../lib/text";
import { today } from "../../lib/dates";
import { Today } from "./Today";
import { Calendar } from "./Calendar";
import { Medicines } from "./Medicines";
import { History } from "./History";
import { StockPlanner } from "./StockPlanner";
import { ActivityLog } from "./ActivityLog";
import { Profile } from "./Profile";
import { AccountDetails } from "./AccountDetails";
import { PatientDetails } from "./PatientDetails";
import { FamilyManagement } from "./FamilyManagement";
import { NotificationSettings } from "../notifications/NotificationSettings";
import { ReminderReachBanner } from "../../components/ReminderReachBanner";
import { NotificationInbox } from "../notifications/NotificationInbox";

/** Views that act on a single patient and therefore show the patient switcher. */
const PATIENT_SCOPED = ["calendar", "medicines", "patientDetails", "patientDetailsEdit"];

/**
 * Signed-in workspace: navigation + the active view.
 * Acts as the container that maps controller state/actions to presentational screens.
 */
export function Hub() {
  const app = useCare();
  // Reschedule dialog target: a dose (dose or schedule mode) or a medicine (schedule mode).
  const [resched, setResched] = useState<{ dose: Dose | null; medicine: Medicine | null } | null>(
    null,
  );
  /** Opens the reschedule dialog for a dose, resolving its medicine record. */
  const rescheduleFromDose = (d: Dose) =>
    setResched({ dose: d, medicine: app.allMeds.find((m) => m.id === d.medicineId) || null });
  const { tab, setTab, user, patient, patients, meds } = app;
  const ro = app.readOnly;
  const canAct = app.canActOnDoses(patient);
  const reschedule = !ro && app.can("rescheduling") ? rescheduleFromDose : undefined;
  if (!user || !patient) return null;
  const backToProfile = (
    <button className="btn soft" onClick={() => setTab("profile")}>
      <ArrowLeft size={16} aria-hidden="true" />
      Back to profile
    </button>
  );

  return (
    <>
      <div className="dashboard">
        <aside className="sidebar">
          <div className="side-intro">
            <small>Care plan</small>
            <b>{patient.name || "No patient yet"}</b>
            <span className="muted">
              {plural(meds.length, "medicine")} · Today: {plural(app.todayDoseCount, "dose")}
            </span>
          </div>
          <AppNav
            tab={tab}
            onNavigate={setTab}
            variant="side"
            footer={
              <>
                {(user.enterpriseAccess || (user.organizations?.length ?? 0) > 0) && (
                  <button
                    className="guide-link"
                    aria-label="Switch to Tended Enterprise"
                    onClick={() => app.setWorkspace("enterprise")}
                  >
                    <Building2 size={18} aria-hidden="true" />
                    <span>Enterprise</span>
                  </button>
                )}
                <button
                  className="guide-link"
                  aria-label="How to use Tended"
                  onClick={() => app.setGuide(true)}
                >
                  <BookOpen size={18} aria-hidden="true" />
                  <span>How to use Tended</span>
                </button>
              </>
            }
          />
        </aside>
        <div className="dashboard-main">
          {ro && (
            <div className="readonly-banner" role="status">
              <Eye size={18} aria-hidden="true" />
              <p>
                <b>View-only access.</b>{" "}
                {user.createdByOrganization
                  ? `${user.createdByOrganization} shares this plan with you`
                  : "You're linked as the patient"}
                {patient.name ? ` (${patient.name})` : ""}. Your caregivers manage the plan
                {canAct ? "; you can mark your own doses" : ""}.
              </p>
              {!user.individualProfile && (
                <button
                  type="button"
                  className="btn soft sm"
                  onClick={() => void app.startIndividualProfile()}
                >
                  Start my own profile
                </button>
              )}
            </div>
          )}
          {PATIENT_SCOPED.includes(tab) && patient.id && (
            <PatientContextBar
              patient={patient}
              patients={patients}
              onSelect={(p) => app.selectPatient(p)}
            />
          )}
          <ErrorBoundary key={`eb:${tab}:${patient.id}`}>
            <div className="view" key={`${tab}:${patient.id}`}>
              {tab === "today" && (
                <ReminderReachBanner
                  patientId={patient.id}
                  patientName={patient.name || "this patient"}
                  onSetup={() => setTab("notifications")}
                />
              )}
              {tab === "today" && (
                <Today
                  patient={patient}
                  patients={patients}
                  onPatientSelect={(p) => app.selectPatient(p)}
                  grouped={app.grouped}
                  meds={meds}
                  date={app.selectedDate}
                  onDose={app.doseAction}
                  onReschedule={reschedule}
                  canAct={canAct}
                  readOnly={ro}
                  onAdd={() => app.openWizard()}
                  onAddPatient={() => app.startAddPatient()}
                  onPatientInfo={() => setTab("patientDetails")}
                  loading={app.planLoading}
                />
              )}
              {tab === "calendar" && (
                <Calendar
                  selectedDate={app.selectedDate}
                  setSelectedDate={app.setSelectedDate}
                  grouped={app.grouped}
                  meds={meds}
                  onPause={app.pauseMedicine}
                  onDose={app.doseAction}
                  onReschedule={reschedule}
                  canAct={canAct}
                  readOnly={ro}
                />
              )}
              {tab === "medicines" && (
                <Medicines
                  onOpenPlanner={() => setTab("stock")}
                  meds={meds}
                  hasPatient={!!patient.id}
                  onAdd={() => app.openWizard()}
                  onAddPatient={() => app.startAddPatient()}
                  onEdit={(m) => app.openWizard(m)}
                  onDelete={app.removeMedicine}
                  onResume={app.resumeMedicine}
                  onReschedule={(m) => setResched({ dose: null, medicine: m })}
                  readOnly={ro}
                  highlightId={app.justChangedMedicine}
                  onRefill={app.refillMedicine}
                  onPause={app.pauseMedicine}
                  loading={app.planLoading}
                />
              )}
              {tab === "history" && <History patients={patients} patient={patient} />}
              {tab === "stock" && (
                <StockPlanner patients={patients.filter((p) => p.id)} patient={patient} />
              )}
              {tab === "activity" && app.can("change_history") && (
                <ActivityLog patients={patients.filter((p) => p.id)} patient={patient} />
              )}
              {tab === "profile" && (
                <Profile
                  onOpenActivity={() => setTab("activity")}
                  user={user}
                  patients={patients}
                  setTab={setTab}
                  onPatientView={(p) => app.selectPatient(p, "patientDetails")}
                  onPatientEdit={(p) => app.selectPatient(p, "patientDetailsEdit")}
                  onAddPatient={() => app.startAddPatient()}
                  onAddSelfPatient={() => app.startAddPatient(true)}
                  onGuide={() => app.setGuide(true)}
                  onDeleteAccount={app.deleteAccount}
                  readOnly={ro}
                />
              )}
              {tab === "profileDetails" && (
                <AccountDetails
                  user={user}
                  onBack={() => setTab("profile")}
                  onSave={(u) => {
                    app.setUser(u);
                    app.flash("Your details were saved");
                    setTab("profile");
                  }}
                />
              )}
              {(tab === "patientDetails" || tab === "patientDetailsEdit") && (
                <PatientDetails
                  patient={patient}
                  meds={meds}
                  startEditing={tab === "patientDetailsEdit"}
                  onBack={() => setTab("profile")}
                  onSave={app.savePatient}
                  onAddPatient={() => app.startAddPatient()}
                  readOnly={ro}
                />
              )}
              {tab === "family" && (
                <div className="page-scroll">
                  <PageHeader
                    kicker="Shared care"
                    title="Family"
                    description="Invite trusted people. They see patients only after accepting."
                    actions={backToProfile}
                  />
                  <FamilyManagement
                    family={app.family}
                    notifications={app.notifications}
                    onChange={app.refreshFamily}
                    onRespond={app.respondInvite}
                  />
                </div>
              )}
              {tab === "notifications" && (
                <div className="page-scroll">
                  <PageHeader
                    kicker="Reminders"
                    title="Notification settings"
                    description="Choose when reminders arrive and turn on alerts for this device."
                    actions={backToProfile}
                  />
                  <NotificationSettings />
                  <NotificationInbox notifications={app.notifications} />
                </div>
              )}
            </div>
          </ErrorBoundary>
        </div>
      </div>
      <AppNav tab={tab} onNavigate={setTab} variant="bottom" />
      {resched && (
        <RescheduleDialog
          dose={resched.dose}
          medicine={resched.medicine}
          todayDoses={app.selectedDate === today() ? app.doses : undefined}
          onClose={() => setResched(null)}
          onRescheduleDose={app.rescheduleDose}
          onRescheduleMedicine={app.rescheduleMedicine}
        />
      )}
    </>
  );
}
