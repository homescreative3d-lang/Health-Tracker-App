import { Download } from "lucide-react";
import { onAndroid, RELEASES_PAGE, type AndroidRelease } from "./androidRelease";

const SHOTS = [
  { src: "/app/refills.webp", alt: "Refills: Metformin has 4 tablets left" },
  { src: "/app/today.webp", alt: "Today: one dose due at 1:00 PM, two in the evening" },
  { src: "/app/emergency.webp", alt: "Emergency card: Penicillin allergy, medicines, call 112" },
];

/** The download: always the newest published version, with how to install it. */
export function AndroidDownload({
  release,
  onSignup,
}: {
  release: AndroidRelease;
  onSignup: () => void;
}) {
  return (
    <section className="lp-android" id="android" aria-labelledby="android-title">
      <div className="lp-wrap android-grid">
        <div className="android-copy">
          <h2 id="android-title">Get Tended on your Android phone</h2>
          {release.state === "none" ? (
            <>
              <p>
                The first version is being prepared. Until it's here, use Tended in the browser on
                any phone. Your account will be the same.
              </p>
              <button className="btn light lg" onClick={onSignup}>
                Create your account
              </button>
            </>
          ) : (
            <>
              <p>Free, for Android 6 and newer. Sign in with the account you already have.</p>
              <div className="android-get">
                <a
                  className="btn light lg"
                  href={release.state === "ready" ? release.url : RELEASES_PAGE}
                >
                  <Download size={19} aria-hidden="true" />
                  Download the app
                </a>
                <p className="android-version" aria-live="polite">
                  {release.state === "ready" &&
                    `Version ${release.version}, ${release.megabytes} MB, ${release.date}`}
                  {release.state === "unknown" && "Opens the download page on GitHub"}
                </p>
              </div>
              <ol className="android-steps">
                <li>
                  <b>Open the file</b> when the download ends.
                </li>
                <li>
                  <b>Allow your browser</b> if Android asks about unknown apps. It does this for
                  every app from outside Google Play.
                </li>
                <li>
                  <b>Turn on notifications</b> when Tended asks, so reminders can reach you.
                </li>
              </ol>
              <p className="android-updates">
                After that it looks for new versions by itself, every six hours.
              </p>
            </>
          )}
          {!onAndroid && release.state !== "none" && (
            <div className="android-qr">
              <img src="/app/qr.svg" width={104} height={104} alt="QR code that opens this page" />
              <p>On a computer? Point your phone's camera here.</p>
            </div>
          )}
        </div>
        <div className="android-shots">
          {SHOTS.map((s) => (
            <img key={s.src} src={s.src} alt={s.alt} width={585} height={1215} loading="lazy" />
          ))}
        </div>
      </div>
    </section>
  );
}
