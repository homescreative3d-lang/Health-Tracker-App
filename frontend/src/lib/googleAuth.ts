/**
 * Google's own sign-in button (Google Identity Services).
 *
 * The Android app replaces this file with one that uses Android's account picker, because Google
 * doesn't allow sign-in inside an app's web view. Keep the exported function the same in both.
 */
import { Capacitor } from "@capacitor/core";

type GoogleId = {
  initialize(o: {
    client_id: string;
    callback: (r: { credential: string }) => void;
    ux_mode: "popup";
  }): void;
  renderButton(host: HTMLElement, o: Record<string, string | number>): void;
};
declare global {
  interface Window {
    google?: { accounts: { id: GoogleId } };
  }
}

let script: Promise<void> | undefined;
const loadScript = () =>
  (script ??= new Promise<void>((resolve, reject) => {
    const s = document.createElement("script");
    s.src = "https://accounts.google.com/gsi/client";
    s.async = true;
    s.onload = () => resolve();
    s.onerror = () => {
      script = undefined; // let the next visit try again
      s.remove();
      reject(new Error("Google's sign-in button didn't load."));
    };
    document.head.append(s);
  }));

/**
 * Draws the Google button.
 * @param host - Empty element to draw in.
 * @param clientId - Google web client ID.
 * @param onCredential - Called with Google's ID token after the person picks an account.
 * @param _onError - Used by the Android version.
 * @returns False when Google sign-in can't be used here.
 */
export async function mountGoogleButton(
  host: HTMLElement,
  clientId: string,
  onCredential: (credential: string) => void,
  _onError: (message: string) => void,
): Promise<boolean> {
  if (Capacitor.isNativePlatform()) return false;
  await loadScript();
  const id = window.google?.accounts.id;
  if (!id) return false;
  id.initialize({
    client_id: clientId,
    callback: (r) => onCredential(r.credential),
    ux_mode: "popup",
  });
  id.renderButton(host, {
    type: "standard",
    theme: "outline",
    size: "large",
    shape: "pill",
    text: "continue_with",
    logo_alignment: "center",
    width: Math.max(200, Math.min(400, host.clientWidth)),
  });
  return true;
}
