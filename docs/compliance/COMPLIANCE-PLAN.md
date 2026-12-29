# Compliance documentation plan (D-12)

- Review window: Q1 2027, **target completion 31 January 2027**.
- Final validation: a qualified Moroccan legal professional (to be appointed by the product owner).
- Claude Code prepares the technical documentation below; it is engineering input, **not legal advice**.
- Gate: legal compliance (PP-08) is mandatory before processing real customer data or any commercial deployment. M1 uses synthetic data only.

## Deliverables (prepared in docs/compliance/)
| # | Document | Content | Target |
|---|---|---|---|
| C1 | Data inventory and flows | personal data categories per product (CRM first), sources (manual, ERP), storage, processors | Dec 2026 |
| C2 | Controller / processor roles | ALIAS as processor for cloud customers; as controller for its own customer data; on-prem responsibilities | Jan 2027 |
| C3 | Law 09-08 / CNDP obligations | declarations/authorisations, purpose, proportionality, security measures, breach handling | Jan 2027 |
| C4 | Data-subject rights | access, export, rectification, opposition, deletion/anonymisation — product features and procedures (incl. audit `changes`) | Jan 2027 |
| C5 | Retention policy | per data category incl. audit and backups (feeds PP-06) | Jan 2027 |
| C6 | Cross-border transfers & hosting | Morocco vs EU options, sub-processors (feeds D-07) | Jan 2027 |
| C7 | DPA template | customer data processing agreement draft for lawyer review | Jan 2027 |
| C8 | Third-party licences | licence inventory incl. transitive dependencies, redistribution rights, required notices | continuous |
| C9 | SBOM | CycloneDX SBOM per product build (generated in CI, e.g. Trivy `--format cyclonedx`) | from first CI build |
| C10 | Attribution | THIRD-PARTY-NOTICES generated per release | per release |
| C11 | Accounting validation file | questions and worked examples for the accountant: VAT codes, rates and dates, exemption wording, rounding, numbering, quote content (feeds PP-18) | Jan 2027 |

## Owner requirements of 2026-12-26 (D-42)
The owner supplied Moroccan accounting and data protection requirements. They are designed in [quotes](../design/crm/16-quotes.md) and [privacy and retention](../design/crm/20-privacy-and-retention.md).

- **Status:** approved as provisional defaults for development and synthetic data. They are not a legal or accounting certification. Development continues without waiting for the consultations; PP-06, PP-08, PP-18, PP-19 and PP-20 stay closed until validated.
- **References named by the owner:** Law 09-08, CNDP guidance, and the General Tax Code, particularly Articles 99, 145 and 211. Their official text has not been checked by us. No document may say what an article requires before the professional has confirmed it.

| Provisional default | Value | Confirmed by |
|---|---|---|
| Inactive prospects | 3 years after the last meaningful interaction | legal adviser (C5) |
| Rejected leads | 12 months | legal adviser (C5) |
| Active customer contacts | duration of the relationship | legal adviser (C5) |
| Former customer contacts | 3 years, unless longer retention is justified | legal adviser (C5) |
| Backups | 90 days | legal adviser (C5) |
| Accounting documents under mandatory retention | 10 years; never applied to other CRM personal data | accountant and legal adviser (C5) |
| VAT codes | TVA20, TVA10, EXO, HORS | accountant (C11) |
| Calculation and rounding | VAT rounded once per VAT code | accountant (C11) |
| Quote numbering | `DEV-2027-00001`, given at issue | accountant (C11) |

The detailed questions are in section 11 of both design files. They are the agenda for the two consultations. Ready to send, in French: [accountant](QUESTIONS-COMPTABLE.md) and [legal adviser](QUESTIONS-JURIDIQUE.md). **Do not commit the completed forms**: they hold personal data and professional advice. The owner keeps them; the repository records only the date and a neutral reference.

DEPENDENCIES.md is maintained continuously (direct dependencies by hand; transitive via the generated SBOM). Paid or restrictive dependencies require owner approval.
