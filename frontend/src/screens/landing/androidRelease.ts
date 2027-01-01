import { useEffect, useState } from "react";

const REPO = "homescreative3d-lang/health-companion-android";
/** Shown when the newest version can't be looked up: the same file is one more tap away here. */
export const RELEASES_PAGE = `https://github.com/${REPO}/releases/latest`;

export type AndroidRelease =
  | { state: "loading" | "none" | "unknown" }
  | { state: "ready"; url: string; version: string; megabytes: string; date: string };

type GitHubRelease = {
  tag_name: string;
  published_at: string;
  assets: { name: string; size: number; browser_download_url: string }[];
};

/**
 * The newest published Android app. Every merge to the Android repository publishes one, so the
 * page asks GitHub instead of carrying a link that would go out of date.
 */
export function useAndroidRelease(): AndroidRelease {
  const [release, setRelease] = useState<AndroidRelease>({ state: "loading" });
  useEffect(() => {
    const stop = new AbortController();
    fetch(`https://api.github.com/repos/${REPO}/releases/latest`, { signal: stop.signal })
      .then(async (r) => {
        if (r.status === 404) return setRelease({ state: "none" });
        if (!r.ok) throw new Error(String(r.status));
        const latest = (await r.json()) as GitHubRelease;
        const apk = latest.assets.find((a) => a.name.endsWith(".apk"));
        if (!apk) return setRelease({ state: "none" });
        setRelease({
          state: "ready",
          url: apk.browser_download_url,
          version: latest.tag_name.replace(/^v/, ""),
          megabytes: (apk.size / 1_000_000).toFixed(1),
          date: new Date(latest.published_at).toLocaleDateString(undefined, {
            day: "numeric",
            month: "long",
            year: "numeric",
          }),
        });
      })
      .catch(() => !stop.signal.aborted && setRelease({ state: "unknown" }));
    return () => stop.abort();
  }, []);
  return release;
}

/** True in a browser on an Android phone or tablet, where the file can be installed right away. */
export const onAndroid = /Android/i.test(navigator.userAgent);
