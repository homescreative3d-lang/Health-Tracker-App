/**
 * Landing page copy, kept in one place so the text can change without touching layout code.
 *
 * Every claim here describes what the product actually does today. There are no
 * invented testimonials or usage numbers: add real ones here when you have them.
 */

/** A moment of the day in the hero. */
export type DayMoment = {
  /** Picks the sky and the phone screen. */
  id: "before" | "alarm" | "offline" | "refill" | "shared" | "night";
  time: string;
  /** Minutes after midnight, to open at the visitor's own time. */
  at: number;
  title: string;
  text: string;
};

export const day: DayMoment[] = [
  {
    id: "before",
    time: "7:45 AM",
    at: 465,
    title: "A nudge first.",
    text: "Choose how many minutes early, from right on time to two hours before.",
  },
  {
    id: "alarm",
    time: "8:00 AM",
    at: 480,
    title: "Then it rings.",
    text: "Pick a full alarm over the lock screen, or a quiet notification.",
  },
  {
    id: "offline",
    time: "1:10 PM",
    at: 790,
    title: "No signal? Carry on.",
    text: "The Android app records the dose and sends it when you're back online.",
  },
  {
    id: "refill",
    time: "5:30 PM",
    at: 1050,
    title: "Before the strip is empty.",
    text: "Supply counts down with each dose, and you're warned in time to buy more.",
  },
  {
    id: "shared",
    time: "8:05 PM",
    at: 1205,
    title: "Arjun gave the evening dose.",
    text: "Priya, in another city, can see it. Nobody has to call and ask.",
  },
  {
    id: "night",
    time: "10:30 PM",
    at: 1350,
    title: "Rest easy.",
    text: "Today is recorded, and tomorrow's reminders are ready.",
  },
];

/** What you get on the web and in the app alike. */
export const everywhere = [
  {
    name: "Real schedules",
    text: "Daily, alternate days, chosen weekdays or custom cycles, grouped by time of day.",
  },
  {
    name: "Exact amounts",
    text: "Half a tablet, 5 ml, two puffs or 10 units, with or without food.",
  },
  {
    name: "Several people",
    text: "Yourself, a parent, a patient. Switch between them in a tap.",
  },
  {
    name: "Family by invitation",
    text: "Relatives see a person only after they accept, and every dose shows who gave it.",
  },
  {
    name: "Move a dose",
    text: "Reschedule one dose or a whole plan. Who, when and why is kept.",
  },
  {
    name: "Scan a prescription",
    text: "AI drafts the entry from a photo, and you check every field before saving.",
  },
  {
    name: "Health records",
    text: "Diagnoses, allergies, results, photos and PDFs on one timeline.",
  },
  {
    name: "A view for the patient",
    text: "They see their own plan, and you decide whether they can record doses.",
  },
  {
    name: "Late doses",
    text: "Record a dose up to 12 hours late. After that it stays missed, so history is honest.",
  },
  {
    name: "Help on every screen",
    text: "Ask how something works, or write to us from the same place.",
  },
];

export const steps = [
  { title: "Create your account", text: "Sign up with your email and the code we send you." },
  { title: "Add who you care for", text: "Yourself, a parent, a partner or a patient." },
  { title: "Add their medicines", text: "Strength, times and how many are left." },
  { title: "Record each dose", text: "One tap when it's taken. Reminders do the rest." },
];

export const careHomeRoles = [
  { name: "Owner", text: "Runs the organisation, including staff and other owners." },
  { name: "Manager", text: "Adds staff and patients, and assigns care teams." },
  { name: "Doctor", text: "Prescriptions, medicines and records for assigned patients." },
  { name: "Caregiver", text: "Sees and records doses for assigned patients, with reminders." },
];

export const careHomePoints = [
  "Today's doses, missed doses and low stock for every patient on one dashboard",
  "Medicine rounds on a phone, patient by patient",
  "Staff join with a one-time setup code and lose access the moment you remove them",
  "A record of every prescription change, and of everyone who opened a patient's records",
];

/** Security practices that the current implementation actually follows. */
export const privacyPoints = [
  {
    title: "Your password is never stored",
    text: "Only a salted hash is. Five wrong tries lock sign-in for 15 minutes.",
  },
  {
    title: "Lost a phone?",
    text: "Reset your password and every phone and browser is signed out.",
  },
  {
    title: "Nobody joins by accident",
    text: "An invitation gives no access until the person accepts it.",
  },
  {
    title: "Files stay private",
    text: "Photos and documents open through links that stop working after an hour.",
  },
];

export const faqs = [
  {
    q: "Does Tended replace advice from my doctor?",
    a: "No. Tended organizes the schedule your doctor or pharmacist gave you and reminds you to follow it. Always ask them before changing a medicine.",
  },
  {
    q: "What happens if a dose is missed?",
    a: "Each dose can be marked taken or skipped from 30 minutes before its scheduled time. If it isn't marked on time you get a missed-dose alert, and you can still record it within the action window (12 hours by default); after that it stays missed in history.",
  },
  {
    q: "Who can see my information?",
    a: "Only you, and people you invite to your family who have accepted. Invitations never grant access on their own.",
  },
  {
    q: "Can I manage medicines for more than one person?",
    a: "Yes. Add yourself and anyone you care for, then switch between them from the Today screen.",
  },
  {
    q: "Can the patient see their own plan?",
    a: "Yes. Add the patient's email to their profile. When they sign in with it they see their medicines, history and caregivers in view-only mode. You decide whether they can mark their own doses.",
  },
  {
    q: "How accurate is prescription scanning?",
    a: "It is a helpful draft, not a final answer. AI can misread handwriting or doses, so Tended always asks you to check every field against the original before saving.",
  },
  {
    q: "What happens when I reschedule a dose?",
    a: "The dose moves to the new time with its own reminders, and the change is recorded with who made it, when and the reason. Everyone caring for the patient is notified.",
  },
  {
    q: "Do I need to install an app?",
    a: "No. Tended works in the browser on phones, tablets and computers. On Android the app is worth it: it can ring over the lock screen and keeps working with no internet.",
  },
  {
    q: "Is the Android app safe to install?",
    a: "Yes. It isn't on Google Play yet, so Android asks before installing it. Allow your browser once; you can switch that off again afterwards. Each later update is checked against its published fingerprint before it installs.",
  },
  {
    q: "Is there an app for iPhone?",
    a: "Not yet. On iPhone, open Tended in the browser and add it to your home screen.",
  },
  {
    q: "What works without internet?",
    a: "In the Android app: reminders, today's doses, medicines, refills and history. What you record is kept on the phone and sent when you're back online. The browser version needs a connection.",
  },
  {
    q: "What files can I attach to a profile?",
    a: "JPEG, PNG and HEIC photos, plus PDF and Excel files up to 10 MB each — handy for prescriptions and lab reports.",
  },
  {
    q: "What is Tended Enterprise?",
    a: "Tended for care homes, clinics and home-care agencies. An organisation has owners, managers, doctors and caregivers; each sees the patients they look after and can do what their role allows. Every change and every view of records is audited.",
  },
  {
    q: "How do I get Enterprise?",
    a: "There's no separate sign-up. Accounts that existed when Enterprise launched can choose Enterprise sign-in and create an organisation. Staff and patients are added by their organisation and sign in the first time with a one-time setup code.",
  },
  {
    q: "My care provider created my account. How do I sign in?",
    a: "Choose “First time? Use a setup code”, enter the email or mobile number they used and the code they gave you, then pick your own password. You can view your plan, and start your own individual profile too.",
  },
];
