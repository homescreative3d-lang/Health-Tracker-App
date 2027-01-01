import { useState, type CSSProperties } from "react";
import { Download } from "lucide-react";
import { DayPhone } from "./DayPhone";
import { Town } from "./Town";
import { day } from "./landingContent";
import { onAndroid, type AndroidRelease } from "./androidRelease";

/** Opens at the visitor's own time of day. */
function now(): number {
  const d = new Date();
  const t = d.getHours() * 60 + d.getMinutes();
  if (t < 5 * 60) return day.length - 1;
  return day.reduce(
    (best, m, i) => (Math.abs(m.at - t) < Math.abs(day[best].at - t) ? i : best),
    0,
  );
}

/**
 * The hero is one day. Dragging the sun from morning to night changes the sky and shows what Tended
 * does at that moment. Nothing moves by itself.
 */
export function DayHero({
  release,
  onSignup,
  onDownload,
}: {
  release: AndroidRelease;
  onSignup: () => void;
  /** Scrolls to the download section. */
  onDownload: () => void;
}) {
  const [at, setAt] = useState(now);
  const i = Math.round(at);
  const moment = day[i];

  return (
    <section
      className="day"
      data-sky={moment.id}
      style={{ "--at": at } as CSSProperties}
      aria-labelledby="day-title"
    >
      <span className="day-sun" aria-hidden="true" />
      <span className="day-moon" aria-hidden="true" />
      <div className="day-copy">
        <h1 id="day-title">Every dose, every part of the day.</h1>
        <p>
          Tended turns a pile of prescriptions into a calm daily plan. It reminds you before each
          dose, warns you before you run out, and keeps everyone who helps on the same page.
        </p>
        <div className="lp-actions">
          {onAndroid && release.state === "ready" ? (
            <a className="btn lg day-main" href={release.url}>
              <Download size={19} aria-hidden="true" />
              Download for Android
            </a>
          ) : (
            <button className="btn lg day-main" onClick={onSignup}>
              Create your account
            </button>
          )}
          {onAndroid && release.state === "ready" ? (
            <button className="btn lg day-second" onClick={onSignup}>
              Use it in the browser
            </button>
          ) : (
            <button className="btn lg day-second" onClick={onDownload}>
              Get the Android app
            </button>
          )}
        </div>
      </div>

      <DayPhone moment={moment.id} clock={moment.time} />

      <div className="day-ground">
        <Town />
        <div className="day-scrub">
          <p className="day-line" aria-live="polite">
            <b>{moment.title}</b> {moment.text}
          </p>
          <input
            type="range"
            min={0}
            max={day.length - 1}
            step={0.01}
            value={at}
            aria-label="Time of day"
            aria-valuetext={`${moment.time}, ${moment.title}`}
            onChange={(e) => setAt(Number(e.target.value))}
            onPointerUp={() => setAt(i)}
            onBlur={() => setAt(i)}
            onKeyDown={(e) => {
              const step = { ArrowRight: 1, ArrowUp: 1, ArrowLeft: -1, ArrowDown: -1 }[e.key];
              if (!step) return;
              e.preventDefault();
              setAt(Math.min(day.length - 1, Math.max(0, i + step)));
            }}
          />
          {/* The slider says all this to screen readers; these are larger targets for a tap. */}
          <div className="day-times" aria-hidden="true">
            {day.map((m, n) => (
              <span key={m.id} className={n === i ? "is-now" : ""} onClick={() => setAt(n)}>
                {m.time.replace(/ [AP]M/, "")}
                <small>{m.time.slice(-2).toLowerCase()}</small>
              </span>
            ))}
          </div>
        </div>
      </div>
    </section>
  );
}
