import {
  Children,
  cloneElement,
  isValidElement,
  useId,
  type ReactElement,
  type ReactNode,
} from "react";
import { FieldError } from "./FieldError";

type FieldProps = {
  /** Visible label text. */
  label: string;
  /** Optional hint ("optional") shown after the label. */
  hint?: string;
  /** Marks the field "required" next to its label. */
  required?: boolean;
  /** Validation message shown under the control (and linked to it for screen readers). */
  error?: string;
  /** The control(s) being labeled. */
  children: ReactNode;
  /** Spans both columns inside `.form-grid`. */
  full?: boolean;
};

/**
 * Label + control wrapper; wrapping in `<label>` gives the control an accessible name.
 * With an `error`, the message is shown right under the control, announced (`role="alert"`)
 * and linked to the first control through `aria-describedby` / `aria-invalid`.
 */
export function Field({ label, hint, required, error, children, full }: FieldProps) {
  const errorId = useId();
  let linked = false;
  const content = error
    ? Children.map(children, (child) => {
        if (linked || !isValidElement(child)) return child;
        const tag = typeof child.type === "string" ? child.type : "";
        if (!["input", "select", "textarea"].includes(tag)) return child;
        linked = true;
        return cloneElement(child as ReactElement<Record<string, unknown>>, {
          "aria-invalid": true,
          "aria-describedby": errorId,
        });
      })
    : children;
  return (
    <label
      className={[full ? "field full-field" : "field", error ? "has-error" : ""].join(" ").trim()}
    >
      <span className="field-label">
        {label}
        {required && <em>required</em>}
        {!required && hint && <em>{hint}</em>}
      </span>
      {content}
      {error && <FieldError id={errorId}>{error}</FieldError>}
    </label>
  );
}
