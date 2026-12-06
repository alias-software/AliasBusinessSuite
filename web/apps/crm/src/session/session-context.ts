import type { ApiClient, ApiError, MeResponse, Membership, Permission } from "@alias/api-client";
import { createContext, useContext } from "react";

export type SessionState =
  /** Asking the server whether a session cookie is valid (`GET /auth/me`). */
  | { readonly status: "checking" }
  /** The server could not be asked (offline, 5xx): nothing is known, the user can retry. */
  | { readonly status: "unreachable"; readonly error: ApiError }
  /** No session. `expired`: a request got 401 while signed in (ADR-0005 revocation, timeout). */
  | { readonly status: "signed-out"; readonly reason?: "expired" | "signed-out" }
  | { readonly status: "signed-in"; readonly me: MeResponse };

export interface SessionValue {
  readonly state: SessionState;
  readonly api: ApiClient;
  /** Signs in, then loads `/auth/me`. Rejects with an `ApiError` (shown by the sign-in form). */
  readonly signIn: (userName: string, password: string) => Promise<void>;
  /** Signs out on the server; on failure the session is kept and the error is rethrown. */
  readonly signOut: () => Promise<void>;
  /** Asks the server again (after `unreachable`). */
  readonly retry: () => void;
  /** Active company (kept in memory; remembered per user as a display preference). */
  readonly activeCompany: Membership | undefined;
  readonly selectCompany: (companyId: string) => void;
  /** Permission of the signed-in user in the active company (the server checks it again). */
  readonly can: (permission: Permission) => boolean;
}

export const SessionContext = createContext<SessionValue | undefined>(undefined);

export function useSession(): SessionValue {
  const value = useContext(SessionContext);
  if (!value) throw new Error("useSession must be used inside <SessionProvider>.");
  return value;
}
