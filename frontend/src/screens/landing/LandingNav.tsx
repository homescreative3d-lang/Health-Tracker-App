import { useEffect, useState } from "react";
import { Menu, X } from "lucide-react";
import { Brand } from "../../components/Brand";

const LINKS = [
  { id: "android", label: "Android app" },
  { id: "features", label: "Features" },
  { id: "enterprise", label: "Care homes" },
  { id: "faq", label: "Questions" },
];

/** Landing navbar with section links and Log in / Sign up. The links fold into a menu on phones. */
export function LandingNav({ onLogin, onSignup }: { onLogin: () => void; onSignup: () => void }) {
  const [menu, setMenu] = useState(false);

  // Close the phone menu with Escape.
  useEffect(() => {
    if (!menu) return;
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && setMenu(false);
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [menu]);

  /** Scrolls to a section without changing the app's hash route. */
  const jump = (id: string) => {
    setMenu(false);
    document.getElementById(id)?.scrollIntoView({ block: "start" });
  };

  return (
    <header className="lp-nav">
      <div className="lp-wrap">
        <Brand onClick={() => window.scrollTo({ top: 0 })} />
        <nav className={menu ? "lp-links is-open" : "lp-links"} aria-label="Sections">
          {LINKS.map((l) => (
            <button key={l.id} onClick={() => jump(l.id)}>
              {l.label}
            </button>
          ))}
          <button className="lp-links-login" onClick={onLogin}>
            Log in
          </button>
        </nav>
        <button className="btn ghost lp-login" onClick={onLogin}>
          Log in
        </button>
        <button className="btn primary" onClick={onSignup}>
          Sign up
        </button>
        <button
          className="icon-btn lp-menu"
          aria-label={menu ? "Close menu" : "Open menu"}
          aria-expanded={menu}
          onClick={() => setMenu((m) => !m)}
        >
          {menu ? <X /> : <Menu />}
        </button>
      </div>
    </header>
  );
}
