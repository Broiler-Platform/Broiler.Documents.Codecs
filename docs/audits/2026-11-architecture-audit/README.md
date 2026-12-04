# Broiler.Documents.Codecs — 2026-11 Architecture & Code Audit

This directory organizes all audit reports, consolidation roadmaps, validation records, subagent research reports, and task briefs generated during the Post-Feature-Complete Architecture & Code Audit of `Broiler.Documents.Codecs`.

## 1. Primary Audit, Roadmap & Consolidation Reports

| File | Phase | Status | Summary |
|---|---|---|---|
| [phase1-cross-codec-audit-and-roadmap.md](phase1-cross-codec-audit-and-roadmap.md) | Phase 1 | `Approved` / `Validated` | Cross-codec architecture analysis across all 271 codec runtime `.cs` files, guard-test constraints, prioritized consolidation roadmap, structured findings `P1-001`..`P1-026`, and initial Phase 3 defect log |
| [phase2-consolidation-report.md](phase2-consolidation-report.md) | Phase 2 | `Validated` | Incremental shared-code consolidation report (`P1-001`..`P1-016`), extracted `src/Shared/` modules, defects resolved during consolidation, and full Release verification (`5,254 / 5,254` passing tests) |
| [handover-verification.md](handover-verification.md) | Handover | `Complete` | Historical test evidence, current build and test results, outstanding findings, and proposed Phase 3 work units |
| [Build stabilization](handover-verification.md#6-phase-25-build-stabilization) | Phase 2.5 | `Builds and unit suites verified` | Both Release builds pass. The four Markdown image differences are classified, with changes pending approval. |
| [Comprehensive Codecs Audit](phase3a-codecs-audit.md) | Phase 3A | `Complete` | Seven verified work units, 284 runtime files, Release test evidence, and a prioritized remediation roadmap |
| [Controlled Remediation](phase3b-remediation-plan.md) | Phase 3B | `Complete` | [155 final dispositions](phase3b-remediation-ledger.md) and [Release verification](phase3b-remediation-plan.md#final-release-verification), including six documented corpus differences |

## 2. Phase 1 Codec-Family Research Reports (`subagent-reports/`)

| File | Scope | Files Audited |
|---|---|---:|
| [subagent-reports/docx-odt-report.md](subagent-reports/docx-odt-report.md) | `Broiler.Documents.Docx` & `Broiler.Documents.Odt` | 58 |
| [subagent-reports/pdf-subsystem-report.md](subagent-reports/pdf-subsystem-report.md) | `Broiler.Documents.Pdf`, `Pdf.Fonts`, & `Pdf.Images` | 76 |
| [subagent-reports/spreadsheets-report.md](subagent-reports/spreadsheets-report.md) | `Broiler.Documents.Xlsx`, `Ods`, `Xls`, & `Csv` (CSV + TSV) | 45 |
| [subagent-reports/rtf-html-markdown-cli-report.md](subagent-reports/rtf-html-markdown-cli-report.md) | `Broiler.Documents.Rtf`, `Html`, `Markdown`, & `Cli` | 72 |
| [subagent-reports/legacy-office-binary-report.md](subagent-reports/legacy-office-binary-report.md) | `Broiler.Documents.LegacyOffice`, `Doc`, & `Xls` | 25 |

## 3. Phase 1 Research Task Briefs (`prompts/`)

| File | Target Researcher Scope |
|---|----|
| [prompts/docx-odt-prompt.md](prompts/docx-odt-prompt.md) | DOCX & ODT Codec Researcher |
| [prompts/pdf-subsystem-prompt.md](prompts/pdf-subsystem-prompt.md) | PDF Subsystem Researcher |
| [prompts/spreadsheets-prompt.md](prompts/spreadsheets-prompt.md) | Spreadsheet Codecs Researcher |
| [prompts/rtf-html-markdown-cli-prompt.md](prompts/rtf-html-markdown-cli-prompt.md) | RTF, HTML, Markdown & CLI Researcher |
| [prompts/legacy-office-binary-prompt.md](prompts/legacy-office-binary-prompt.md) | LegacyOffice & Binary Researcher |

## 4. Core audit and integration validation

- **Phase 4 — Comprehensive Core Audit and Remediation** · Complete in the sibling Core repository. [Remediation ledger](../../../../Broiler.Documents/docs/audits/2026-11-architecture-audit/phase4b-remediation-ledger.md)
- **Phase 5 — Integration & Regression Validation** · Complete. The full release scope is **Not ready**. [Decision and open gates](../../../../Broiler.Documents/docs/audits/2026-11-architecture-audit/phase5-integration-validation.md#56-release-assessment)
- **Phase 6A — Independent NuGet libraries** · Package verification and the publication decision are in the sibling Core audit. [Package release report](../../../../Broiler.Documents/docs/audits/2026-11-architecture-audit/phase6a-nuget-release-hardening.md)
