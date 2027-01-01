import { useState } from "react";
import type { FormEvent } from "react";
import { Eye, EyeOff, Lock, Mail } from "lucide-react";
import { api, ApiError, type AuthResult, type CodeSent } from "../../api";
import { EmailCodeForm } from "./EmailCodeForm";
import { GoogleSignIn } from "./GoogleSignIn";
import { SetupCodeForm } from "./SetupCodeForm";
import { Field } from "../../components/Field";
import { InlineError } from "../../components/InlineError";
import { PhoneInput, phoneValid } from "../../components/PhoneInput";
import { deviceTimeZone } from "../../constants/options";

/**
 * Sign-in / sign-up screen with client-side validation matching the API rules.
 * Submitting runs `onSuccess`, which loads the hub (or onboarding for new accounts).
 */
export function LoginScreen({
  initialMode = "signin",
  onSuccess,
  onForgot,
  onError,
  onEnterprise,
}: {
  /** Opens the Enterprise sign-in page. */
  onEnterprise?: () => void;
  /** Tab to open first ("signin" or "signup"), chosen from the landing navbar. */
  initialMode?: "signin" | "signup";
  onSuccess: (r: AuthResult, register: boolean) => Promise<void>;
  onForgot: () => void;
  onError: (m: string) => void;
}) {
  const [mode, setMode] = useState<"signin" | "signup">(initialMode),
    [email, setEmail] = useState(""),
    [password, setPassword] = useState(""),
    [name, setName] = useState(""),
    [phone, setPhone] = useState(""),
    [show, setShow] = useState(false),
    [busy, setBusy] = useState(false),
    [localError, setLocalError] = useState(""),
    // First sign-in with a setup code from a care provider.
    [setup, setSetup] = useState(false),
    // Waiting for the code we emailed.
    [codeSent, setCodeSent] = useState<CodeSent>();
  /** Opens the app, or asks for the emailed code first. */
  const finish = async (r: AuthResult | CodeSent) =>
    "token" in r ? onSuccess(r, !!r.isNewUser) : setCodeSent(r);
  /** Validates the form and calls the login or register endpoint. */
  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setLocalError("");
    const em = email.trim().toLowerCase();
    // Sign-in accepts an email or a mobile number; sign-up needs an email.
    const isMobile = mode === "signin" && /^[+\d][\d\s-]{8,}$/.test(em);
    if (!isMobile && !/^\S+@\S+\.\S+$/.test(em))
      return setLocalError(
        mode === "signin"
          ? "Enter your email or mobile number."
          : "Enter a full email address, for example name@example.com.",
      );
    if (password.length < 8) return setLocalError("Password must be at least 8 characters.");
    if (mode === "signup" && (name.trim().length < 2 || name.trim().length > 80))
      return setLocalError("Enter your name (2–80 characters).");
    if (mode === "signup" && !phoneValid(phone))
      return onError("Enter your mobile number with a valid country code, or leave it empty.");
    setBusy(true);
    try {
      const r =
        mode === "signin"
          ? await api.login({ email: em, password })
          : await api.register({
              timeZoneId: deviceTimeZone(),
              email: em,
              password,
              displayName: name.trim(),
              phone: phone || undefined,
            });
      await finish(r);
    } catch (e) {
      if (e instanceof ApiError && e.code === "setup_required") {
        setSetup(true);
        onError(e.message);
        return;
      }
      onError(e instanceof Error ? e.message : "Unable to complete sign in.");
    } finally {
      setBusy(false);
    }
  };
  return (
    <section className="auth-layout">
      <div className="auth-copy">
        <img className="auth-mark" src="/tended-icon.svg" alt="" width={56} height={56} />
        <h1>Every dose, on time, for everyone you care for.</h1>
        <p>
          Tended keeps medicine schedules, refill reminders and a shared dose record in one calm
          place for patients and family caregivers.
        </p>
        <ul className="feature-pills">
          <li>Daily schedules by time of day</li>
          <li>Refill and missed-dose alerts</li>
          <li>Shared with family, with consent</li>
        </ul>
      </div>
      {codeSent ? (
        <EmailCodeForm sent={codeSent} onSuccess={finish} onBack={() => setCodeSent(undefined)} />
      ) : setup ? (
        <SetupCodeForm
          initialIdentifier={email}
          onSuccess={(r) => onSuccess(r, false)}
          onBack={() => setSetup(false)}
        />
      ) : (
        <form className="auth-card" onSubmit={submit}>
          <div className="auth-card-head">
            <div>
              <h2>{mode === "signin" ? "Welcome back" : "Create your account"}</h2>
              <p className="muted">
                {mode === "signin"
                  ? "Pick up where you left off."
                  : "A few details and you're ready to begin."}
              </p>
            </div>
          </div>
          <div className="segmented" role="tablist" aria-label="Log in or sign up">
            <button
              type="button"
              role="tab"
              aria-selected={mode === "signin"}
              className={mode === "signin" ? "selected" : ""}
              onClick={() => {
                setMode("signin");
                setLocalError("");
              }}
            >
              Log in
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={mode === "signup"}
              className={mode === "signup" ? "selected" : ""}
              onClick={() => {
                setMode("signup");
                setLocalError("");
              }}
            >
              Sign up
            </button>
          </div>
          <GoogleSignIn
            signUp={mode === "signup"}
            canCreate
            onResult={finish}
            onSetupCode={() => setSetup(true)}
          />
          {mode === "signup" && (
            <Field label="Your name">
              <input
                className="input"
                value={name}
                onChange={(e) => setName(e.target.value)}
                placeholder="e.g. Grace Whitfield"
                autoComplete="name"
              />
            </Field>
          )}
          {mode === "signup" && (
            <PhoneInput value={phone} onChange={setPhone} label="Mobile number" />
          )}
          <Field label={mode === "signin" ? "Email or mobile number" : "Email"}>
            <div className="icon-input">
              <Mail aria-hidden="true" />
              <input
                className="input"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                placeholder={mode === "signin" ? "you@email.com or 98450 12345" : "you@email.com"}
                type={mode === "signin" ? "text" : "email"}
                autoComplete={mode === "signin" ? "username" : "email"}
              />
            </div>
          </Field>
          <Field label="Password">
            <div className="icon-input">
              <Lock aria-hidden="true" />
              <input
                className="input"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="At least 8 characters"
                type={show ? "text" : "password"}
                autoComplete={mode === "signin" ? "current-password" : "new-password"}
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
          {localError && <InlineError>{localError}</InlineError>}
          {mode === "signin" && (
            <div className="forgot">
              <button type="button" className="text-btn" onClick={() => setSetup(true)}>
                First time? Use a setup code
              </button>
              <button type="button" className="text-btn" onClick={onForgot}>
                Forgot password?
              </button>
            </div>
          )}
          <button type="submit" className="btn primary full" disabled={busy}>
            {busy ? (
              <>
                <span className="spinner" aria-hidden="true" />
                {mode === "signin" ? "Signing in…" : "Sending a code…"}
              </>
            ) : mode === "signin" ? (
              "Log in"
            ) : (
              "Create account"
            )}
          </button>
          <p className="fine muted">
            Tended organizes medicines; it doesn't replace advice from a doctor or pharmacist.
          </p>
          {onEnterprise && (
            <p className="fine">
              Care home, clinic or agency?{" "}
              <button type="button" className="text-btn" onClick={onEnterprise}>
                Enterprise sign-in
              </button>
            </p>
          )}
        </form>
      )}
    </section>
  );
}
