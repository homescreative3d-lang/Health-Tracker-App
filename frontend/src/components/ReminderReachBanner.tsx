import { useEffect, useState } from "react";
import { BellOff, X } from "lucide-react";
import { api } from "../api";
import { isNativeApp } from "../lib/nativeAlarms";
import { today } from "../lib/dates";

type Props = {
  /** Patient whose reminders are checked. */
  patientId: string;
  patientName: string;
  /** Opens notification settings. */
  onSetup: () => void;
};

/**
 * Warns when nobody will get this patient's dose reminders (UI-05): no phone or browser of the
 * owner, the family or the linked patient has notifications turned on, and this device isn't
 * the Android app (which rings alarms itself). Before, only Settings showed "0 devices".
 * It can be hidden for the rest of the day.
 */
export function ReminderReachBanner({ patientId, patientName, onSetup }: Props) {
  const [reaches, setReaches] = useState<boolean | null>(null);
  const dismissKey = `tended.reachBanner.${patientId}`;
  const [dismissed, setDismissed] = useState(() => {
    try {
      return localStorage.getItem(dismissKey) === today();
    } catch {
      return false;
    }
  });

  useEffect(() => {
    let live = true;
    setReaches(null);
    void (async () => {
      try {
        if (await isNativeApp()) return live && setReaches(true);
        const reach = await api.getReminderReach(patientId);
        if (live) setReaches(reach.devices > 0);
      } catch {
        if (live) setReaches(true); // don't warn on a failed check
      }
    })();
    return () => {
      live = false;
    };
  }, [patientId]);

  if (reaches !== false || dismissed) return null;
  return (
    <div className="notice warning reach-banner" role="status">
      <BellOff size={18} aria-hidden="true" />
      <p>
        <b>Reminders for {patientName} reach no phone.</b> Nobody caring for {patientName} has
        notifications turned on, so dose reminders only show inside the app.
      </p>
      <button type="button" className="btn primary sm" onClick={onSetup}>
        Set up reminders
      </button>
      <button
        type="button"
        className="icon-btn"
        aria-label="Hide this warning for today"
        onClick={() => {
          setDismissed(true);
          try {
            localStorage.setItem(dismissKey, today());
          } catch {
            // ignore
          }
        }}
      >
        <X size={16} aria-hidden="true" />
      </button>
    </div>
  );
}
