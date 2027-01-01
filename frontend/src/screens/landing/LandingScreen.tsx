import { useEffect } from "react";
import { Check } from "lucide-react";
import "@fontsource-variable/gabarito";
import { Brand } from "../../components/Brand";
import { AndroidDownload } from "./AndroidDownload";
import { useAndroidRelease } from "./androidRelease";
import { AppTiles } from "./AppTiles";
import { DayHero } from "./DayHero";
import { Faq } from "./Faq";
import { LandingNav } from "./LandingNav";
import { Town } from "./Town";
import { careHomePoints, careHomeRoles, everywhere, privacyPoints, steps } from "./landingContent";

type LandingScreenProps = {
  /** Opens the auth screen on the Log in tab. */
  onLogin: () => void;
  /** Opens the auth screen on the Sign up tab. */
  onSignup: () => void;
  /** Opens the Enterprise sign-in page. */
  onEnterprise?: () => void;
};

/** Scrolls to a landing section by id. */
const scrollTo = (id: string) => document.getElementById(id)?.scrollIntoView({ block: "start" });

/**
 * Public landing page for signed-out visitors: a day with Tended, what the Android app adds and its
 * download, features, care homes, privacy and questions. Signed-in people go straight to the app.
 */
export function LandingScreen({ onLogin, onSignup, onEnterprise }: LandingScreenProps) {
  const release = useAndroidRelease();

  // The QR code opens "/?app", which goes straight to the download.
  useEffect(() => {
    if (new URLSearchParams(window.location.search).has("app")) scrollTo("android");
  }, []);

  return (
    <div className="landing">
      <LandingNav onLogin={onLogin} onSignup={onSignup} />

      <main id="main">
        <DayHero release={release} onSignup={onSignup} onDownload={() => scrollTo("android")} />

        <section className="lp-section" id="app" aria-labelledby="app-title">
          <div className="lp-wrap">
            <h2 id="app-title">The Android app is ready for the days that don't go to plan</h2>
            <AppTiles />
          </div>
        </section>

        <AndroidDownload release={release} onSignup={onSignup} />

        <section className="lp-section" id="features" aria-labelledby="features-title">
          <div className="lp-wrap lp-aside">
            <div className="lp-aside-head">
              <h2 id="features-title">Everything else a medicine routine needs</h2>
              <p>In the browser and in the app, with one account.</p>
            </div>
            <dl className="lp-list">
              {everywhere.map((f) => (
                <div key={f.name}>
                  <dt>{f.name}</dt>
                  <dd>{f.text}</dd>
                </div>
              ))}
            </dl>
          </div>
        </section>

        <section className="lp-section lp-start" id="how" aria-labelledby="how-title">
          <div className="lp-wrap">
            <h2 id="how-title">Set up in a few minutes</h2>
            <ol className="lp-steps">
              {steps.map((s) => (
                <li key={s.title}>
                  <h3>{s.title}</h3>
                  <p>{s.text}</p>
                </li>
              ))}
            </ol>
          </div>
        </section>

        <section className="lp-section" id="enterprise" aria-labelledby="enterprise-title">
          <div className="lp-wrap lp-homes">
            <div>
              <h2 id="enterprise-title">For care homes, clinics and home-care agencies</h2>
              <ul className="lp-checks">
                {careHomePoints.map((p) => (
                  <li key={p}>
                    <Check size={18} aria-hidden="true" />
                    {p}
                  </li>
                ))}
              </ul>
              {onEnterprise && (
                <button className="btn primary lg" onClick={onEnterprise}>
                  Enterprise sign-in
                </button>
              )}
            </div>
            <dl className="lp-roles">
              {careHomeRoles.map((r) => (
                <div key={r.name}>
                  <dt>{r.name}</dt>
                  <dd>{r.text}</dd>
                </div>
              ))}
            </dl>
          </div>
        </section>

        <section className="lp-section lp-privacy" aria-labelledby="privacy-title">
          <div className="lp-wrap lp-aside">
            <div className="lp-aside-head">
              <h2 id="privacy-title">Health details deserve care too</h2>
            </div>
            <dl className="lp-list">
              {privacyPoints.map((p) => (
                <div key={p.title}>
                  <dt>{p.title}</dt>
                  <dd>{p.text}</dd>
                </div>
              ))}
            </dl>
          </div>
        </section>

        <section className="lp-section" id="faq" aria-labelledby="faq-title">
          <div className="lp-wrap lp-aside">
            <div className="lp-aside-head">
              <h2 id="faq-title">Questions, answered</h2>
              <p>Something else? The help button in the corner works here too.</p>
            </div>
            <Faq />
          </div>
        </section>

        <section className="lp-end" aria-labelledby="end-title">
          <div className="lp-wrap">
            <h2 id="end-title">Start with tonight's dose.</h2>
            <div className="lp-actions">
              <button className="btn light lg" onClick={onSignup}>
                Create your account
              </button>
              <button className="btn outline-light lg" onClick={() => scrollTo("android")}>
                Get the Android app
              </button>
            </div>
          </div>
          <Town />
        </section>
      </main>

      <footer className="lp-footer">
        <div className="lp-wrap">
          <div>
            <Brand onClick={() => window.scrollTo({ top: 0 })} />
            <p>
              Tended helps organize medicine routines. It doesn't provide medical advice, diagnosis
              or treatment. Always follow your doctor's or pharmacist's instructions.
            </p>
            <p>© {new Date().getFullYear()} Tended</p>
          </div>
          <nav aria-label="Footer">
            <button onClick={() => scrollTo("android")}>Android app</button>
            <button onClick={() => scrollTo("features")}>Features</button>
            <button onClick={() => scrollTo("faq")}>Questions</button>
            {onEnterprise && <button onClick={onEnterprise}>Enterprise sign-in</button>}
            <button onClick={onLogin}>Log in</button>
            <button onClick={onSignup}>Sign up</button>
          </nav>
        </div>
      </footer>
    </div>
  );
}
