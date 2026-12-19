import {
  ArrowRight,
  BellRing,
  Building2,
  LifeBuoy,
  Lock,
  Mail,
  MessageCircleQuestion,
  PlayCircle,
  Sparkles,
  Stethoscope,
  UserRoundCog,
  UsersRound,
} from "lucide-react";
import { Brand } from "../../components/Brand";
import { AudienceTabs } from "./AudienceTabs";
import { Faq } from "./Faq";
import { HeroCarousel } from "./HeroCarousel";
import { FeatureArt, ShieldArt } from "./Illustrations";
import { LandingNav } from "./LandingNav";
import { TryItDemo } from "./TryItDemo";
import { facts, features, heroSlides, privacyPoints, steps, whatsNew } from "./landingContent";
import { useInView } from "./useInView";

type LandingScreenProps = {
  /** Opens the auth screen on the Log in tab. */
  onLogin: () => void;
  /** Opens the auth screen on the Sign up tab. */
  onSignup: () => void;
  /** Opens the Enterprise sign-in page. */
  onEnterprise?: () => void;
};

/** Enterprise roles shown on the landing page. */
const ENTERPRISE_ROLES = [
  {
    icon: Building2,
    title: "Owner",
    text: "Runs the organisation: everything, including staff and owners.",
  },
  {
    icon: UserRoundCog,
    title: "Manager",
    text: "Adds staff and patients, assigns and removes care teams.",
  },
  {
    icon: Stethoscope,
    title: "Doctor",
    text: "Prescriptions, medicines and records for assigned patients.",
  },
  {
    icon: UsersRound,
    title: "Caregiver",
    text: "Sees and records doses for assigned patients, with reminders.",
  },
];

/** Smooth-scrolls to a landing section by id. */
const scrollTo = (id: string) =>
  document.getElementById(id)?.scrollIntoView({ behavior: "smooth", block: "start" });

/**
 * Public landing page shown to signed-out visitors: product tour carousel, facts, features,
 * a playable demo, how it works, audiences, reminders, privacy, FAQ and a final call to action.
 * Signed-in users skip straight to the app (the flow is unchanged).
 */
export function LandingScreen({ onLogin, onSignup, onEnterprise }: LandingScreenProps) {
  const how = useInView<HTMLOListElement>(0.3);
  const reminders = useInView<HTMLDivElement>(0.3);

  return (
    <div className="landing">
      <LandingNav onLogin={onLogin} onSignup={onSignup} onEnterprise={onEnterprise} />

      <main id="main">
        {/* ---------- Hero ---------- */}
        <section className="hero">
          <div className="hero-ribbon" aria-hidden="true" />
          <div className="landing-wrap hero-grid">
            <div className="hero-copy">
              <span className="hero-pill">
                <span className="hero-pill-dots" aria-hidden="true">
                  <i />
                  <i />
                  <i />
                  <i />
                </span>
                New: Tended Enterprise for care homes, clinics and agencies
              </span>
              <h1>Every dose, every part of the day.</h1>
              <p className="hero-lead">
                Tended turns a pile of prescriptions into a calm daily plan, with reminders before
                each dose, refill alerts before you run out, and one shared record for everyone who
                helps.
              </p>
              <div className="hero-ctas">
                <button className="btn primary lg" onClick={onSignup}>
                  Create your account
                  <ArrowRight size={18} aria-hidden="true" />
                </button>
                <button className="btn soft lg" onClick={() => scrollTo("try")}>
                  <PlayCircle size={18} aria-hidden="true" />
                  Try the demo
                </button>
              </div>
              <p className="hero-fine">
                Already using Tended?{" "}
                <button className="text-btn" onClick={onLogin}>
                  Log in
                </button>
                {onEnterprise && (
                  <>
                    {" "}
                    · Care provider?{" "}
                    <button className="text-btn" onClick={onEnterprise}>
                      Enterprise sign-in
                    </button>
                  </>
                )}
              </p>
            </div>
            <HeroCarousel slides={heroSlides} />
          </div>
        </section>

        {/* ---------- Facts ---------- */}
        <section className="facts" aria-label="Tended at a glance">
          <div className="landing-wrap facts-grid">
            {facts.map((f) => (
              <div className="fact" key={f.label}>
                <b>{f.value}</b>
                <span>{f.label}</span>
              </div>
            ))}
          </div>
        </section>

        {/* ---------- Features ---------- */}
        <section className="landing-section" id="features" aria-labelledby="features-title">
          <div className="landing-wrap">
            <div className="section-intro">
              <span className="eyebrow">Features</span>
              <h2 id="features-title">Everything a medicine routine needs, nothing it doesn't</h2>
              <p>
                Built around how care actually happens: several people, several medicines, and a day
                with four parts.
              </p>
            </div>
            <div className="feature-grid">
              {features.map((f) => (
                <article className="feature-card" key={f.title}>
                  <FeatureArt name={f.art} />
                  <h3>{f.title}</h3>
                  <p>{f.text}</p>
                </article>
              ))}
            </div>
          </div>
        </section>

        {/* ---------- Try it ---------- */}
        <section className="landing-section try-section" id="try" aria-labelledby="try-title">
          <div className="landing-wrap">
            <div className="section-intro">
              <span className="eyebrow">Try it</span>
              <h2 id="try-title">Take today's doses, right here</h2>
              <p>
                Tap each compartment to mark a dose. This is exactly how the Today screen works,
                minus the reminders.
              </p>
            </div>
            <TryItDemo onSignup={onSignup} />
          </div>
        </section>

        {/* ---------- How it works ---------- */}
        <section className="landing-section" id="how" aria-labelledby="how-title">
          <div className="landing-wrap">
            <div className="section-intro">
              <span className="eyebrow">How it works</span>
              <h2 id="how-title">Set up in four steps</h2>
            </div>
            <ol ref={how.ref} className={how.inView ? "steps in-view" : "steps"}>
              {steps.map((s, i) => (
                <li className="step" key={s.title} style={{ ["--i" as string]: i }}>
                  <span className="step-num" aria-hidden="true">
                    {i + 1}
                  </span>
                  <h3>{s.title}</h3>
                  <p>{s.text}</p>
                </li>
              ))}
            </ol>
          </div>
        </section>

        {/* ---------- Audiences ---------- */}
        <section className="landing-section tinted" aria-labelledby="who-title">
          <div className="landing-wrap">
            <div className="section-intro">
              <span className="eyebrow">Who it's for</span>
              <h2 id="who-title">Made for the people doing the caring</h2>
            </div>
            <AudienceTabs />
          </div>
        </section>

        {/* ---------- Enterprise ---------- */}
        <section
          className="landing-section enterprise-section"
          id="enterprise"
          aria-labelledby="enterprise-title"
        >
          <div className="landing-wrap">
            <div className="section-intro">
              <span className="eyebrow">Tended Enterprise</span>
              <h2 id="enterprise-title">For care homes, clinics and home-care agencies</h2>
              <p>
                One dashboard for every patient you look after, with every role in its place and
                every change on the record.
              </p>
            </div>
            <div className="enterprise-role-grid">
              {ENTERPRISE_ROLES.map((r) => (
                <article className="feature-card enterprise-role" key={r.title}>
                  <r.icon size={26} aria-hidden="true" />
                  <h3>{r.title}</h3>
                  <p>{r.text}</p>
                </article>
              ))}
            </div>
            <div className="split enterprise-split">
              <ul className="check-list">
                <li>
                  Organisation dashboard: today's doses, missed doses, low stock and patients
                  without a care team
                </li>
                <li>
                  Staff management: add people by email or Indian mobile number, change roles,
                  remove access instantly
                </li>
                <li>
                  No public sign-up: people you add get a one-time setup code and choose their own
                  password
                </li>
                <li>
                  Audit log of every prescription change and every time someone opens a patient's
                  records
                </li>
                <li>Reminders go to the caregivers assigned to each patient</li>
              </ul>
              <div className="card enterprise-cta-card">
                <Building2 size={28} aria-hidden="true" />
                <h3>Already use Tended?</h3>
                <p>
                  Accounts that existed when Enterprise launched can sign in and create an
                  organisation today. Staff and patients are added by their organisation.
                </p>
                {onEnterprise && (
                  <button className="btn primary" onClick={onEnterprise}>
                    Enterprise sign-in <ArrowRight size={16} aria-hidden="true" />
                  </button>
                )}
              </div>
            </div>
          </div>
        </section>

        {/* ---------- Reminders ---------- */}
        <section className="landing-section" aria-labelledby="remind-title">
          <div className="landing-wrap split">
            <div className="split-copy">
              <span className="eyebrow">Reminders</span>
              <h2 id="remind-title">Reminders that respect your day</h2>
              <p>
                Pick how many minutes before a dose the first reminder arrives and how often it
                repeats. A final alert fires on time, and if a dose is still unmarked an hour later,
                you'll know it was missed. Today also warns when a patient's reminders reach no
                phone.
              </p>
              <ul className="check-list">
                <li>Works on any phone or computer where you turn notifications on</li>
                <li>Take or Skip right from the notification</li>
                <li>Refill alerts at the threshold you choose</li>
              </ul>
            </div>
            <div
              ref={reminders.ref}
              className={reminders.inView ? "notify-stack in-view" : "notify-stack"}
              aria-hidden="true"
            >
              {[
                ["15 min before", "Metformin 500 mg is due at 8:00 PM", "amber"],
                ["On time", "Metformin 500 mg is due now", "teal"],
                ["Refill", "Amlodipine has 5 doses left", "coral"],
              ].map(([t, m, c], i) => (
                <div className={`notify-card c-${c}`} key={t} style={{ ["--i" as string]: i }}>
                  <span className="notify-icon">
                    <BellRing size={16} />
                  </span>
                  <span>
                    <b>{t}</b>
                    <small>{m}</small>
                  </span>
                  {i < 2 && <span className="notify-take">Take</span>}
                </div>
              ))}
            </div>
          </div>
        </section>

        {/* ---------- Help ---------- */}
        <section className="landing-section tinted" id="help" aria-labelledby="help-title">
          <div className="landing-wrap">
            <div className="section-intro">
              <span className="eyebrow">Help & support</span>
              <h2 id="help-title">Help is one tap away</h2>
              <p>Open the help button in the corner of any screen, including this one.</p>
            </div>
            <div className="feature-grid help-grid">
              <article className="feature-card">
                <MessageCircleQuestion size={26} aria-hidden="true" />
                <h3>Ask the help assistant</h3>
                <p>
                  Questions about reminders, rescheduling, family or Enterprise, answered from the
                  Tended guide.
                </p>
              </article>
              <article className="feature-card">
                <Mail size={26} aria-hidden="true" />
                <h3>Email support</h3>
                <p>
                  Write to us from the same panel. We reply to your account email, with a reference
                  number.
                </p>
              </article>
              <article className="feature-card">
                <LifeBuoy size={26} aria-hidden="true" />
                <h3>Never medical advice</h3>
                <p>
                  Questions about doses or interactions go to your doctor or pharmacist; we'll tell
                  you so.
                </p>
              </article>
            </div>
          </div>
        </section>

        {/* ---------- Privacy ---------- */}
        <section className="landing-section privacy" aria-labelledby="privacy-title">
          <div className="landing-wrap split reverse">
            <ShieldArt />
            <div className="split-copy">
              <span className="eyebrow light">Privacy</span>
              <h2 id="privacy-title">Health details deserve care too</h2>
              <div className="privacy-grid">
                {privacyPoints.map((p) => (
                  <div className="privacy-item" key={p.title}>
                    <Lock size={18} aria-hidden="true" />
                    <div>
                      <b>{p.title}</b>
                      <p>{p.text}</p>
                    </div>
                  </div>
                ))}
              </div>
            </div>
          </div>
        </section>

        {/* ---------- FAQ ---------- */}
        <section className="landing-section whats-new" id="new" aria-labelledby="new-title">
          <div className="landing-wrap">
            <div className="section-intro">
              <span className="eyebrow">What's new</span>
              <h2 id="new-title">Fresh in Tended</h2>
              <p>The latest improvements, shaped by families who use Tended every day.</p>
            </div>
            <div className="new-grid">
              {whatsNew.map((r, i) => (
                <article className="new-card" key={r.title} style={{ ["--i" as string]: i }}>
                  <span className={r.tag === "New" ? "new-tag" : "new-tag improved"}>
                    <Sparkles size={12} aria-hidden="true" /> {r.tag}
                  </span>
                  <h3>{r.title}</h3>
                  <ul>
                    {r.items.map((it) => (
                      <li key={it}>{it}</li>
                    ))}
                  </ul>
                </article>
              ))}
            </div>
          </div>
        </section>

        <section className="landing-section" id="faq" aria-labelledby="faq-title">
          <div className="landing-wrap faq-wrap">
            <div className="section-intro left">
              <span className="eyebrow">FAQ</span>
              <h2 id="faq-title">Questions, answered</h2>
              <p>Anything else? Create an account and open “How it works” inside the app.</p>
            </div>
            <Faq />
          </div>
        </section>

        {/* ---------- CTA ---------- */}
        <section className="cta-band">
          <div className="landing-wrap cta-inner">
            <h2>Start tonight's doses on the right foot.</h2>
            <p>Set up your first medicine in a couple of minutes.</p>
            <div className="hero-ctas centered">
              <button className="btn light lg" onClick={onSignup}>
                Create your account
                <ArrowRight size={18} aria-hidden="true" />
              </button>
              <button className="btn outline-light lg" onClick={onLogin}>
                Log in
              </button>
            </div>
          </div>
        </section>
      </main>

      <footer className="landing-footer">
        <div className="landing-wrap footer-grid">
          <div>
            <Brand />
            <p className="footer-note">
              Tended helps organize medicine routines. It doesn't provide medical advice, diagnosis
              or treatment. Always follow your doctor's or pharmacist's instructions.
            </p>
          </div>
          <nav aria-label="Footer">
            <button onClick={() => scrollTo("features")}>Features</button>
            <button onClick={() => scrollTo("try")}>Try it</button>
            <button onClick={() => scrollTo("faq")}>FAQ</button>
            {onEnterprise && <button onClick={onEnterprise}>Enterprise sign-in</button>}
            <button onClick={onLogin}>Log in</button>
            <button onClick={onSignup}>Sign up</button>
          </nav>
        </div>
        <div className="landing-wrap footer-bottom">© {new Date().getFullYear()} Tended</div>
      </footer>
    </div>
  );
}
