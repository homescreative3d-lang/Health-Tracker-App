import { useEffect, useRef, useState } from "react";
import { api, ApiError, type AuthResult, type CodeSent } from "../../api";
import { Field } from "../../components/Field";
import { InlineError } from "../../components/InlineError";
import { deviceTimeZone } from "../../constants/options";
import { mountGoogleButton } from "../../lib/googleAuth";

/** What the API needs before it can finish a Google sign-in. */
type Question = { kind: "create" | "password"; credential: string; message: string };

/**
 * "Continue with Google", for both sign-in pages. Shows nothing until Google sign-in is set up on the
 * server. Asks before making a new account, and for the password once when an older account is connected.
 */
export function GoogleSignIn({
  signUp = false,
  canCreate,
  onResult,
  onSetupCode,
}: {
  /** On the Sign up tab a new account is what the person asked for. */
  signUp?: boolean;
  /** False on the Enterprise page, where organisations add people. */
  canCreate: boolean;
  onResult: (r: AuthResult | CodeSent) => Promise<void>;
  onSetupCode: () => void;
}) {
  const host = useRef<HTMLDivElement>(null);
  const [ready, setReady] = useState(false);
  const [question, setQuestion] = useState<Question>();
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const signIn = async (credential: string, createAccount: boolean, withPassword?: string) => {
    setBusy(true);
    setError("");
    try {
      await onResult(
        await api.google({
          credential,
          createAccount,
          password: withPassword,
          timeZoneId: deviceTimeZone(),
        }),
      );
    } catch (e) {
      const code = e instanceof ApiError ? e.code : "";
      const message = e instanceof Error ? e.message : "Couldn't sign in. Try again.";
      if (code === "setup_required") onSetupCode();
      else if (code === "google_password_needed")
        setQuestion({ kind: "password", credential, message });
      else if (code === "google_no_account" && canCreate)
        setQuestion({ kind: "create", credential, message });
      else {
        // Google's answer is only good for a short time; start again rather than get stuck.
        if (code === "google_invalid") setQuestion(undefined);
        setError(
          code === "google_no_account" ? `${message} Ask your organisation to add you.` : message,
        );
      }
    } finally {
      setBusy(false);
    }
  };
  // Google keeps the first callback it is given, so the callback reads the current one from here.
  const latest = useRef(signIn);
  latest.current = signIn;
  const create = useRef(signUp);
  create.current = signUp && canCreate;

  useEffect(() => {
    let gone = false;
    api
      .signInOptions()
      .then(async ({ googleClientId }) => {
        if (!googleClientId || gone || !host.current) return;
        const shown = await mountGoogleButton(
          host.current,
          googleClientId,
          (credential) => void latest.current(credential, create.current),
          setError,
        );
        if (!gone) setReady(shown);
      })
      // Email and password still work, so a missing Google button is not an error to show.
      .catch(() => {});
    return () => {
      gone = true;
    };
  }, []);

  const connect = () => {
    if (!password) return setError("Enter your Tended password.");
    void signIn(question!.credential, create.current, password);
  };

  return (
    <div className={ready ? "google-sign-in" : "google-sign-in waiting"} aria-busy={busy}>
      <div ref={host} className="google-button" hidden={!!question} />
      {question && (
        <div className="google-question">
          <p role="status">{question.message}</p>
          {question.kind === "password" ? (
            <>
              <Field label="Tended password">
                <input
                  className="input"
                  type="password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  // This sits inside the sign-in form, which Enter would send instead.
                  onKeyDown={(e) => {
                    if (e.key !== "Enter") return;
                    e.preventDefault();
                    connect();
                  }}
                  autoComplete="current-password"
                  autoFocus
                />
              </Field>
              <button type="button" className="btn primary full" disabled={busy} onClick={connect}>
                {busy ? "Connecting…" : "Connect Google"}
              </button>
            </>
          ) : (
            <button
              type="button"
              className="btn primary full"
              disabled={busy}
              onClick={() => void signIn(question.credential, true)}
            >
              {busy ? "Creating…" : "Create an account"}
            </button>
          )}
          <button
            type="button"
            className="text-btn"
            onClick={() => {
              setQuestion(undefined);
              setPassword("");
              setError("");
            }}
          >
            Use a different account
          </button>
        </div>
      )}
      {error && <InlineError>{error}</InlineError>}
      {ready && (
        <p className="or-line">
          <span>or</span>
        </p>
      )}
    </div>
  );
}
