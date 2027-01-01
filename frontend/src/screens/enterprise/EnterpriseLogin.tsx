import { useState } from "react";
import type { FormEvent } from "react";
import {
  Building2,
  ClipboardCheck,
  Eye,
  EyeOff,
  Lock,
  ShieldCheck,
  UserRound,
  UsersRound,
} from "lucide-react";
import { api, ApiError, type AuthResult, type CodeSent } from "../../api";
import { Field } from "../../components/Field";
import { InlineError } from "../../components/InlineError";
import { EmailCodeForm } from "../auth/EmailCodeForm";
import { GoogleSignIn } from "../auth/GoogleSignIn";
import { SetupCodeForm } from "../auth/SetupCodeForm";

/**
 * Tended Enterprise sign-in for care homes, clinics and agencies. There is no sign-up here:
 * accounts that existed when Enterprise launched can sign in and create an organisation; staff
 * and patients added by an organisation sign in with the setup code they were given.
 */
export function EnterpriseLogin({
  onSuccess,
  onForgot,
  onIndividual,
}: {
  onSuccess: (r: AuthResult) => Promise<void>;
  onForgot: () => void;
  /** Back to the individual (family) app. */
  onIndividual: () => void;
}) {
  const [identifier, setIdentifier] = useState("");
  const [password, setPassword] = useState("");
  const [show, setShow] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [errors, setErrors] = useState<{ identifier?: string; password?: string }>({});
  const [setup, setSetup] = useState(false);
  const [codeSent, setCodeSent] = useState<CodeSent>();

  /** Opens the workspace, or asks for the emailed code first. */
  const finish = async (r: AuthResult | CodeSent) => ("token" in r ? onSuccess(r) : setCodeSent(r));

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setError("");
    const problems: typeof errors = {};
    if (!identifier.trim()) problems.identifier = "Enter your work email or mobile number.";
    if (!password) problems.password = "Enter your password.";
    setErrors(problems);
    if (Object.keys(problems).length) return;
    setBusy(true);
    try {
      await finish(await api.login({ email: identifier.trim(), password }));
    } catch (x) {
      if (x instanceof ApiError && x.code === "setup_required") {
        setSetup(true);
        return;
      }
      setError(x instanceof Error ? x.message : "Couldn't sign in. Try again.");
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="auth-layout enterprise-auth">
      <div className="auth-copy">
        <span className="enterprise-badge">
          <Building2 size={16} aria-hidden="true" /> Tended Enterprise
        </span>
        <h1>Medicines for every resident, with every role in its place.</h1>
        <p>
          For care homes, clinics and home-care agencies: one dashboard for all your patients, staff
          roles from owner to caregiver, and an audit trail of every change and every view.
        </p>
        <ul className="enterprise-points">
          <li>
            <UsersRound size={18} aria-hidden="true" /> Owners, managers, doctors and caregivers,
            each with the right access
          </li>
          <li>
            <ClipboardCheck size={18} aria-hidden="true" /> Assign and remove care teams per patient
          </li>
          <li>
            <ShieldCheck size={18} aria-hidden="true" /> Every prescription change and view is
            audited
          </li>
        </ul>
      </div>
      {codeSent ? (
        <EmailCodeForm
          sent={codeSent}
          onSuccess={onSuccess}
          onBack={() => setCodeSent(undefined)}
        />
      ) : setup ? (
        <SetupCodeForm
          initialIdentifier={identifier}
          onSuccess={onSuccess}
          onBack={() => setSetup(false)}
        />
      ) : (
        <form className="auth-card" onSubmit={submit} noValidate>
          <div className="auth-card-head">
            <div>
              <h2>Enterprise sign-in</h2>
              <p className="muted">Use the account your organisation knows you by.</p>
            </div>
          </div>
          <GoogleSignIn canCreate={false} onResult={finish} onSetupCode={() => setSetup(true)} />
          <Field label="Work email or mobile number" required error={errors.identifier}>
            <div className="icon-input">
              <UserRound aria-hidden="true" />
              <input
                className="input"
                value={identifier}
                onChange={(e) => {
                  setIdentifier(e.target.value);
                  setErrors((x) => ({ ...x, identifier: undefined }));
                }}
                placeholder="you@carehome.in or 98450 12345"
                autoComplete="username"
              />
            </div>
          </Field>
          <Field label="Password" required error={errors.password}>
            <div className="icon-input">
              <Lock aria-hidden="true" />
              <input
                className="input"
                type={show ? "text" : "password"}
                value={password}
                onChange={(e) => {
                  setPassword(e.target.value);
                  setErrors((x) => ({ ...x, password: undefined }));
                }}
                autoComplete="current-password"
              />
              <button
                type="button"
                onClick={() => setShow(!show)}
                aria-label={show ? "Hide password" : "Show password"}
              >
                {show ? <EyeOff /> : <Eye />}
              </button>
            </div>
          </Field>
          {error && <InlineError>{error}</InlineError>}
          <div className="forgot">
            <button type="button" className="text-btn" onClick={() => setSetup(true)}>
              First time? Use a setup code
            </button>
            <button type="button" className="text-btn" onClick={onForgot}>
              Forgot password?
            </button>
          </div>
          <button type="submit" className="btn primary full" disabled={busy}>
            {busy ? "Signing in…" : "Sign in to Enterprise"}
          </button>
          <p className="fine muted">
            There's no sign-up here. Your organisation adds staff and patients; existing Tended
            accounts can create an organisation after signing in.
          </p>
          <p className="fine">
            Managing medicines for your family?{" "}
            <button type="button" className="text-btn" onClick={onIndividual}>
              Go to Tended for families
            </button>
          </p>
        </form>
      )}
    </section>
  );
}
