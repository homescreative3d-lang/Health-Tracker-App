/**
 * Landing page copy and media, kept in one place so marketing text, real photos or
 * videos can be swapped in without touching layout code.
 *
 * Every claim here describes what the product actually does today. There are no
 * invented testimonials or usage numbers — add real ones here when you have them.
 */

/** Optional real media. Leave `null` to show the built-in animated product previews. */
export type SlideMedia = {
  type: "image" | "video";
  src: string;
  alt: string;
  poster?: string;
} | null;

/** One hero carousel slide. `preview` picks the built-in animated phone screen. */
export type HeroSlide = {
  id: string;
  label: string;
  title: string;
  text: string;
  preview: "today" | "refill" | "family";
  media: SlideMedia;
};

export const heroSlides: HeroSlide[] = [
  {
    id: "today",
    label: "Daily plan",
    title: "The whole day, sorted into four compartments",
    text: "Morning, afternoon, evening and night — just like a pill organizer, with a Take button when each dose is due.",
    preview: "today",
    media: null,
  },
  {
    id: "refill",
    label: "Reminders",
    title: "Nudged before every dose, warned before you run out",
    text: "Choose how early reminders start and how often they repeat. Refill alerts arrive at the level you set.",
    preview: "refill",
    media: null,
  },
  {
    id: "family",
    label: "Shared care",
    title: "Everyone who helps sees the same plan",
    text: "Invite family after they create an account. They see your patients only once they accept, and every dose shows who marked it.",
    preview: "family",
    media: null,
  },
];

/** Short factual highlights shown under the hero (product facts, not usage stats). */
export const facts = [
  { value: "4", label: "daypart compartments" },
  { value: "0–120", label: "minutes of reminder lead time" },
  { value: "30 min", label: "early to 12 hours late to mark a dose" },
  { value: "Every", label: "change audited: who, when, why" },
];

/** Feature grid. `art` selects an illustration in Illustrations.tsx. */
export const features = [
  {
    art: "schedule",
    title: "A schedule that reads like your day",
    text: "Daily, every other day, chosen weekdays or custom cycles. Doses are grouped by time of day so nothing hides.",
  },
  {
    art: "bell",
    title: "Reminders that keep trying",
    text: "A first nudge before the dose, gentle repeats, and a final alert on time — on any device you enable.",
  },
  {
    art: "refill",
    title: "Refills before the bottle is empty",
    text: "Tended counts down supply as doses are taken and warns you at your threshold.",
  },
  {
    art: "family",
    title: "Family care with consent",
    text: "Share patients with relatives or carers only after they accept. Every action records who did it.",
  },
  {
    art: "folder",
    title: "Health details in one profile",
    text: "Conditions, history, doctor, prescription photos and files (PDF, Excel, images) for each person.",
  },
  {
    art: "clock",
    title: "Reschedule with a full change log",
    text: "Move one dose or change a whole schedule. Every change records who made it, when and why.",
  },
  {
    art: "scan",
    title: "Medical history, scanned in seconds",
    text: "A timeline of diagnoses, prescriptions and results. Photograph a prescription and AI drafts the entry for you to check.",
  },
  {
    art: "eye",
    title: "A view for the patient too",
    text: "Add the patient's email and they can see their own plan and caregivers, read-only unless you allow dose marking.",
  },
  {
    art: "chart",
    title: "History you can actually use",
    text: "Filter by person, medicine, dates or time of day to see what was taken, skipped or missed.",
  },
] as const;

export const steps = [
  { title: "Create your account", text: "Sign up with email. It takes under a minute." },
  {
    title: "Add who you care for",
    text: "Yourself, a parent, a partner or a patient — add as many as you need.",
  },
  { title: "Add each medicine", text: "Strength, schedule, dose times and how many are left." },
  {
    title: "Take, skip, stay on track",
    text: "Mark doses as they happen and let reminders handle the rest.",
  },
];

export const audiences = [
  {
    id: "caregivers",
    tab: "Caregivers",
    title: "Caring for a parent or patient",
    points: [
      "Manage several people from one account and switch in a tap",
      "See what's due now, what's coming and what was missed",
      "Keep doctor details and prescriptions with each profile",
    ],
  },
  {
    id: "patients",
    tab: "Patients",
    title: "Managing your own medicines",
    points: [
      "A personal health profile kept separate from people you care for",
      "Reminders on your phone or computer before every dose",
      "A clear record to bring to your next appointment",
    ],
  },
  {
    id: "families",
    tab: "Families",
    title: "Sharing care across a household",
    points: [
      "One shared plan instead of group-chat updates",
      "Approved members can mark doses and see who did what",
      "Access starts only when each person accepts the invitation",
    ],
  },
] as const;

/** Security practices that the current implementation actually follows. */
export const privacyPoints = [
  {
    title: "Passwords are hashed",
    text: "Only a salted PBKDF2-SHA512 hash (210,000 rounds) is stored. Five wrong tries lock sign-in for 15 minutes.",
  },
  { title: "Sessions expire", text: "Sign-ins last 8 hours, then you're asked to log in again." },
  {
    title: "Consent before sharing",
    text: "Family members see a patient only after accepting an invitation.",
  },
  {
    title: "Private file storage",
    text: "Photos and documents are stored privately and opened through links that expire after one hour.",
  },
  {
    title: "Every view audited (Enterprise)",
    text: "Organisations see who changed a prescription and who opened a patient's records, and when.",
  },
];

/** Release notes shown in the landing page's "What's new" section (newest first). */
export const whatsNew = [
  {
    tag: "New",
    title: "Tended Enterprise",
    items: [
      "For care homes, clinics and agencies: one dashboard for every patient",
      "Owner, manager, doctor and caregiver roles; assign or remove care teams per patient",
      "An audit log of every change and every view of records and prescriptions",
    ],
  },
  {
    tag: "New",
    title: "Help, whenever you need it",
    items: [
      "Ask the help assistant anything about using Tended, right in the app",
      "Email support from the same panel; we reply to your account email",
      "Sign in with your mobile number, or a setup code from your care provider",
    ],
  },
  {
    tag: "Improved",
    title: "Schedules and reminders you can rely on",
    items: [
      "Changing a medicine's times keeps one card and one stock count, with its schedule history",
      "A warning when a patient's reminders reach no phone",
      "Refill alerts mark themselves resolved when stock is topped up",
    ],
  },
  {
    tag: "New",
    title: "Rescheduling you can trust",
    items: [
      "Move a single dose or change a whole schedule from any date",
      "A reason is required and saved, along with who changed what and when",
      "One card per dose per day, with its change history built in",
    ],
  },
  {
    tag: "New",
    title: "Medical history timeline",
    items: [
      "Diagnoses, prescriptions, procedures, allergies and results on one timeline",
      "Scan a prescription: AI drafts the entry, you check every field before saving",
      "Preview photos, PDFs and Excel reports without downloading",
    ],
  },
  {
    tag: "New",
    title: "Patients and families, together",
    items: [
      "Patients can sign in to view their own plan; caregivers decide if they can mark doses",
      "Family admins choose who can add or remove members, and approve with consent",
      "Phone numbers with country codes, one tap to call from any phone",
    ],
  },
  {
    tag: "Improved",
    title: "Clearer every day",
    items: [
      "The dose that's due now glows so it can't be missed",
      "Skipped and missed doses are counted separately",
      "Exact dose amounts: ½ tablet, 5 ml, 2 puffs",
    ],
  },
];

export const faqs = [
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
    a: "No. Tended works in the browser on phones, tablets and computers. To get alerts, turn on notifications for this device in Settings.",
  },
  {
    q: "What files can I attach to a profile?",
    a: "JPEG, PNG and HEIC photos, plus PDF and Excel files up to 10 MB each — handy for prescriptions and lab reports.",
  },
];

/**
 * One example day shared by the hero phone picture and the "Try it" demo, so both show the
 * same medicines at the same times. `heroState` is how the phone picture shows each dose at
 * {@link EXAMPLE_CLOCK}; its ring counts all four doses.
 */
export const EXAMPLE_DAY: {
  part: "Morning" | "Afternoon" | "Evening" | "Night";
  name: string;
  strength: string;
  meta: string;
  /** 12-hour display time. */
  time: string;
  heroState: "taken" | "due" | "upcoming";
}[] = [
  {
    part: "Morning",
    name: "Metformin",
    strength: "500 mg",
    meta: "500 mg · with food",
    time: "8:00 AM",
    heroState: "taken",
  },
  {
    part: "Afternoon",
    name: "Vitamin D3",
    strength: "1000 IU",
    meta: "1000 IU",
    time: "1:00 PM",
    heroState: "taken",
  },
  {
    part: "Evening",
    name: "Amlodipine",
    strength: "5 mg",
    meta: "5 mg",
    time: "7:00 PM",
    heroState: "due",
  },
  {
    part: "Night",
    name: "Insulin glargine",
    strength: "10 units",
    meta: "10 units",
    time: "9:30 PM",
    heroState: "upcoming",
  },
];

/** Clock shown on the hero phone (matches the doses' states above). */
export const EXAMPLE_CLOCK = "7:02";
