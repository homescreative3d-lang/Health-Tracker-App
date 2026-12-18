import type { ReactNode } from "react";
import { AlertCircle } from "lucide-react";

/** A validation message shown directly under the field it belongs to, announced to screen readers. */
export function FieldError({ id, children }: { id?: string; children: ReactNode }) {
  return (
    <small id={id} className="field-error" role="alert">
      <AlertCircle size={14} aria-hidden="true" />
      <span>{children}</span>
    </small>
  );
}

/**
 * Scrolls the first field with a problem into view and focuses its control, so a failed
 * Continue/Save is never silent (the message may otherwise sit below the fold).
 * Call after the errors have rendered (e.g. inside `requestAnimationFrame`).
 * @param root - The form or dialog to search; defaults to the whole document.
 */
export function focusFirstInvalid(root?: ParentNode | null) {
  const scope = root ?? document;
  const field = scope.querySelector<HTMLElement>(".has-error, [aria-invalid='true']");
  if (!field) return;
  const control = field.matches("input, select, textarea, button")
    ? field
    : field.querySelector<HTMLElement>(
        "[aria-invalid='true'], input:not([disabled]), select:not([disabled]), textarea:not([disabled]), button:not([disabled])",
      );
  field.scrollIntoView({ block: "center", behavior: "smooth" });
  control?.focus({ preventScroll: true });
}

