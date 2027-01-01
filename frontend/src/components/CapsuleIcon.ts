import { createLucideIcon } from "lucide-react";

/** A capsule with one half filled. Lucide's own outline pill reads as a chain link at small sizes. */
export const CapsuleIcon = createLucideIcon("Capsule", [
  [
    "path",
    { d: "m10.5 20.5 10-10a4.95 4.95 0 1 0-7-7l-10 10a4.95 4.95 0 1 0 7 7Z", key: "outline" },
  ],
  ["path", { d: "m15.5 15.5 5-5a4.95 4.95 0 1 0-7-7l-5 5Z", key: "half", fill: "currentColor" }],
]);
