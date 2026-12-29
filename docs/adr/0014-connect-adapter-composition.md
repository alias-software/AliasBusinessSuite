# ADR-0014: Connect adapter naming, host composition and mock-adapter gating

- Status: **Accepted** 2026-12-08 by the product owner (D-30; includes the pre-production gate "no mock adapter assembly in production artefacts")
- Date: 2026-12-08
- Deciders: product owner (approval), architect agent (draft)
- Amends: ADR-0007 §"Contracts and adapters" ("Products reference only the abstractions and the runtime") and the ADR-0002 dependency rules. No other ADR changes.
- Triggered by: T06a handover §6 ("Host composition of the mock adapter"), T06a code review L-5, T06a security review F9. Needed by M1 T06b (`docs/milestones/M1-tasks/T06b-connect-endpoints.md`).

## Context
- ADR-0007 says adapters are separate assemblies and that "products reference only the abstractions and the runtime". T06a enforces this with the architecture rule `ProductsReferenceNoAdapter`, which applies to every project whose name starts with `Alias.Crm`, including the deployable host `Alias.Crm.Host`.
- Something must register an adapter so that the runtime can resolve it by the connection's adapter type. In M1 that is the mock adapter, which the §8 demo needs ("run mock sync twice"). Today the only deployable is `Alias.Crm.Host`, and the rule forbids it from referencing `Alias.Connect.Mock`.
- L-5: `IsAdapter` treats every `Alias.Connect.*` project other than Abstractions and Runtime as an adapter. A new non-adapter Connect project would be misclassified, and the rule does not fail closed on an unclassified project.
- F9: the mock adapter accepts a synthetic credential and serves fictitious data. It must never be active in a production deployment.
- Constraints: M1 has about 3 working days left. No new package. Each product stays independently deployable and licensable (ADR-0002). Real Sage adapters arrive from January 2027 (ADR-0007, D-05).

## Options considered
1. **The host is the composition root (chosen).** Product *modules* (`Alias.Crm`) never reference adapters. Product *hosts* may reference adapters, but only through each adapter's single registration entry point, and only from one composition file. The mock is gated at runtime by environment and configuration, and the host refuses to start if the mock is enabled anywhere else.
   - Pros: small, no new package, works with `--locked-mode` restore and the existing lock files. The same pattern carries over to real adapters.
   - Cons: the mock assembly is still inside the host's build output. A runtime gate (plus a start-up refusal) is weaker than excluding the assembly from the artefact. A pre-production gate closes this gap (below).
2. **Runtime plugin loading** (an `AssemblyLoadContext` loading adapters from a directory named in configuration). There is no compile-time reference at all.
   - Cons: loading code chosen by configuration needs signature verification and administrator-restricted directories, the same controls ADR-0013 requires for CLI plugins. Too large for M1. Kept as a candidate for on-prem adapter distribution (January job-runner/connector ADR).
3. **A separate demo host** that references the CRM host and the mock.
   - Cons: violates `NothingDependsOnHostsOrTests` unless the host's `Program` is first refactored into a library. It also duplicates the host configuration.
4. **Build-time exclusion** (a conditional `ProjectReference` on an MSBuild property, off in production builds).
   - Cons: two build flavours of one artefact. The lock files differ between flavours, so `dotnet restore --locked-mode` fails in one of them, and CI has to build and test both.

## Decision
Option 1, with these rules.

1. **Adapter naming.** Every adapter project is named `Alias.Connect.Adapters.<Name>`. `Alias.Connect.Mock` is renamed `Alias.Connect.Adapters.Mock`; later adapters follow the pattern (for example `Alias.Connect.Adapters.SageX3.Soap`). Non-adapter Connect projects form an explicit list: `Alias.Connect.Abstractions` and `Alias.Connect.Runtime`.
2. **Explicit project classes in the architecture tests (fail closed).** Every `src/` project must belong to exactly one class: Core, Connect (non-adapter), adapter, product module, product host, or tool. The product lists are explicit: modules `{Alias.Crm}` and hosts `{Alias.Crm.Host}`. A new project that is not classified fails the test.
3. **Dependency rules.**
   - Core, the Connect abstractions and runtime, and every product module never reference an adapter.
   - Only product hosts may reference adapters.
   - An adapter may reference only `Alias.Connect.Abstractions` and `Alias.Core.Domain`. Today the mock references only the abstractions.
   - Nothing references a host. This rule already exists.
4. **Single entry point per adapter.** An adapter's public surface is its `IErpAdapter` implementation (plus its assembly marker). The host registers it as `IErpAdapter` in DI. A registration extension method is allowed later, but only if the adapter already depends on the DI abstractions; M1 adds no package for it. The existing public-surface test (`MockAdapterPublicSurfaceIsItsEntryPointOnly`) is kept and extended to every adapter project.
5. **One composition file per host.** Adapter registration lives in one file of the host (for example `Alias.Crm.Host/Composition/ConnectAdapters.cs`). Reviewers check that no other host file uses adapter types; this is not machine-enforced in M1.
6. **Mock gating (F9).**
   - The host registers the mock adapter only when both conditions hold:
     - the host environment name is exactly `Development`, `Test` or `Demo`;
     - configuration `Connect:Adapters:Mock:Enabled` is `true`. The default is `false`.
   - In any other environment (including `Production`, `Staging` and unknown names), `Connect:Adapters:Mock:Enabled = true` makes the host **refuse to start**. This uses the same start-up check pattern as `AppConnectionSafetyCheck`: a clear message and a non-zero exit code.
   - A connection whose adapter type is not registered cannot sync. The run ends `failed` with a value-free summary, as in T06a.
   - Integration tests may register the mock with `ConfigureTestServices` from the test project. Test projects are outside the product rules.
7. **Pre-production gate (proposed, registered only with owner approval; number assigned after PP-16).** Production artefacts (the host image and the Windows service package) do not contain any `Alias.Connect.Adapters.Mock*` assembly. A CI artefact-content check proves this, in the style of the web `check-dist.mjs`. Deadline: before production deployment or real customer data. Options 2 or 4 can implement it later. Until then, rule 6 is the control.

## Consequences
- T06b renames the mock project. This touches the solution, the project references, the affected `packages.lock.json` files, the architecture tests' `ExpectedProjects` list, `InternalsVisibleTo` and namespaces. These are mechanical changes with no behaviour change.
- The demo (`deploy/` compose and runbook) runs the host with environment `Demo` and `Connect__Adapters__Mock__Enabled=true`.
- ADR-0007's sentence "Products reference only the abstractions and the runtime" becomes: "Product modules reference only the abstractions and the runtime; product hosts are composition roots and may reference adapters through their registration entry point (ADR-0014)."
- Real adapters (January) are registered the same way, subject to licensing (ADR-0010) and configuration. Distribution as signed plugins (option 2) is decided in the connector ADR.

## Verification
- Architecture tests:
  - every `src/` project is classified, and an unclassified project fails, with a synthetic negative case;
  - product modules and Core/Connect never reference an adapter;
  - only hosts reference adapters;
  - adapters depend only on Connect.Abstractions and Core.Domain;
  - each adapter's public surface is its entry point only.
- Host tests:
  - the mock is registered in `Development`, `Test` and `Demo` only when the flag is true;
  - it is never registered in `Production`;
  - `Production` (or an unknown environment) with the flag true → the start is refused, with the reason in the message and no secret.
- Pre-production gate (when registered): an artefact-content check on the published host.

## Open questions
Answered: the owner accepted this ADR and the gate on 2026-12-08 (D-30). The gate still has to be written in the register (proposed as PP-17). The original questions were:

- Owner: approve this ADR (it amends an accepted ADR-0007 sentence and the ADR-0002 rules).
- Owner: approve registering the artefact-exclusion pre-production gate (rule 7) in docs/REVIEW-GATES.md §7.
- If this ADR is not approved before T06b's host step, T06b still delivers the HTTP endpoints, tested with the mock registered from the test project. The live demo sync (§8) then waits for approval.
