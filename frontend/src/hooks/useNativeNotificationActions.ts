import { useEffect, useRef } from "react";
import { Capacitor } from "@capacitor/core";
import { api, type Dose, type Patient } from "../api";
import type { DoseAction } from "../components/DoseRow";
import { today } from "../lib/dates";

type HandlerState = {
  patients: Patient[];
  onDose: (dose: Dose, action: DoseAction) => Promise<void> | void;
  onOpenToday: () => void;
};

function notificationId(doseId: string): number {
  let hash = 17;
  for (const char of doseId) hash = (Math.imul(hash, 31) + char.charCodeAt(0)) | 0;
  return 1_500_000_000 + (Math.abs(hash) % 400_000_000);
}

/**
 * Connects Android notification actions to the shared web application state.
 * Notification delivery is native; dose records and permissions remain server-authoritative.
 */
export function useNativeNotificationActions(
  patients: Patient[],
  onDose: (dose: Dose, action: DoseAction) => Promise<void> | void,
  onOpenToday: () => void,
): void {
  const state = useRef<HandlerState>({ patients, onDose, onOpenToday });
  state.current = { patients, onDose, onOpenToday };

  useEffect(() => {
    if (!Capacitor.isNativePlatform()) return;
    let remove: (() => Promise<void>) | undefined;
    let active = true;

    void import("@capacitor/local-notifications").then(async ({ LocalNotifications }) => {
      if (!active) return;
      const listener = await LocalNotifications.addListener(
        "localNotificationActionPerformed",
        async (event) => {
          const notification = event.notification;
          const doseId = notification.extra?.doseId as string | undefined;
          if (!doseId) {
            state.current.onOpenToday();
            return;
          }

          if (event.actionId === "snooze") {
            await LocalNotifications.schedule({
              notifications: [
                {
                  id: notificationId(doseId),
                  title: notification.title,
                  body: notification.body,
                  schedule: { at: new Date(Date.now() + 5 * 60_000), allowWhileIdle: true },
                  channelId: notification.channelId || "tended-alarm-chime-vibrate",
                  sound: notification.sound,
                  actionTypeId: "TENDED_DOSE",
                  extra: { doseId, tendedReminder: true },
                  autoCancel: true,
                },
              ],
            });
            return;
          }

          if (event.actionId === "taken") {
            for (const patient of state.current.patients) {
              if (!patient.id) continue;
              try {
                const doses = await api.getDoses(today(), patient.id);
                const dose = doses.find((item) => item.id === doseId);
                if (dose) {
                  await state.current.onDose(dose, "taken");
                  return;
                }
              } catch {
                // The shared action handler surfaces API failures to the user when possible.
              }
            }
          }

          // Tapping the notification opens the relevant in-app workspace.
          state.current.onOpenToday();
        },
      );
      if (!active) await listener.remove();
      else remove = () => listener.remove();
    }).catch(() => {
      // Native notification actions are an enhancement; the app remains usable without them.
    });

    return () => {
      active = false;
      void remove?.();
    };
  }, []);
}
