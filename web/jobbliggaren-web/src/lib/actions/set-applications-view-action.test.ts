import { beforeEach, describe, expect, it, vi } from "vitest";
import { SESSION_COOKIE_NAME } from "@/lib/auth/cookie-names";
import { APPLICATIONS_VIEW_COOKIE, type ApplicationsView } from "@/lib/applications/view";

const jar = new Map<string, string>();
const set = vi.fn();

vi.mock("server-only", () => ({}));
vi.mock("@/lib/env", () => ({ env: { BACKEND_URL: "http://backend.test" } }));
vi.mock("next/headers", () => ({
  cookies: async () => ({
    get: (name: string) => (jar.has(name) ? { name, value: jar.get(name) } : undefined),
    set,
  }),
  headers: async () => new Headers(),
}));

import { setApplicationsViewAction } from "./set-applications-view-action";

beforeEach(() => {
  jar.clear();
  set.mockReset();
});

describe("setApplicationsViewAction", () => {
  it("saves the view for a signed-in user", async () => {
    jar.set(SESSION_COOKIE_NAME, "sess-1");

    await setApplicationsViewAction("tavla");

    expect(set).toHaveBeenCalledTimes(1);
    expect(set).toHaveBeenCalledWith(APPLICATIONS_VIEW_COOKIE, "tavla", expect.objectContaining({ httpOnly: true, path: "/" }));
  });

  // #2429: a cookie write makes Next render the page again, and without a session that render goes to the login page.
  it("writes no cookie once the session cookie is gone", async () => {
    await setApplicationsViewAction("tavla");

    expect(set).not.toHaveBeenCalled();
  });

  it("writes no cookie for a value that is not a view", async () => {
    jar.set(SESSION_COOKIE_NAME, "sess-1");

    await setApplicationsViewAction("kanban" as ApplicationsView);

    expect(set).not.toHaveBeenCalled();
  });
});
