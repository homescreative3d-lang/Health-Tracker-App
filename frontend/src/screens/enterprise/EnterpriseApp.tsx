import { useCallback, useEffect, useState } from "react";
import {
  Activity,
  ArrowLeftRight,
  Building2,
  ChevronDown,
  LayoutDashboard,
  LogOut,
  Plus,
  Settings,
  UsersRound,
  UserRoundCog,
} from "lucide-react";
import { api, type Organization } from "../../api";
import { useCare } from "../../hooks/CareAppContext";
import { SkeletonList } from "../../components/Skeleton";
import { err } from "../../lib/errors";
import { CreateOrg } from "./CreateOrg";
import { OrgDashboardView } from "./OrgDashboard";
import { OrgPatients } from "./OrgPatients";
import { OrgPatientDetail } from "./OrgPatientDetail";
import { OrgPeople } from "./OrgPeople";
import { OrgActivity } from "./OrgActivity";
import { OrgSettings } from "./OrgSettings";
import { ROLE_LABEL, isManager } from "./shared";

/** Sections of the Enterprise workspace. */
export type OrgSection = "dashboard" | "patients" | "people" | "activity" | "settings";
const ORG_KEY = "tended.org";

/**
 * The Enterprise workspace: an organisation's dashboard, patients, staff, audit log and
 * settings, shaped by the signed-in member's role. Users without an organisation can create one
 * when their account has Enterprise access; otherwise they're told who can add them.
 */
export function EnterpriseApp() {
  const app = useCare();
  const [orgs, setOrgs] = useState<Organization[] | null>(null);
  const [canCreate, setCanCreate] = useState(false);
  const [orgId, setOrgId] = useState<string | null>(() => {
    try {
      return localStorage.getItem(ORG_KEY);
    } catch {
      return null;
    }
  });
  const [section, setSection] = useState<OrgSection>("dashboard");
  const [patientId, setPatientId] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [switcher, setSwitcher] = useState(false);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    try {
      const r = await api.getOrgs();
      setOrgs(r.organizations);
      setCanCreate(r.canCreate);
      setError("");
    } catch (e) {
      setError(err(e));
      app.fail(e);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  useEffect(() => {
    void load();
  }, [load]);

  const org = orgs?.find((o) => o.id === orgId) || orgs?.[0] || null;
  const choose = (id: string) => {
    setOrgId(id);
    try {
      localStorage.setItem(ORG_KEY, id);
    } catch {
      // ignore
    }
    setSection("dashboard");
    setPatientId(null);
    setSwitcher(false);
  };
  const go = (s: OrgSection) => {
    setSection(s);
    setPatientId(null);
    window.scrollTo({ top: 0 });
  };
  const openPatient = (id: string) => {
    setSection("patients");
    setPatientId(id);
    window.scrollTo({ top: 0 });
  };

  if (!orgs)
    return (
      <div className="enterprise-shell">
        <div className="enterprise-main">
          {error ? <p className="muted">{error}</p> : <SkeletonList rows={4} />}
        </div>
      </div>
    );

  if (!org || creating)
    return (
      <div className="enterprise-shell enterprise-empty">
        <div className="enterprise-main">
          {canCreate ? (
            <CreateOrg
              first={!org}
              onCancel={org ? () => setCreating(false) : undefined}
              onCreated={async (o) => {
                await load();
                await app.refreshUser();
                setCreating(false);
                choose(o.id);
                app.flash(`${o.name} is ready. You're its owner.`);
              }}
            />
          ) : (
            <section className="card enterprise-noaccess">
              <Building2 size={32} aria-hidden="true" />
              <h1>You're not part of an organisation yet</h1>
              <p className="muted">
                Ask your care home, clinic or agency to add you. They'll give you a setup code, or
                add your existing account. New accounts can't create organisations.
              </p>
              <div className="modal-actions">
                <button className="btn soft" onClick={() => app.setWorkspace("individual")}>
                  Go to my individual account
                </button>
                <button className="btn ghost" onClick={app.signOut}>
                  Sign out
                </button>
              </div>
            </section>
          )}
        </div>
      </div>
    );

  const role = org.myRole;
  const nav: { id: OrgSection; label: string; icon: typeof Activity; show: boolean }[] = [
    { id: "dashboard", label: "Dashboard", icon: LayoutDashboard, show: true },
    {
      id: "patients",
      label: isManager(role) ? "Patients" : "My patients",
      icon: UsersRound,
      show: true,
    },
    { id: "people", label: "Staff", icon: UserRoundCog, show: isManager(role) },
    { id: "activity", label: "Audit log", icon: Activity, show: true },
    { id: "settings", label: "Settings", icon: Settings, show: true },
  ];

  return (
    <div className="enterprise-shell">
      <aside className="enterprise-side" aria-label="Enterprise navigation">
        <div className="org-switch">
          <button
            type="button"
            className="org-switch-btn"
            aria-expanded={switcher}
            aria-haspopup="menu"
            onClick={() => setSwitcher((x) => !x)}
          >
            <span className="org-avatar" aria-hidden="true">
              {org.name.slice(0, 1).toUpperCase()}
            </span>
            <span className="org-switch-copy">
              <b>{org.name}</b>
              <small>{ROLE_LABEL[role]}</small>
            </span>
            <ChevronDown size={16} aria-hidden="true" />
          </button>
          {switcher && (
            <div className="org-switch-menu" role="menu">
              {orgs.map((o) => (
                <button
                  key={o.id}
                  role="menuitemradio"
                  aria-checked={o.id === org.id}
                  onClick={() => choose(o.id)}
                >
                  <b>{o.name}</b>
                  <small>{ROLE_LABEL[o.myRole]}</small>
                </button>
              ))}
              {canCreate && (
                <button
                  role="menuitem"
                  onClick={() => {
                    setSwitcher(false);
                    setCreating(true);
                  }}
                >
                  <Plus size={14} aria-hidden="true" /> New organisation
                </button>
              )}
            </div>
          )}
        </div>
        <nav className="enterprise-nav">
          {nav
            .filter((n) => n.show)
            .map((n) => (
              <button
                key={n.id}
                type="button"
                className={section === n.id ? "nav-item active" : "nav-item"}
                aria-current={section === n.id ? "page" : undefined}
                aria-label={n.label}
                onClick={() => go(n.id)}
              >
                <n.icon size={18} aria-hidden="true" />
                <span>{n.label}</span>
              </button>
            ))}
        </nav>
        <div className="enterprise-side-foot">
          <button
            type="button"
            className="nav-item"
            aria-label="Switch to individual account"
            onClick={() => app.setWorkspace("individual")}
          >
            <ArrowLeftRight size={18} aria-hidden="true" />
            <span>Individual account</span>
          </button>
          <button type="button" className="nav-item" aria-label="Sign out" onClick={app.signOut}>
            <LogOut size={18} aria-hidden="true" />
            <span>Sign out</span>
          </button>
        </div>
      </aside>
      <div className="enterprise-main" key={org.id}>
        {section === "dashboard" && (
          <OrgDashboardView org={org} onOpenPatient={openPatient} onGo={go} />
        )}
        {section === "patients" && !patientId && <OrgPatients org={org} onOpen={openPatient} />}
        {section === "patients" && patientId && (
          <OrgPatientDetail org={org} patientId={patientId} onBack={() => setPatientId(null)} />
        )}
        {section === "people" && isManager(role) && <OrgPeople org={org} />}
        {section === "activity" && <OrgActivity org={org} />}
        {section === "settings" && (
          <OrgSettings
            org={org}
            onSaved={(o) => setOrgs((x) => x?.map((y) => (y.id === o.id ? o : y)) ?? null)}
            onLeft={async () => {
              await load();
              await app.refreshUser();
              setOrgId(null);
              go("dashboard");
            }}
          />
        )}
      </div>
    </div>
  );
}
