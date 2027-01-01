# Tended Health Tracker

TENDED is a medication and family-care tracker built with React, ASP.NET Core 10 (LTS), EF Core and PostgreSQL.

## Run locally on Windows

Prerequisites: Git, Docker Desktop, .NET 10 SDK, Node.js 20+, and npm.

### 1. Start a local PostgreSQL database

From the repository root:

```powershell
docker compose -f docker-compose.local.yml up -d
```

The local database is created with development-only credentials. Do not reuse these credentials in production.

### 2. Configure the .NET API

Copy the example settings file to the Development settings file:

```powershell
Copy-Item backend/HealthTracker.Api/appsettings.Development.example.json backend/HealthTracker.Api/appsettings.Development.json
```

Change the local JWT key to a private, random value of at least 32 characters. The example settings file is not loaded automatically; the copied `appsettings.Development.json` is.

Start the API:

```powershell
dotnet restore backend/HealthTracker.Api/HealthTracker.Api.csproj
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project backend/HealthTracker.Api/HealthTracker.Api.csproj --urls http://localhost:5000
```

On first startup, the API creates the database schema when the database is empty and initializes the `NotificationRuntimeConfig` table. Swagger is available at `http://localhost:5000/swagger`.

Web Push is optional for local API startup. To test push notifications, generate VAPID keys and configure `WebPush:PublicKey` and `WebPush:PrivateKey`. A browser subscription is required for each test user. Browsers generally require HTTPS for push except on localhost.

### 3. Configure and run the React app

```powershell
Copy-Item frontend/.env.local.example frontend/.env.local
cd frontend
npm install
npm run dev
```

Open the Vite URL shown in the terminal (normally `http://localhost:5173`). The local API allows that origin by default.

### 4. Run checks

From the repository root:

```powershell
dotnet test backend/HealthTracker.Tests/HealthTracker.Tests.csproj
dotnet build backend/HealthTracker.Api/HealthTracker.Api.csproj
cd frontend
npm run build
```

## Architecture

### Frontend (`frontend/src`)

| Folder | Responsibility |
| --- | --- |
| `api/` | Typed endpoints (`endpoints.ts`), HTTP client with `ApiError`, token store, Web Push helper. |
| `hooks/useCareApp.ts` | Controller hook that owns all app state and actions, shared through `CareAppContext`. |
| `screens/` | Presentational screens (auth, onboarding, hub tabs, notifications, modals). |
| `components/` | Shared UI: `Modal`, `DoseRow`, `DoseGroup`, `AppNav`, `ImagePickerButtons`, `Avatar`... |
| `lib/` | Pure helpers: local-time dates, dose action window, file reading, text formatting. |
| `styles/` | Design tokens and CSS layers: tokens → base → layout → components → screens → motion. |

Responsive breakpoints are defined once in `styles/layout.css`:
- **Phone (under 640px):** bottom tab bar.
- **Tablet (640–1023px):** icon rail.
- **Desktop (1024px and up):** sidebar.

The active tab lives in the URL hash (`#/medicines`), so the Back button moves between tabs.

### Backend (`backend/HealthTracker.Api`)

- **Database:** `Data/DatabaseRegistration.cs` builds a single `NpgsqlDataSource`, which is the one connection pool for the whole process. `AppDbContext` is pooled with `AddDbContextPool`; it is intentionally not a singleton, because EF contexts aren't thread-safe.
- **Shared business rules:**
  - `Domain/DoseSchedule.cs` holds the scheduling rules used by both `DoseService` and `NotificationScheduler`.
  - `Services/PatientAccessService.cs` holds the "who can see this patient" rule.
- **Errors:** `Infrastructure/GlobalExceptionHandler.cs` returns `application/problem+json` responses with a `message` field.

### Landing page and brand

- **Landing page:** signed-out visitors see the page in `frontend/src/screens/landing/`. All copy and optional media live in `landingContent.ts`. To show a real photo or video instead of the animated phone preview, set a slide's `media` field.
- **Logo:** the mark (`public/tended-icon.svg`, plus the inline `components/LogoMark.tsx`) is four pill-organizer compartments with a check.
- **Font:** Poppins is self-hosted through `@fontsource/poppins`.

### API documentation (Swagger)

1. Run the API in Development, or set `Swagger__Enabled=true` in any environment.
2. Open `/swagger`.
3. Call `POST /api/auth/login`, click **Authorize**, and paste the returned `token`.

Every endpoint shows its summary, parameters and possible response codes, generated from the XML doc comments.

## Android app

Tended uses Capacitor to package the shared React application as an Android app. The web application remains the shared interface for web, phone and tablet; the native Android layer provides operating-system capabilities such as medication alarms and notification actions.

- The app opens directly on login/signup instead of the public landing page.
- The React layout adapts to phones (bottom navigation), tablets (icon rail) and desktop (sidebar).
- The Android shell uses the same React screens and business workflows as the web application.
- Native medication reminders are scheduled through Capacitor Local Notifications.
- Android notification actions are handled by the shared web dose workflow: **Taken** records the action through the API, **Snooze** schedules a replacement reminder five minutes later, and tapping a reminder opens Today.
- Signing out clears Tended-managed pending medication reminders. Reminder sync only replaces Tended-owned notifications and leaves unrelated notifications intact.

### Update model

- Browser web deployments update the hosted web application. The current Capacitor configuration bundles `frontend/dist` into the APK, so an already-installed Android app does **not** receive web-only changes from a web deployment by itself.
- Until a secure remote web-delivery/live-update mechanism is implemented, web bundle changes must also be packaged into a new APK for Android users. API/backend changes can be deployed independently when the API contract remains compatible.
- Native bridge, Capacitor plugin, Android manifest or Kotlin/Java changes require a new Android release.
- Keep native bridge action IDs and payloads backward-compatible with already-installed APKs.

Android notification delivery depends on user permission and Android OS/device background restrictions. Exact alarms and background execution must be tested on supported Android versions and device manufacturers; delivery cannot be guaranteed when permissions are denied or the OS restricts the app.

See [Android/web integration contract](docs/ANDROID_WEB_INTEGRATION.md) for the bridge behaviour, release compatibility rules and remaining work.
## Push notifications

Push works without any setup. On first start, the API generates a Web Push (VAPID) key pair and stores it in the `ServerSettings` table, so every instance and every restart uses the same keys. The private key never leaves the server.

- **Use your own keys instead:** set `WebPush__PublicKey`, `WebPush__PrivateKey` and, optionally, `WebPush__Subject`. Configured keys always take priority.
- **Devices:** each one enables alerts once, under Profile → Notifications → **Enable alerts on this device**. A device that subscribed with older keys is re-subscribed automatically.
- **Android and desktop:** Chrome, Edge and Firefox work in the browser.
- **iPhone and iPad:** iOS 16.4+ allows web push only after the user taps Share → **Add to Home Screen** and opens Tended from there. The app shows this hint on iOS.
- **In the app:** every notification also appears in the bell, and as a browser alert while the app is open.
- **Troubleshooting:** the settings screen shows a live checklist, and **Send test** reports the exact failure reason.

## Prescription scanning (Gemini)

The medical history timeline can read a photographed or uploaded prescription and pre-fill an entry. The user reviews everything before it's saved; nothing is stored automatically.

1. **Create a key** at Google AI Studio (free tier available).
2. **Set environment variables on the API:**
   - `GEMINI_API_KEY` (required).
   - `Gemini__Model` (optional; default `gemini-3.5-flash-lite`).
   - `Gemini__ShowDataNotice` (optional; default `true`). The notice tells users that, with free keys, Google may use submitted content to improve its services. Set it to `false` only when using a paid key.
3. **Redeploy.** Without a key, the app offers manual entry instead.

The key stays on the server and is sent in a request header, never in a URL. Images and extracted health data are never logged.

## Google sign-in and email codes

Sign-up needs a code sent by email, so SMTP must be configured. Google sign-in appears when `Google__ClientId` is set. See [setup and rules](docs/GOOGLE_SIGN_IN.md).

## Feature flags

- **Default:** every feature is on.
- **Storage:** flags live in the `FeatureFlags` table, and per-user overrides in `UserFeatureOverrides`. Missing flags are created as enabled when the API starts.
- **Admins:** system admins are the emails listed in `Admin__Emails` (comma-separated). They manage flags in Profile → Feature flags, or through `PUT /api/admin/features/{key}` and `PUT /api/admin/features/{key}/users/{userId}`.
- **Enforcement:** the API refuses switched-off endpoints with HTTP 403 (`RequiresFeature`), and the app hides those features.

## Patient view (linked accounts)

- **Linking:** if a patient record has an email and a user signs up or logs in with it, they're linked to that patient. Both sides are notified.
- **Read-only:** a linked user sees that patient's plan, history and caregivers. The server blocks every change except account settings, notifications and, when the caregiver turns on "Can mark own doses", marking their own doses.
- **Unlinking:** clearing or changing the email removes the link.

## Guide PDF

The in-app guide and `public/tended-guide.pdf` share one source: `frontend/src/content/guide.json`. After editing it, rebuild the PDF with `python3 frontend/scripts/build-guide-pdf.py` (requires Playwright + Chromium).

## Stock, refills and the stock planner

- **How stock is kept:** stock is stored as a quantity in units (tablets, ml, puffs, units…), with the unit read from the dose amount. Taking a dose subtracts the dose amount (e.g. ½ tablet), and Undo adds it back.
- **Refill trail:** every first fill, refill and correction is kept in `RefillLogs`. Medicines that existed before this release got an "opening stock" entry, converted once at startup.
- **Stock planner:** `GET /api/patients/{id}/stock-plan?days=N` projects each medicine day by day, following its schedule, dose times, dose amount, pauses and course end. The app's Stock planner screen shows this report and can download it as a PDF.

## Files are served through the API

Photos and documents are never linked to storage directly. Links look like `/api/files/<token>`, where the token is AES-GCM encrypted and expires after 1 hour; its key is stored in `ServerSettings` as `files.tokenKey`. Set `Api__PublicUrl` if the API sits behind a proxy whose public address differs from the request host.

## AI scan limit

The default is 5 scans per user per rolling 24 hours. Both settings live in the database, so no redeploy is needed:

- **Change the default for everyone:** `UPDATE "ServerSettings" SET "Value" = '10' WHERE "Key" = 'ai.scanDailyLimit';`
- **Override for one user:** `UPDATE "Users" SET "AiScanDailyLimit" = 20 WHERE "Email" = 'someone@example.com';` (set it back to `NULL` to use the default).

## Future doses

Viewing a future day no longer writes dose rows; future doses are calculated on the fly. A future dose is stored only when someone acts on it (for example, rescheduling). History shows only what has already happened. Untouched future rows created by older versions are removed automatically at startup.

## Notification scheduler switch

The `NotificationRuntimeConfig` table has one controlling row:

| Key | Value | Behaviour |
| --- | --- | --- |
| `NotificationSchedulerProvider` | `dotnet` | The ASP.NET Core hosted scheduler sends notifications. This is the safe default. |
| `NotificationSchedulerProvider` | `go` | The .NET scheduler pauses its notification work; the separate Go worker is allowed to process notifications. |

Change it only after the Go worker has been deployed and validated. Example SQL:

```sql
UPDATE "NotificationRuntimeConfig"
SET "Value" = 'go', "UpdatedAt" = now()
WHERE "Key" = 'NotificationSchedulerProvider';
```

To switch back to .NET:

```sql
UPDATE "NotificationRuntimeConfig"
SET "Value" = 'dotnet', "UpdatedAt" = now()
WHERE "Key" = 'NotificationSchedulerProvider';
```

Never enable both schedulers at the same time. The .NET scheduler checks the flag each tick; the Go worker listens for config changes after its schema setup and also checks the flag before processing jobs.

## Defect fixes in this branch

- Push notifications include medicine name and strength, with Taken/Skip actions that open the app and apply the action after authentication.
- Login keeps profile data hidden behind the loading screen until user data is loaded successfully.
- Logout clears session state and returns the next login to Today.
- Previously actioned doses remain visible after changing the medicine's scheduled times.
- Dose icons reflect medicine form (pill, injection, drops/syrup, inhaler, powder).
- Today's progress refreshes from dose state and explicitly reports skipped/missed doses as missed.
- The API targets .NET 8 LTS and supports a local PostgreSQL + Vite development setup.

Push notification timing is best-effort at approximately five-second scheduler intervals in the .NET fallback. A notification cannot be guaranteed at the exact millisecond, and delivery while the app is closed depends on a valid push subscription, browser/OS support, and notification permissions.


## Dose action window

The API allows a dose to be marked taken or skipped for up to 12 hours after its scheduled time by default. Operators can change this through the `ServerSettings` row with key `doses.actionWindowHours` (valid range: 1–72 hours). The setting is cached for one minute. Undo uses the same window; undoing a reschedule remains available while the moved dose has not been actioned.
