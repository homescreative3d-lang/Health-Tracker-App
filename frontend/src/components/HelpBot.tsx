import { useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { HelpCircle, Mail, MessageCircleQuestion, Send, X } from "lucide-react";
import { api } from "../api";
import { tokenStore } from "../api/tokenStore";
import { err } from "../lib/errors";
import { FieldError } from "./FieldError";

type Turn = { role: "user" | "assistant"; text: string; suggestSupport?: boolean };

const SUGGESTED: Record<"individual" | "enterprise", string[]> = {
  individual: [
    "Why didn't I get a reminder?",
    "How do I change a medicine's time?",
    "How do I share a patient with family?",
  ],
  enterprise: [
    "How do I add a caregiver?",
    "What can a doctor change?",
    "How does a patient sign in the first time?",
  ],
};

/** App version sent with support messages (set at build time). */
const APP_VERSION = import.meta.env.VITE_APP_VERSION || "web";

/**
 * Help button available on every screen: a help assistant that answers from the Tended help
 * guide, and "Email support", which emails the support team with the user's email as the reply
 * address (signed-out visitors type theirs).
 */
export function HelpBot({ mode }: { mode: "individual" | "enterprise" }) {
  const [open, setOpen] = useState(false);
  const [tab, setTab] = useState<"ask" | "email">("ask");
  const [turns, setTurns] = useState<Turn[]>([]);
  const [question, setQuestion] = useState("");
  const [thinking, setThinking] = useState(false);
  const logRef = useRef<HTMLDivElement>(null);
  const signedIn = !!tokenStore.get();

  // Email form
  const [subject, setSubject] = useState("");
  const [message, setMessage] = useState("");
  const [email, setEmail] = useState("");
  const [errors, setErrors] = useState<Partial<Record<"message" | "email", string>>>({});
  const [sending, setSending] = useState(false);
  const [sent, setSent] = useState("");

  useEffect(() => {
    logRef.current?.scrollTo({ top: logRef.current.scrollHeight, behavior: "smooth" });
  }, [turns, thinking]);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && setOpen(false);
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [open]);

  const ask = async (q: string) => {
    const text = q.trim();
    if (!text || thinking) return;
    setQuestion("");
    const history = turns.map((t) => ({ role: t.role, text: t.text }));
    setTurns((x) => [...x, { role: "user", text }]);
    setThinking(true);
    try {
      const r = await api.askHelp({ question: text, history, mode });
      setTurns((x) => [
        ...x,
        { role: "assistant", text: r.answer, suggestSupport: r.suggestSupport },
      ]);
    } catch (e) {
      setTurns((x) => [
        ...x,
        { role: "assistant", text: `${err(e)} You can also email support.`, suggestSupport: true },
      ]);
    } finally {
      setThinking(false);
    }
  };

  const toEmail = () => {
    const lastQuestion = [...turns].reverse().find((t) => t.role === "user")?.text || "";
    if (!message && lastQuestion) setMessage(lastQuestion);
    if (!subject && lastQuestion) setSubject(lastQuestion.slice(0, 80));
    setTab("email");
  };

  const sendEmail = async (e: FormEvent) => {
    e.preventDefault();
    const problems: typeof errors = {};
    if (message.trim().length < 10)
      problems.message = "Tell us a little more (at least 10 characters) so we can help.";
    if (!signedIn && !/^[^@\s]+@[^@\s]+\.[^@\s]{2,}$/.test(email.trim()))
      problems.email = "Enter your email so we can reply, for example name@example.com.";
    setErrors(problems);
    if (Object.keys(problems).length) return;
    setSending(true);
    try {
      const r = await api.emailSupport({
        subject: subject.trim() || "Help request",
        message: message.trim(),
        email: signedIn ? undefined : email.trim(),
        page: window.location.hash || "/",
        appVersion: APP_VERSION,
        mode,
      });
      setSent(r.message);
      setMessage("");
      setSubject("");
    } catch (x) {
      setErrors({ message: err(x) });
    } finally {
      setSending(false);
    }
  };

  return (
    <>
      <button
        type="button"
        className={open ? "help-fab open" : "help-fab"}
        aria-label={open ? "Close help" : "Help and support"}
        aria-expanded={open}
        onClick={() => setOpen((x) => !x)}
      >
        {open ? <X size={22} aria-hidden="true" /> : <HelpCircle size={24} aria-hidden="true" />}
      </button>
      {open && (
        <section className="help-panel" role="dialog" aria-label="Help and support">
          <header className="help-head">
            <div>
              <b>Help & support</b>
              <small>{mode === "enterprise" ? "Tended Enterprise" : "Tended"}</small>
            </div>
            <div className="segmented" role="tablist" aria-label="Help or email support">
              <button
                type="button"
                role="tab"
                aria-selected={tab === "ask"}
                className={tab === "ask" ? "selected" : ""}
                onClick={() => setTab("ask")}
              >
                <MessageCircleQuestion size={14} aria-hidden="true" /> Ask
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={tab === "email"}
                className={tab === "email" ? "selected" : ""}
                onClick={() => setTab("email")}
              >
                <Mail size={14} aria-hidden="true" /> Email support
              </button>
            </div>
          </header>

          {tab === "ask" ? (
            <>
              <div className="help-log" ref={logRef} aria-live="polite">
                {turns.length === 0 && (
                  <div className="help-welcome">
                    <p>Hi! Ask me anything about using Tended. I can't give medical advice.</p>
                    <div className="help-suggestions">
                      {SUGGESTED[mode].map((s) => (
                        <button key={s} type="button" className="chip" onClick={() => void ask(s)}>
                          {s}
                        </button>
                      ))}
                    </div>
                  </div>
                )}
                {turns.map((t, i) => (
                  <div key={i} className={`help-msg ${t.role}`}>
                    <p>{t.text}</p>
                    {t.suggestSupport && (
                      <button type="button" className="btn soft sm" onClick={toEmail}>
                        <Mail size={14} aria-hidden="true" /> Email support
                      </button>
                    )}
                  </div>
                ))}
                {thinking && (
                  <div className="help-msg assistant">
                    <p className="muted">Looking that up…</p>
                  </div>
                )}
              </div>
              <form
                className="help-input"
                onSubmit={(e) => {
                  e.preventDefault();
                  void ask(question);
                }}
              >
                <input
                  className="input"
                  aria-label="Your question"
                  placeholder="Type your question"
                  value={question}
                  maxLength={1000}
                  onChange={(e) => setQuestion(e.target.value)}
                />
                <button
                  type="submit"
                  className="btn primary sm"
                  aria-label="Send question"
                  disabled={!question.trim() || thinking}
                >
                  <Send size={16} aria-hidden="true" />
                </button>
              </form>
              <p className="help-foot muted">
                Still stuck?{" "}
                <button type="button" className="text-btn" onClick={toEmail}>
                  Email support
                </button>
              </p>
            </>
          ) : sent ? (
            <div className="help-sent" role="status">
              <p>{sent}</p>
              <button type="button" className="btn soft sm" onClick={() => setSent("")}>
                Send another message
              </button>
            </div>
          ) : (
            <form className="help-email" onSubmit={sendEmail} noValidate>
              <p className="muted small">
                {signedIn
                  ? "We'll reply to your account email."
                  : "We'll reply to the email you enter."}{" "}
                Include what you were doing; we add the page you're on.
              </p>
              {!signedIn && (
                <label className={errors.email ? "field has-error" : "field"}>
                  <span className="field-label">
                    Your email <em>required</em>
                  </span>
                  <input
                    className="input"
                    type="email"
                    value={email}
                    aria-invalid={!!errors.email}
                    onChange={(e) => {
                      setEmail(e.target.value);
                      setErrors((x) => ({ ...x, email: undefined }));
                    }}
                  />
                  {errors.email && <FieldError>{errors.email}</FieldError>}
                </label>
              )}
              <label className="field">
                <span className="field-label">
                  Subject <em>optional</em>
                </span>
                <input
                  className="input"
                  value={subject}
                  maxLength={150}
                  onChange={(e) => setSubject(e.target.value)}
                />
              </label>
              <label className={errors.message ? "field has-error" : "field"}>
                <span className="field-label">
                  Message <em>required</em>
                </span>
                <textarea
                  className="input textarea"
                  rows={5}
                  value={message}
                  maxLength={5000}
                  aria-invalid={!!errors.message}
                  onChange={(e) => {
                    setMessage(e.target.value);
                    setErrors((x) => ({ ...x, message: undefined }));
                  }}
                />
                {errors.message && <FieldError>{errors.message}</FieldError>}
              </label>
              <button type="submit" className="btn primary full" disabled={sending}>
                {sending ? "Sending…" : "Send to support"}
              </button>
            </form>
          )}
        </section>
      )}
    </>
  );
}
