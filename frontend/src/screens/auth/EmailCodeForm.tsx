import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import { api, ApiError, type AuthResult, type CodeSent } from "../../api";
import { err } from "../../lib/errors";
import { Field } from "../../components/Field";
import { InlineError } from "../../components/InlineError";

/** Enters the 6-digit code that proves the email. There is no way past it without the code. */
export function EmailCodeForm({
  sent,
  onSuccess,
  onBack,
}: {
  sent: CodeSent;
  onSuccess: (r: AuthResult) => Promise<void>;
  /** Back to the form, to fix the email or start again. */
  onBack: () => void;
}) {
  const [code, setCode] = useState("");
  const [error, setError] = useState("");
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const [ended, setEnded] = useState(false);
  const [wait, setWait] = useState(60);

  useEffect(() => {
    if (wait <= 0) return;
    const t = window.setTimeout(() => setWait(wait - 1), 1000);
    return () => window.clearTimeout(t);
  }, [wait]);

  const run = async (step: () => Promise<void>) => {
    setBusy(true);
    setError("");
    setNote("");
    try {
      await step();
    } catch (e) {
      setError(err(e));
      if (e instanceof ApiError && e.code === "code_ended") setEnded(true);
    } finally {
      setBusy(false);
    }
  };

  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (code.length !== 6) return setError("Enter the 6-digit code from the email.");
    void run(async () => onSuccess(await api.confirmEmail(sent.confirmationId, code)));
  };

  return (
    <form className="auth-card" onSubmit={submit} noValidate>
      <div className="auth-card-head">
        <h2>Check your email</h2>
        <p className="muted">
          We sent a code to <b>{sent.email}</b>. It works for {sent.expiresInMinutes} minutes. Not
          there? Look in spam.
        </p>
      </div>
      {!ended && (
        <Field label="6-digit code">
          <input
            className="input email-code-input"
            value={code}
            onChange={(e) => {
              setCode(e.target.value.replace(/\D/g, "").slice(0, 6));
              setError("");
            }}
            inputMode="numeric"
            autoComplete="one-time-code"
            autoFocus
          />
        </Field>
      )}
      {error && <InlineError>{error}</InlineError>}
      {note && (
        <p className="fine" role="status">
          {note}
        </p>
      )}
      {!ended && (
        <>
          <button type="submit" className="btn primary full" disabled={busy}>
            {busy ? "Checking…" : "Continue"}
          </button>
          <button
            type="button"
            className="text-btn"
            disabled={busy || wait > 0}
            onClick={() =>
              void run(async () => {
                await api.resendCode(sent.confirmationId);
                setCode("");
                setWait(60);
                setNote("We sent a new code. The old one no longer works.");
              })
            }
          >
            {wait > 0 ? `Send a new code in ${wait} s` : "Send a new code"}
          </button>
        </>
      )}
      <button type="button" className="text-btn" onClick={onBack}>
        {ended ? "Start again" : "Use a different email"}
      </button>
    </form>
  );
}
