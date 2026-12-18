import { Fragment } from "react";
import { Bell, Check, Pill, Syringe, Users } from "lucide-react";
import { EXAMPLE_CLOCK, EXAMPLE_DAY } from "./landingContent";

/** Which product screen the mock phone shows. */
export type PreviewKind = "today" | "refill" | "family";

/** A miniature dose row used inside the mock screens. */
function MiniDose({
  name,
  meta,
  time,
  state,
  part,
}: {
  name: string;
  meta: string;
  time: string;
  state: "taken" | "due" | "upcoming";
  part: "morning" | "afternoon" | "evening" | "night";
}) {
  return (
    <div className={`mini-dose part-${part} is-${state}`}>
      <span className="mini-dose-icon">
        {name.includes("Insulin") ? <Syringe size={13} /> : <Pill size={13} />}
      </span>
      <span className="mini-dose-copy">
        <b>{name}</b>
        <small>{meta}</small>
      </span>
      <span className="mini-dose-side">
        <small>{time}</small>
        {state === "taken" && (
          <span className="mini-chip ok">
            <Check size={10} /> Taken
          </span>
        )}
        {state === "due" && <span className="mini-take">Take</span>}
        {state === "upcoming" && <span className="mini-chip">Later</span>}
      </span>
    </div>
  );
}

// The hero ring counts every dose of the example day (later ones included).
const heroTaken = EXAMPLE_DAY.filter((d) => d.heroState === "taken").length;
const heroPct = Math.round((heroTaken / EXAMPLE_DAY.length) * 100);

/**
 * Animated phone mockup that previews a real Tended screen. Decorative: the carousel
 * slide's text carries the meaning, so the device is hidden from assistive tech.
 */
export function PhoneMock({ kind }: { kind: PreviewKind }) {
  return (
    <div className={`phone phone-${kind}`} aria-hidden="true">
      <div className="phone-notch" />
      <div className="phone-screen">
        <div className="phone-status">
          <span>{EXAMPLE_CLOCK}</span>
          <span className="phone-brand">
            <img src="/tended-icon.svg" alt="" width={14} height={14} /> tended
          </span>
        </div>

        {kind === "today" && (
          <>
            <p className="phone-kicker">Good evening</p>
            <h4 className="phone-title">Amma's doses today</h4>
            <div className="phone-ring-row">
              <div className="phone-ring" style={{ ["--p" as string]: heroPct }}>
                <span>{heroPct}%</span>
              </div>
              <div className="phone-stats">
                <span>
                  <b>{heroTaken}</b> taken
                </span>
                <span>
                  <b>{EXAMPLE_DAY.length - heroTaken}</b> to go
                </span>
              </div>
            </div>
            {EXAMPLE_DAY.map((d) => (
              <Fragment key={d.name}>
                <div className={`phone-group part-${d.part.toLowerCase()}`}>{d.part}</div>
                <MiniDose
                  name={d.name}
                  meta={d.meta}
                  time={d.time.replace(/ (AM|PM)$/, "")}
                  state={d.heroState}
                  part={d.part.toLowerCase() as "morning" | "afternoon" | "evening" | "night"}
                />
              </Fragment>
            ))}
          </>
        )}

        {kind === "refill" && (
          <>
            <p className="phone-kicker">Notifications</p>
            <h4 className="phone-title">Right on time</h4>
            <div className="phone-notes">
              <div className="phone-note n1">
                <span className="dot amber" />
                <span>
                  <b>Medicine reminder</b>
                  <small>Insulin glargine (10 units) is due at 9:30 PM.</small>
                </span>
              </div>
              <div className="phone-note n2">
                <span className="dot coral" />
                <span>
                  <b>Refill reminder</b>
                  <small>Metformin has 5 doses left. Time to refill.</small>
                </span>
              </div>
              <div className="phone-note n3">
                <span className="dot teal" />
                <span>
                  <b>Medicine due now</b>
                  <small>Amlodipine (5 mg) for Amma is due now.</small>
                </span>
              </div>
            </div>
            <div className="phone-bell">
              <Bell size={18} />
            </div>
          </>
        )}

        {kind === "family" && (
          <>
            <p className="phone-kicker">Shared care</p>
            <h4 className="phone-title">Sharma family</h4>
            <div className="phone-members">
              {[
                ["PS", "Priya", "Owner", "#0B7A6E"],
                ["AS", "Arjun", "Approved", "#5B6BE0"],
                ["MI", "Meera", "Invited", "#E8735A"],
              ].map(([i, n, s, c]) => (
                <div className="phone-member" key={n}>
                  <span className="phone-avatar" style={{ background: c }}>
                    {i}
                  </span>
                  <b>{n}</b>
                  <small className={s === "Invited" ? "pending" : ""}>{s}</small>
                </div>
              ))}
            </div>
            <div className="phone-activity">
              <Users size={14} />
              <span>
                <b>Arjun</b> marked Metformin taken · 8:04 AM
              </span>
            </div>
            <div className="phone-activity a2">
              <Check size={14} />
              <span>
                <b>Priya</b> added Vitamin D3 · Yesterday
              </span>
            </div>
          </>
        )}
      </div>
    </div>
  );
}
