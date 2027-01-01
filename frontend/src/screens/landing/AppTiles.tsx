import { Check, Phone } from "lucide-react";

/** What the Android app does that a browser can't. Each picture shows the thing itself. */
export function AppTiles() {
  return (
    <div className="tiles">
      <article className="tile tile-rings">
        <div>
          <h3>Rings with no internet</h3>
          <p>
            Your phone keeps 31 days of reminders itself. They come with the app closed, the phone
            locked, no signal, and after a restart.
          </p>
        </div>
        <div className="art-month" aria-hidden="true">
          {Array.from({ length: 31 }, (_, n) => (
            <i key={n} />
          ))}
        </div>
      </article>

      <article className="tile tile-two">
        <div className="art-two" aria-hidden="true">
          <span>
            <b>Priya</b>Taken 8:04 <Check size={15} />
          </span>
          <span>
            <b>Arjun</b>Taken 8:06
          </span>
        </div>
        <div>
          <h3>Two people, one dose</h3>
          <p>
            If two of you record the same dose while one phone is offline, the first record stays
            and both of you are told. Edits to different details are merged.
          </p>
        </div>
      </article>

      <article className="tile tile-list">
        <div className="art-list" aria-hidden="true">
          {[
            ["Metformin", "500 mg", "Morning, Evening"],
            ["Amlodipine", "5 mg", "Evening"],
            ["Vitamin D3", "1000 IU", "Afternoon"],
          ].map(([n, s, t]) => (
            <span key={n}>
              <b>{n}</b>
              {s}
              <em>{t}</em>
            </span>
          ))}
        </div>
        <div>
          <h3>A whole prescription at once</h3>
          <p>Type several medicines on one page, check them, and add them together.</p>
        </div>
      </article>

      <article className="tile tile-doctor">
        <div>
          <h3>One page for the doctor</h3>
          <p>
            Doses taken and missed, with blood pressure and sugar readings. Share it as text or PDF
            before the appointment.
          </p>
        </div>
        <svg className="art-chart" viewBox="0 0 260 130" aria-hidden="true">
          {[
            [34, 92],
            [30, 88],
            [38, 94],
            [26, 84],
            [36, 90],
            [32, 86],
            [44, 96],
            [40, 92],
          ].map(([a, b], n) => (
            <rect key={n} x={12 + n * 31} y={a} width={12} height={b - a} rx={6} />
          ))}
          <path d="M0 118H260" />
        </svg>
      </article>

      <article className="tile tile-hindi">
        <div className="art-hindi" aria-hidden="true">
          <small lang="hi">क्या आपने यह ले ली?</small>
          <span lang="hi">हाँ, ले ली</span>
        </div>
        <div>
          <h3>One big button for Amma</h3>
          <p>
            People who take their own medicines get a screen with a single question, in English or
            Hindi.
          </p>
        </div>
      </article>

      <article className="tile tile-sos">
        <div className="art-sos" aria-hidden="true">
          <span>
            <Phone size={16} /> Call 112
          </span>
          <p>
            Allergies<b>Penicillin</b>
          </p>
        </div>
        <div>
          <h3>An emergency card</h3>
          <p>Allergies, conditions, medicines and who to call, two taps from the home screen.</p>
        </div>
      </article>
    </div>
  );
}
