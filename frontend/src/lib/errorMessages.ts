/**
 * The one place that turns API error codes into the words people see (BE-05).
 *
 * The API sends a stable `code` with every error plus an English `message`. Codes whose cause the
 * server explains in detail (`validation_error`) keep the server's message; the rest get wording
 * written here, so raw server text never reaches users and translations (e.g. Hindi) can be added
 * by keying this table by language.
 */
const MESSAGES: Record<string, string> = {
  network: "Can't reach Tended. Check your connection and try again.",
  signed_out: "You've been signed out. Please log in again.",
  forbidden: "You don't have access to this. Ask the patient's family admin to share it with you.",
  not_found: "We couldn't find that. It may have been removed. Refresh and try again.",
  invalid_request: "We couldn't process that. Check the details and try again.",
  rate_limited: "Too many attempts. Wait a minute and try again.",
  server_error: "Something went wrong on our side. Please try again in a moment.",
  unknown: "Something went wrong. Please try again.",
};

/** Codes whose server message is specific and user-facing (shown as sent). */
const SERVER_WORDED = new Set([
  "validation_error",
  "conflict",
  "invalid_login",
  "invalid_setup_code",
  "setup_required",
  "code_wrong",
  "code_expired",
  "code_ended",
  "too_many_codes",
  "email_unavailable",
  "google_invalid",
  "google_unavailable",
  "google_no_account",
  "google_password_needed",
  "google_other_account",
]);

/**
 * Maps an HTTP status to an error code when the server sent none.
 * @param status - HTTP status.
 */
export function codeForStatus(status: number): string {
  if (status === 401) return "signed_out";
  if (status === 403) return "forbidden";
  if (status === 404) return "not_found";
  if (status === 409) return "conflict";
  if (status === 429) return "rate_limited";
  if (status >= 500) return "server_error";
  if (status >= 400) return "validation_error";
  return "unknown";
}

/**
 * The message to show for an error.
 * @param code - Error code from the API (or `network`).
 * @param serverMessage - The API's English message, used for detailed validation errors.
 */
export function friendlyError(code: string, serverMessage: string): string {
  if (SERVER_WORDED.has(code) && serverMessage.trim()) return serverMessage;
  // 403/404 messages written by the API for a specific case are clearer than the generic ones.
  if (
    (code === "forbidden" || code === "not_found") &&
    serverMessage.trim() &&
    serverMessage.length < 140
  )
    return serverMessage;
  return MESSAGES[code] ?? MESSAGES.unknown;
}
