# Tended web and Android integration

## Purpose

The React application remains the shared product interface for web, Android phones and tablets. Capacitor provides the native container; Android-specific device behaviour is exposed through small, explicit adapters rather than duplicated business workflows.

## Responsibilities

- **React/web:** authentication screens, patient and medicine workflows, family/caregiver views, history, reporting and shared product UI.
- **Native Android:** operating-system notification delivery, reminder scheduling while the device is locked, notification action events and device permissions.
- **API:** authoritative authentication, access control, medication schedules and dose state. A native notification action must still call the API-backed web action; it must not independently change health records.

## Notification action contract

The native reminder scheduler registers the `TENDED_DOSE` action type with these actions:

| Action ID | Web behaviour |
| --- | --- |
| `taken` | Find the current dose from the API and invoke the shared `doseAction(dose, "taken")` workflow. |
| `snooze` | Schedule a replacement local reminder five minutes later, retaining the dose ID and Tended alarm channel. |
| Notification tap | Open the Today workspace; the app refreshes the selected patient's doses through the normal data flow. |

The bridge is implemented in `src/hooks/useNativeNotificationActions.ts`. It is registered only on native platforms and reads current callbacks through refs so listener registration is stable across React renders.

## Reminder lifecycle safety

- Reminder synchronisation cancels only notifications tagged with Tended reminder metadata (`extra.tendedReminder` or the legacy `extra.doseId`). It must not cancel unrelated notifications scheduled by other features or plugins.
- Signing out clears Tended-managed medication reminders so another account cannot see reminders belonging to the previous session.
- The API remains authoritative: a notification action fetches the current dose and uses the shared action path. If the dose has already been taken, skipped or changed, the API's normal validation applies.
- Reminder delivery is subject to Android notification permissions, exact-alarm/background restrictions and manufacturer-specific battery behaviour. The UI must not promise guaranteed delivery when permissions are denied or the OS restricts execution.

## Web and native release compatibility

1. The current Capacitor configuration packages `frontend/dist` into the APK. A hosted web deployment updates browser users, but does not update the bundled web assets in an already-installed Android APK.
2. Until remote web delivery/live updates are implemented, web bundle changes must be included in a new Android APK. Backend/API deployments can remain independent when the API contract is compatible.
3. A change to the native bridge contract, Capacitor plugin configuration, Android manifest or Kotlin/Java implementation also requires a new Android release.
4. A future remote web-delivery mechanism must include signed/verified assets, version compatibility checks, rollback, offline fallback and a minimum supported native bridge version.
5. Keep bridge action IDs and payload fields backward-compatible. If a breaking change is unavoidable, introduce a versioned contract and retain support for the minimum installed APK version during rollout.
6. Keep server-side authorisation and validation in the API. Never treat a WebView/native bridge event as proof of user identity or permission.

## Current scope and follow-up

This integration adds native notification action handling and safer reminder cleanup to the existing web application. It does not yet implement enterprise organisation/seat billing, offline write queues, encrypted Room storage or managed-device deployment. Those require separate API/data-model and Android-native work and should be delivered in independently reviewable changes.
