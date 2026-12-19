import { useState } from "react";
import type { FormEvent } from "react";
import { KeyRound, Lock, UserRound } from "lucide-react";
import { api, ApiError, type AuthResult } from "../../api";
import { Field } from "../../components/Field";
import { InlineError } from "../../components/InlineError";

/**
 * First sign-in for an account a care provider created: email or mobile number, the one-time
 * setup code they were given, and a new password. Used on both sign-in pages.
 */
export function SetupCodeForm({
  initialIdentifier = "",
  onSuccess,
  onBack,
}: {
  initialIdentifier?: string;
  onSuccess: (r: AuthResult) => Promise<void>;
  onBack: () => void;
}) {
  const [identifier, setIdentifier] = useState(initialIdentifier);
  const [code, setCode] = useState("");
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [errors, setErrors] = useState<
    Partial<Record<"identifier" | "code" | "password" | "confirm", string>>
  >({});
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setError("");
    const problems: typeof errors = {};
    if (!identifier.trim())
      problems.identifier = "Enter the email or mobile number your care provider used.";
    if (code.replace(/[^a-z0-9]/gi, "").length !== 8)
      problems.code = "Enter the 8-character setup code, for example K7QM-4TZP.";
    if (password.length < 8) problems.password = "Choose a password of at least 8 characters.";
    else if (confirm !== password) problems.confirm = "The two passwords don't match.";
    setErrors(problems);
    if (Object.keys(problems).length) return;
    setBusy(true);
    try {
      const r = await api.firstLogin({
        identifier: identifier.trim(),
        setupCode: code.trim(),
        newPassword: password,
      });
      await onSuccess(r);
    } catch (x) {
      setError(
        x instanceof ApiError || x instanceof Error ? x.message : "Couldn't sign in. Try again.",
      );
    } finally {
      setBusy(false);
    }
  };

  return (
    <form className="auth-card setup-code-card" onSubmit={submit} noValidate>
      <div className="auth-card-head">
        <div>
          <h2>First sign-in</h2>
          <p className="muted">
            Use the setup code your care provider gave you, then choose your own password.
          </p>
        </div>
      </div>
      <Field label="Email or mobile number" required error={errors.identifier}>
        <div className="icon-input">
          <UserRound aria-hidden="true" />
          <input
            className="input"
            value={identifier}
            onChange={(e) => {
              setIdentifier(e.target.value);
              setErrors((x) => ({ ...x, identifier: undefined }));
            }}
            placeholder="you@email.com or 98450 12345"
            autoComplete="username"
          />
        </div>
      </Field>
      <Field label="Setup code" required error={errors.code}>
        <div className="icon-input">
          <KeyRound aria-hidden="true" />
          <input
            className="input setup-code-input"
            value={code}
            onChange={(e) => {
              setCode(e.target.value.toUpperCase());
              setErrors((x) => ({ ...x, code: undefined }));
            }}
            placeholder="K7QM-4TZP"
            autoComplete="one-time-code"
            maxLength={12}
          />
        </div>
      </Field>
      <Field label="New password" required error={errors.password}>
        <div className="icon-input">
          <Lock aria-hidden="true" />
          <input
            className="input"
            type="password"
            value={password}
            onChange={(e) => {
              setPassword(e.target.value);
              setErrors((x) => ({ ...x, password: undefined }));
            }}
            placeholder="At least 8 characters"
            autoComplete="new-password"
          />
        </div>
      </Field>
      <Field label="Confirm password" required error={errors.confirm}>
        <div className="icon-input">
          <Lock aria-hidden="true" />
          <input
            className="input"
            type="password"
            value={confirm}
            onChange={(e) => {
              setConfirm(e.target.value);
              setErrors((x) => ({ ...x, confirm: undefined }));
            }}
            autoComplete="new-password"
          />
        </div>
      </Field>
      {error && <InlineError>{error}</InlineError>}
      <button type="submit" className="btn primary full" disabled={busy}>
        {busy ? "Setting up…" : "Set password and sign in"}
      </button>
      <button type="button" className="text-btn" onClick={onBack}>
        Back to sign in
      </button>
    </form>
  );
}
