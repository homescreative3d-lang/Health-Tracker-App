import { CareAppContext } from "./hooks/CareAppContext";
import { Capacitor } from "@capacitor/core";
import { useCareApp } from "./hooks/useCareApp";
import { TopBar } from "./components/TopBar";
import { SplashScreen } from "./components/SplashScreen";
import { LandingScreen } from "./screens/landing/LandingScreen";
import { Toast } from "./components/Toast";
import { ConfirmHost } from "./components/ConfirmHost";
import { AlarmOverlay } from "./components/AlarmOverlay";
import { useAlarms } from "./hooks/useAlarms";
import { useNativeNotificationActions } from "./hooks/useNativeNotificationActions";
import { LoginScreen } from "./screens/auth/LoginScreen";
import { ForgotScreen } from "./screens/auth/ForgotScreen";
import { ResetScreen } from "./screens/auth/ResetScreen";
import { RoleScreen } from "./screens/onboarding/RoleScreen";
import { PatientScreen } from "./screens/onboarding/PatientScreen";
import { Hub } from "./screens/hub/Hub";
import { GuideModal } from "./screens/modals/GuideModal";
import { MedicineWizard } from "./screens/modals/MedicineWizard";
import { NotificationPopover } from "./screens/notifications/NotificationPopover";
import { NotificationDetailModal } from "./screens/notifications/NotificationDetailModal";
import { blank } from "./constants/options";
import { EnterpriseLogin } from "./screens/enterprise/EnterpriseLogin";
import { EnterpriseApp } from "./screens/enterprise/EnterpriseApp";
import { HelpBot } from "./components/HelpBot";

/**
 * Root component: creates the app controller, provides it via context and routes
 * between the auth, onboarding and hub screens. All state and behavior live in
 * `useCareApp`; this file only composes the UI.
 */
export default function App() {
  const app = useCareApp();
  const alarms = useAlarms(app.user, app.patients, (p) => app.canActOnDoses(p));
  useNativeNotificationActions(app.patients, app.doseAction, () => app.setTab("today"));

  if (app.loading) return <SplashScreen />;

  if (app.screen === "landing")
    return (
      <>
        <a className="skip-link" href="#main">
          Skip to content
        </a>
        <LandingScreen
          onLogin={() => app.openAuth("signin")}
          onSignup={() => app.openAuth("signup")}
          onEnterprise={app.openEnterpriseLogin}
        />
        <HelpBot mode="individual" />
        <Toast toast={app.toast} onDismiss={app.dismissToast} />
      </>
    );

  return (
    <CareAppContext.Provider value={app}>
      <div className="app-shell">
        <a className="skip-link" href="#main">
          Skip to content
        </a>
        {!(Capacitor.isNativePlatform() && app.screen === "login") && <TopBar />}
        <main
          id="main"
          className={app.screen === "hub" || app.screen === "enterprise" ? "main main-hub" : "main"}
        >
          {app.screen === "enterprise-login" && (
            <EnterpriseLogin
              onSuccess={(r) => app.onAuth(r, false)}
              onForgot={() => app.setScreen("forgot")}
              onIndividual={() => app.setWorkspace("individual")}
            />
          )}
          {app.screen === "enterprise" && app.user && <EnterpriseApp />}
          {app.screen === "login" && (
            <LoginScreen
              key={app.authMode}
              initialMode={app.authMode}
              onSuccess={app.onAuth}
              onForgot={() => app.setScreen("forgot")}
              onError={(m) => app.flash(m, true)}
              onEnterprise={app.openEnterpriseLogin}
            />
          )}
          {app.screen === "forgot" && (
            <ForgotScreen onBack={() => app.setScreen("login")} onSent={(m) => app.flash(m)} />
          )}
          {app.screen === "reset" && (
            <ResetScreen
              onDone={(m) => {
                history.replaceState(null, "", "/");
                app.flash(m);
                app.openAuth("signin");
              }}
              onBack={() => {
                history.replaceState(null, "", "/");
                app.setScreen("login");
              }}
            />
          )}
          {app.screen === "role" && (
            <RoleScreen onPick={(r) => app.chooseRole(r)} onSkip={() => app.chooseRole(null)} />
          )}
          {app.screen === "patient" && app.patient && (
            <PatientScreen
              patient={app.patient}
              role={app.patient.relationship === "self" ? "self" : app.onboardingRole}
              onBack={app.cancelPatientForm}
              onSave={app.savePatient}
            />
          )}
          {app.screen === "hub" && app.patient && app.user && <Hub />}
        </main>

        {app.guide && <GuideModal onClose={() => app.setGuide(false)} />}
        {app.notificationOpen && app.user && (
          <NotificationPopover
            notifications={app.notifications}
            patients={app.patients}
            onClose={() => app.setNotificationOpen(false)}
            onRead={app.readNotification}
            onReadAll={app.readAllNotifications}
            onSelect={app.openNotification}
            onRespond={app.respondInvite}
          />
        )}
        {app.selectedNotification && (
          <NotificationDetailModal
            notification={app.selectedNotification}
            patients={app.patients}
            onClose={() => app.setSelectedNotification(null)}
            onOpenFamily={() => {
              app.setSelectedNotification(null);
              app.setTab("family");
            }}
            onRespond={app.respondInvite}
          />
        )}
        {app.wizard && (
          <MedicineWizard
            key={app.importDraft ? `import-${app.importPosition}` : app.editing?.id || "new"}
            initial={app.editing || app.importDraft?.draft || blank()}
            isEdit={!!app.editing}
            hint={
              app.importDraft
                ? `Medicine ${app.importPosition} of ${app.importTotal} from the prescription. ${app.importDraft.hint}`
                : undefined
            }
            patientName={app.patient?.name}
            onClose={app.closeWizard}
            onSave={app.saveMedicine}
          />
        )}
        <HelpBot
          mode={
            app.screen === "enterprise" || app.screen === "enterprise-login"
              ? "enterprise"
              : "individual"
          }
        />
        <Toast toast={app.toast} onDismiss={app.dismissToast} />
        <ConfirmHost />
        {alarms.active && (
          <AlarmOverlay
            alarm={alarms.active}
            onSnooze={alarms.snooze}
            onDismiss={alarms.dismiss}
            onAct={async (action) => {
              await app.doseAction(alarms.active!.dose, action === "taken" ? "taken" : "skip");
              alarms.dismiss();
            }}
          />
        )}
      </div>
    </CareAppContext.Provider>
  );
}
