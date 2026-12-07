"use client";

// "use client": an effect hook that moves DOM focus — browser-only.

import { useEffect, useRef } from "react";

// design-reviewer Blocker 1, PR #2180 (#2172). `scope` is the view the key turns within: when it changes too, the
// visitor changed the view itself (a filter on /junior, #2297) and the control they used keeps the focus.
export function useFocusMainOnChange(key: string | number, scope = "") {
  const shown = useRef({ key, scope });

  useEffect(() => {
    const last = shown.current;
    if (last.key === key && last.scope === scope) return;
    shown.current = { key, scope };
    if (last.scope !== scope) return;
    document.getElementById("main")?.focus({ preventScroll: true });
  }, [key, scope]);
}
