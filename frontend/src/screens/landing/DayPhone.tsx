import { useState } from "react";
import { BellRing, Check, CloudOff, Package, Plus } from "lucide-react";
import { CapsuleIcon } from "../../components/CapsuleIcon";
import type { DayMoment } from "./landingContent";

/** One medicine line, as on the app's own screens. */
function Row({ name, note, done }: { name: string; note: string; done?: boolean }) {
  return (
    <div className="ph-row">
      <span className="ph-icon">
        <CapsuleIcon size={17} aria-hidden="true" />
      </span>
      <span>
        <b>{name}</b>
        <small>{note}</small>
      </span>
      {done && <Check size={17} className="ph-done" aria-label="Done" />}
    </div>
  );
}

/** The phone in the hero. Its buttons work, so a visitor can try the moment they are looking at. */
export function DayPhone({ moment, clock }: { moment: DayMoment["id"]; clock: string }) {
  const [rung, setRung] = useState(false);
  const [offline, setOffline] = useState(false);
  const [stock, setStock] = useState(5);

  return (
    <div className="ph" role="group" aria-label={`Example phone at ${clock}`}>
      <div className={`ph-screen ph-${moment}`} key={moment}>
        <div className="ph-bar">
          <span>{clock.replace(/ [AP]M/, "")}</span>
          {moment === "offline" && <CloudOff size={13} aria-label="No internet" />}
        </div>

        {moment === "before" && (
          <>
            <p className="ph-clock">7:45</p>
            <p className="ph-date">Good morning</p>
            <div className="ph-note">
              <b>Metformin in 15 minutes</b>
              <span>Amma, 1 tablet with food. Coming up at 8:00 AM</span>
            </div>
          </>
        )}

        {moment === "alarm" && (
          <>
            <span className={rung ? "ph-bell" : "ph-bell is-ringing"}>
              {rung ? (
                <Check size={38} aria-hidden="true" />
              ) : (
                <BellRing size={34} aria-hidden="true" />
              )}
            </span>
            <p className="ph-big">{rung ? "Taken at 8:00 AM" : "Time for Metformin"}</p>
            <p className="ph-sub">
              {rung ? "Everyone who helps can see it." : "Amma, 500 mg, 1 tablet with food"}
            </p>
            <div className="ph-buttons">
              {rung ? (
                <button onClick={() => setRung(false)}>Ring again</button>
              ) : (
                <>
                  <button className="is-main" onClick={() => setRung(true)}>
                    Taken
                  </button>
                  <span>Snooze 5 min</span>
                </>
              )}
            </div>
          </>
        )}

        {moment === "offline" && (
          <>
            <p className="ph-title">Amma</p>
            <p className="ph-banner" aria-live="polite">
              {offline
                ? "No internet. 1 change saved on this phone."
                : "No internet. You can keep recording doses."}
            </p>
            <div className="ph-card">
              <button
                className="ph-row ph-tick"
                aria-pressed={offline}
                onClick={() => setOffline(!offline)}
              >
                <span className="ph-icon">
                  <CapsuleIcon size={17} aria-hidden="true" />
                </span>
                <span>
                  <b>Vitamin D3</b>
                  <small>{offline ? "Taken 1:10 PM" : "1000 IU, due now"}</small>
                </span>
                <span className="ph-box">{offline && <Check size={15} aria-hidden="true" />}</span>
              </button>
            </div>
            <p className="ph-hint">
              {offline ? "It's sent as soon as you're online." : "Tap the box"}
            </p>
          </>
        )}

        {moment === "refill" && (
          <>
            <p className="ph-title">Refills</p>
            <div className="ph-card">
              <Row
                name="Metformin 500 mg"
                note={stock > 5 ? `${stock} tablets left` : "5 tablets left, about 2 days"}
              />
              <div className="ph-pills" aria-hidden="true">
                {Array.from({ length: 14 }, (_, n) => (
                  <i key={n} className={n < stock ? "is-full" : ""} />
                ))}
              </div>
              <button className="ph-soft" onClick={() => setStock(stock > 5 ? 5 : 35)}>
                {stock > 5 ? (
                  "Undo"
                ) : (
                  <>
                    <Plus size={15} aria-hidden="true" /> Add 30 tablets
                  </>
                )}
              </button>
            </div>
            <div className="ph-card">
              <div className="ph-row">
                <span className="ph-icon">
                  <Package size={15} aria-hidden="true" />
                </span>
                <span>
                  <b>Plan what to buy</b>
                  <small>One list for the days ahead</small>
                </span>
              </div>
            </div>
          </>
        )}

        {moment === "shared" && (
          <>
            <p className="ph-title">Amma today</p>
            <div className="ph-card">
              <Row name="Amlodipine" note="Taken 8:02 PM, by Arjun" done />
              <Row name="Vitamin D3" note="Taken 1:10 PM, by Meera" done />
              <Row name="Metformin" note="Taken 8:00 AM, by Priya" done />
            </div>
          </>
        )}

        {moment === "night" && (
          <>
            <div className="ph-parts" aria-hidden="true">
              {["Morning", "Afternoon", "Evening", "Night"].map((p) => (
                <span key={p} className={`is-${p.toLowerCase()}`}>
                  <Check size={16} />
                  {p}
                </span>
              ))}
            </div>
            <p className="ph-big">All done today</p>
            <p className="ph-sub">The next 31 days of reminders are already on this phone.</p>
          </>
        )}
      </div>
    </div>
  );
}
