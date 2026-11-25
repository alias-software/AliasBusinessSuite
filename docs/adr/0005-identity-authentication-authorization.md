# ADR-0005: Identity, authentication and authorization

- Status: **Accepted** (2026-11-25, product owner — Control Room D-01, with corrections incorporated below)
- Date: 2026-11-25
- Tags: **[M1]** implemented and tested in M1 · **[PP-xx]** pre-production gate (docs/REVIEW-GATES.md §7)

## Context
CORE.md: identity, RBAC, company scope; SSO federation out of scope until needed. SECURITY.md: framework password hashing, MFA for privileged accounts, secure session cookies, CSRF defences, rate limits, deny by default.

## Options considered
1. **ASP.NET Core Identity embedded in each product host, cookie session (same-origin SPA).** Framework hashing, lockout and TOTP built in; no tokens in JavaScript.
2. Central OIDC provider now (OpenIddict, Apache-2.0). Single sign-on, but extra infrastructure before the first product.
3. Duende IdentityServer — rejected (commercial licence).

## Decision
Option 1 for CRM V1, behind `Alias.Core.Identity` interfaces so a central OIDC provider can replace login later (expected when a customer runs two ALIAS products).

### Session
- **[M1]** SPA served by the product host (same origin). Cookie `HttpOnly`, `Secure`, `SameSite=Strict`; sliding 8 h, absolute 12 h.
- **[M1]** Antiforgery token required on all state-changing requests.
- **[M1] Session revocation.** The security stamp is validated on every request (validation interval 0, cached per request). Changing password, disabling the user, removing all memberships, or an admin "revoke sessions" action updates the stamp and invalidates every existing cookie on its next request. Logout invalidates server-side (stamp-based), not only by deleting the cookie.
- **[M1] Persistent Data Protection keys.** The ASP.NET Core Data Protection key ring (which protects auth and antiforgery cookies) is persisted in the product database (`core.data_protection_keys`) with a fixed application name, so restarts and multiple instances keep sessions valid.
- **[PP-03]** Key ring **encrypted at rest** before customer deployment (Windows DPAPI-NG / X.509 certificate on-prem, cloud KMS or certificate in cloud); key rotation and key backup/restore documented and tested.

### Authentication
- Password hashing: ASP.NET Core Identity default (PBKDF2, framework-managed). Minimum length 12.
- **[M1]** Lockout 5 failures → 15 min; login rate-limited per IP and per account.
- **[PP-02] MFA (TOTP) mandatory for tenant administrators and any role with administrative permissions before customer deployment.** Recovery codes; MFA reset only by another admin, audited.
- **[PP-07]** Breached/common-password check (dataset licence to be reviewed).

### Authorization
- Permission-based policies (`crm.accounts.read`, `crm.accounts.create`, `connect.sync.run`, `core.audit.read`, …). Roles are permission bundles per company membership.
- **[M1]** Fallback policy = authenticated **and** explicit permission; an endpoint without a policy fails an architecture test.
- **[M1] Permission revalidation.** Permissions and memberships are **not** trusted from the cookie. They are loaded from the database for the active company on each request (request-scoped cache; optional cross-request cache ≤ 30 s, invalidated on any membership/role change). Removing a role or membership takes effect on the user's next request.
- M1 roles (synthetic): `TenantAdmin`, `SalesManager` (read+create accounts, run sync), `SalesRep` (read+create accounts), `ReadOnly` (read accounts). `core.audit.read` is a separate permission.

## Consequences
- No JWTs in the browser; integration API clients get a separate token ADR later.
- Moving to central OIDC changes login, not authorization.

## Verification
- AT-M1-01, 02, 07, 09.
- **AT-M1-17** (new): password change / user disabled / membership removed / admin revoke → existing session rejected on next request; role removed → permission denied on next request without re-login.
- **AT-M1-21** (new): host restart keeps an existing session and antiforgery token valid (keys persisted).
- PP-02, PP-03 test suites before customer deployment.
