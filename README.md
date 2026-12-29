# ALIAS Business Suite

ERP-independent business software, developed by ALIAS. French by default, with English and Arabic (right to left). Target launch: 30 June 2027.

**State:** milestone M1 (a first CRM slice) is built and in its final review. It runs on synthetic data only. It is not ready for production or real customer data.

M1 contains sign-in, company isolation, permissions, an audit trail, customer accounts, and an ERP sync with a mock adapter. The sync and the audit trail have no screen yet. No real ERP connector exists.

## Run the demo

You need Docker and Git. In PowerShell:

```powershell
.\deploy\demo.ps1 start
```

Then open `https://localhost:5443`. Stop it with `.\deploy\demo.ps1 stop`. Full steps, users and the Bash commands: [docs/runbooks/DEMO.md](docs/runbooks/DEMO.md).

## Develop

[docs/runbooks/DEV-SETUP.md](docs/runbooks/DEV-SETUP.md) gives the pinned tool versions, the run from source, the tests and the gates. Read [CLAUDE.md](CLAUDE.md) first.

## Where things are

| What | Where |
|---|---|
| Current status and next steps | [STATUS.md](STATUS.md) |
| Roadmap | [docs/ROADMAP.md](docs/ROADMAP.md) |
| Architecture and decisions | [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/adr/](docs/adr/README.md), [docs/decisions/](docs/decisions/) |
| Product specifications | [products/](products/) |
| CRM V1 design | [docs/design/crm/](docs/design/crm/00-overview.md) |
| Security and review gates | [docs/SECURITY.md](docs/SECURITY.md), [docs/REVIEW-GATES.md](docs/REVIEW-GATES.md) |
| Report a vulnerability | [SECURITY.md](SECURITY.md) |

## Licence

Proprietary, all rights reserved. Public visibility of this repository grants no licence. See [LICENSE](LICENSE).
