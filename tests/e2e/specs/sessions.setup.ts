import { emailOf, password } from "../support/crm.ts";
import { test as setup, expect } from "@playwright/test";

// The host accepts 20 sign-ins per minute from one address. A full run uses 18 in total, on a new host: these 4, 9 main
// paths in Chromium and one each in Firefox and WebKit, 2 keyboard paths and 1 refused sign-in. A test that needs no
// sign-in uses a session.
for (const user of ["multi.company", "read.only", "oasis.rep", "e2e-empty"]) {
  setup(`session of ${user}`, async ({ request }) => {
    const response = await request.post("/api/v1/auth/login", {
      data: { userName: emailOf(user), password: password() },
    });
    expect(response.status()).toBe(204);
    await request.storageState({ path: `.auth/${user}.json` });
  });
}
