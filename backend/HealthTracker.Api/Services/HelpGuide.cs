namespace HealthTracker.Api.Services;

/// <summary>
/// The written Tended help guide: what the help assistant answers from (and nothing else), and
/// what the help panel shows. Each section starts with "## ". Keep it in step with the app.
/// </summary>
public static class HelpGuide
{
    /// <summary>The guide as Markdown.</summary>
    public const string Text = """
## What Tended is
Tended keeps a family's or a care provider's medicines on one calm daily plan: reminders before each dose, a record of what was taken, refill alerts before stock runs out, and one shared history for everyone who helps. There are two ways to use it: Individual (families and people managing their own medicines) and Enterprise (care homes, clinics and home-care agencies).

## Signing up and signing in
Individual: choose Sign up on the home page, enter your name, email and a password of at least 8 characters. Sign in with your email or your mobile number (Indian numbers can be typed without +91).
Enterprise: open the Enterprise page (Enterprise sign-in on the home page). There is no sign-up there. Accounts that existed when Enterprise launched can sign in and create an organisation. Staff and patients that an organisation adds sign in with what the organisation gave them.
Forgot your password: choose "Forgot password" on the sign-in page and follow the email link (valid 30 minutes).
After 5 wrong passwords the account locks for 15 minutes.

## First sign-in with a setup code
If a care provider created your account, they give you a one-time setup code (like K7QM-4TZP). On the sign-in page choose "First time? Use a setup code", enter your email or mobile number and the code, then choose your own password. Codes expire after 14 days; ask the organisation for a new one if yours expired.

## Adding a patient
Individual: Profile > People I care for > Add patient. Only the name and, if you're caring for someone else, your relationship are required. The photo is optional.
Enterprise: Patients > Add patient. A valid Indian mobile number or an email is required so the patient can sign in. Owners and managers can add patients.

## Adding a medicine
Medicines > Add medicine. Step 1: name, strength, what it's for, how much per dose. Step 2: dose times, how often, start date. If you add a medicine in the evening, today's earlier times are simply skipped and the first dose is the next upcoming time. Step 3: how many tablets (or ml) you have, how long to give it, and when to remind you to refill. Every problem is shown under its field at once.

## Taking, skipping and undoing doses
On Today, each dose has Take and Skip. You can record a dose from 30 minutes before its time until the action window closes (12 hours by default). The exact time you recorded it is kept. Undo is available while the window is open. A dose not recorded in time shows as missed.

## Changing a medicine's times (rescheduling)
Medicines > Reschedule > Change schedule. Pick when the new times start and give a short reason; it's saved in the change history. If today's dose was already taken or skipped, the new times start tomorrow so there's never a second dose today. The medicine keeps one card and one stock count; its Schedule history shows every version. To move a single dose, use Reschedule on that dose instead.

## Pausing and resuming
Medicines > Pause. No doses are created while a medicine is paused, so nothing shows as missed. Resume ends the pause from today.

## Stock, refills and run-out dates
Each medicine shows tablets left, about how many days that lasts, and the run-out date. Use Refill when you buy more; the refill reminder in the bell is then marked Resolved. The Stock planner shows what to buy for the next days. The Calendar warns on doses after the run-out date.

## Reminders and notifications
Reminders arrive before each dose (15 minutes before by default, repeating every 5 minutes), plus a missed-dose alert. Turn them on for each phone or browser in Profile > Notification settings. If nobody caring for a patient has notifications on, Today shows "Reminders reach no phone" with a button to set them up. On the Android app you can choose alarm-style reminders. Every reminder also appears in the bell, even if the phone notification fails.

## Family sharing (Individual)
Profile > Family: create a family and add people by their exact Tended email. Family members see and help with each other's patients. Admins choose what members can do. People who don't have an account need to sign up first.

## Patient's own view
If a patient's email (or, for organisations, mobile number) is on their record, they can sign in and see their plan read-only. Their caregiver can let them mark their own doses. They can also start their own individual profile from Profile; the shared record stays read-only.

## Enterprise: organisations and roles
An organisation has staff with roles:
- Owner: everything, including deleting the organisation and managing owners.
- Manager: staff, patients and assignments.
- Doctor: prescriptions, medicines and medical records for the patients assigned to them.
- Caregiver: sees and records doses for the patients assigned to them.
Patients see their own record read-only. Owners and managers see every patient; doctors and caregivers only their assigned patients.

## Enterprise: staff and assignments
People > Add staff: name, email or Indian mobile number, and role. Existing Tended accounts are added directly; new people get an account with a one-time setup code (shown once, and emailed if they have an email). Change a role or remove someone from the same page; removing ends their access and assignments at once. On a patient, Care team > Assign adds a doctor, caregiver or manager; Remove ends it.

## Enterprise: audit log
Activity shows every change to patients, prescriptions, staff and assignments, and every time someone viewed a patient's details, prescriptions or medical records, with who and when. Owners and managers see everything; doctors and caregivers see their patients' entries.

## Privacy and data
Your data is used only to run Tended for you. Passwords are stored as strong one-way hashes; setup codes are stored hashed too. You can close your account in Profile; organisations keep their records of the care they provided.

## Troubleshooting
Reminders not arriving: open Profile > Notification settings, turn on notifications for this device and send a test. Check the phone isn't in battery-saver mode for the browser.
"Can't reach Tended": check your connection and try again.
"Too many attempts": wait a minute and try again.
Something else: use Email support in this help panel; include what you were doing. We reply to your account email.
""";

    /// <summary>The guide split into (title, body) sections.</summary>
    public static IReadOnlyList<(string Title, string Body)> Sections { get; } =
        Text.Split("## ", StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .Select(s =>
            {
                var nl = s.IndexOf('\n');
                return nl < 0 ? (s, "") : (s[..nl].Trim(), s[(nl + 1)..].Trim());
            })
            .ToList();

    /// <summary>
    /// The sections that best match a question by shared words (used when AI isn't available,
    /// and to give the AI the most relevant part first).
    /// </summary>
    /// <param name="question">The question.</param>
    /// <param name="take">How many sections.</param>
    public static List<(string Title, string Body)> Search(string question, int take = 2)
    {
        var words = Words(question);
        return Sections
            .Select(s => (s, score: Words(s.Title).Count(words.Contains) * 3 + Words(s.Body).Count(words.Contains)))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score)
            .Take(take)
            .Select(x => x.s)
            .ToList();
    }

    static readonly HashSet<string> Stop = ["the", "a", "an", "to", "and", "or", "of", "in", "on", "for", "is", "it", "my", "i", "how", "do", "can", "what", "why", "when", "with", "be", "are", "you", "your", "me", "this", "that", "does", "not"];

    static HashSet<string> Words(string s) =>
        System.Text.RegularExpressions.Regex.Matches(s.ToLowerInvariant(), "[a-z0-9]+")
            .Select(m => m.Value.Length > 4 && m.Value.EndsWith('s') ? m.Value[..^1] : m.Value)
            .Where(w => w.Length > 2 && !Stop.Contains(w))
            .ToHashSet();
}
