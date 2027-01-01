# Google sign-in and confirmed emails

Nobody gets an account, or a patient's record, from an email address they haven't proven is theirs.

| Situation | What happens |
| --- | --- |
| Sign up with email (a mobile number is optional) | A 6-digit code is emailed. The account is created when it is entered |
| Google, with a Gmail or Google Workspace address | Signed in at once. Google runs that mailbox, so no code is needed |
| Google, with any other address | A code is emailed as well |
| Google, and an older account has that email but never confirmed it | The account's password is asked for once |
| Google, and no account has that email | The person is asked before one is created. Enterprise sign-in never creates one |
| Older account whose email is on a patient's record | A code is asked for at the next sign-in |

Codes last 15 minutes and allow 5 tries. One address gets at most 5 requests an hour.

## Set up

Do this before releasing. **Without working email, nobody can sign up with an email address.**

1. **Email.** On Render, check that `Smtp__Host`, `Smtp__Port`, `Smtp__Username`, `Smtp__Password` and `Smtp__From` are set. Test with "Forgot password".
2. **Google project.** In [Google Cloud Console](https://console.cloud.google.com/auth/overview), fill in the app name, support email and privacy policy. Choose **External**, then publish it.
3. **Web client.** Create an OAuth client of type **Web application**. Under *Authorised JavaScript origins* add the web app's address, such as `https://healthsteady.netlify.app`. For local work add `http://localhost` and `http://localhost:5173`.
4. **API setting.** On Render, set `Google__ClientId` to the web client ID. The button appears once this is set. The ID is public; the client secret isn't used.
5. **Android client.** In the same project, create an OAuth client of type **Android** with package `com.healthcompanion.android` and the SHA-1 of the release key: `keytool -list -v -keystore <your key file>`. It needs no setting in the app.

The Android app draws its own button. Before a public launch, give it Google's official logo and style, as their branding rules require.

## Release order

The API and web app can go out in either order. Android apps installed before this can still sign in, but are told to update when someone tries to sign up.

## Links made before this release

Earlier versions linked accounts to patients without checking the email. They keep working, so please review them:

```sql
SELECT p."Name" AS patient, u."Email", u."DisplayName", u."LastLoginAt"
FROM "Patients" p JOIN "Users" u ON u."Id" = p."LinkedUserId"
WHERE u."EmailConfirmedAt" IS NULL AND p."OrganizationId" IS NULL;
```

To remove a wrong one, clear the patient's email in the app.

## API

| Endpoint | Body | Result |
| --- | --- | --- |
| `GET /api/auth/options` | | `googleClientId`, or null when not set up |
| `POST /api/auth/register` | as before, plus `confirmEmail: true` | 202 with `confirmationId` |
| `POST /api/auth/confirm-email` | `confirmationId`, `code` | 200 with a session |
| `POST /api/auth/resend-code` | `confirmationId` | 202 |
| `POST /api/auth/login` | as before, plus `confirmEmail: true` | 200 with a session, or 202 with `confirmationId` |
| `POST /api/auth/google` | `credential`, `createAccount`, `password?`, `timeZoneId?` | 200, 202, or an error such as `google_no_account` or `google_password_needed` |
