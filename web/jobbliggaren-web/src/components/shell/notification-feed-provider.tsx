"use client";

import { createContext, useContext, useMemo, type ReactNode } from "react";
import { useNotificationFeed, type NotificationFeedApi } from "@/lib/hooks/use-notification-feed";

const NotificationFeedContext = createContext<NotificationFeedApi | null>(null);

/**
 * #2130 — owns the bell's one feed for the whole shell, so no second hook runs a second poll. Provided by `AppShell`,
 * which both `(app)` and `(admin)` render. A plain React context: no state library (AGENTS.md §4).
 */
export function NotificationFeedProvider({ children }: { children: ReactNode }) {
  const { state, refresh, increasedTo, pendingRead, markRead, pendingDismiss, dismiss, resetIncreaseBaseline } =
    useNotificationFeed();
  const value = useMemo<NotificationFeedApi>(
    () => ({ state, refresh, increasedTo, pendingRead, markRead, pendingDismiss, dismiss, resetIncreaseBaseline }),
    [state, refresh, increasedTo, pendingRead, markRead, pendingDismiss, dismiss, resetIncreaseBaseline],
  );
  return <NotificationFeedContext value={value}>{children}</NotificationFeedContext>;
}

/** The shell's feed. Only the bell reads it; it throws outside a provider so a missing one is never silent. */
export function useNotificationFeedContext(): NotificationFeedApi {
  const value = useContext(NotificationFeedContext);
  if (value === null) throw new Error("useNotificationFeedContext needs a NotificationFeedProvider (AppShell renders one).");
  return value;
}
