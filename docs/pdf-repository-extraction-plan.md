# PDF repository extraction plan

**Proposed.** Repository creation, publishing ownership, and production cutover each require approval. This plan covers source, tests, documentation, and release infrastructure.

## 1. Target and scope

Create a standalone repository, proposed as `Broiler-Platform/Broiler.Documents.Codecs.Pdf`, with a matching `.slnx`. Keep the three existing package IDs, assembly names, namespaces, public APIs, and `net10.0` target. A repository move should require only a normal package version update for NuGet consumers.

| Existing package | Responsibility and dependencies |
|---|---|
| `Broiler.Documents.Pdf` | PDF import, export, and service contracts. Keep the direct Core and Model dependencies, including the existing Core friend-assembly access. |
| `Broiler.Documents.Pdf.Fonts` | Optional font-program adapter. Keep the local project reference to the base PDF codec and the package dependency on Graphics. |
| `Broiler.Documents.Pdf.Images` | Optional image filters and ICC color conversion. Keep the local project reference to the base PDF codec and the managed Media dependency. |

Preserve explicit service composition and the current behavior of all three packages. Keep `broilerdoc`, the cross-format corpus, and the Office conformance runner in Codecs. Keep application registration, PDF read and write policies, password handling, and deployment in the respective host repositories. Treat any API, document semantics, compatibility claim, or host capability change as a separate review.

The inventory was prepared from Codecs `cec66a46181ef54fa6c9e84c465fa9a6f3474ef3` and Core `5c5f2d3f1eb2a34e1c5f471b7b1e6dd06193c555`. Record the actual reviewed revisions at migration time. The current Codecs pins require Core `0.1.0-preview.39`. Confirm that all exact prerequisites are available from the release feed, including the Core build that contains the internal bounded reader and Windows-1252 helpers used by PDF. A separate local candidate feed can unblock rehearsals while the public prerequisites are being released.

## 2. Source and documentation inventory

| Path or asset | Disposition |
|---|---|
| `src/Broiler.Documents.Pdf/`, `src/Broiler.Documents.Pdf.Fonts/`, `src/Broiler.Documents.Pdf.Images/` | Move all tracked production sources and project files with their relative paths. Compare the imported trees with the selected source revision. |
| `src/tests/Broiler.Documents.Pdf.Tests/`, `src/tests/Broiler.Documents.Pdf.Fonts.Tests/`, `src/tests/Broiler.Documents.Pdf.Images.Tests/` | Move all three suites, fixtures, and fuzz targets. Keep the base suite free of provider project references so its absent-provider checks remain meaningful. |
| PDF guard files under `src/tests/Broiler.Documents.Codecs.Tests/` | Move PDF-owned assertions and keep consumer assertions with their consumers, as mapped in section 4. Carry across the necessary repository discovery helper from `src/tests/Shared/RepositoryFiles.cs` and adapt it to the new solution name. |
| `tests/pdf/` | Move the writer conformance checklist, performance baseline, tool manifest, and their schemas. Preserve the recorded thresholds, approval states, and evidence references. |
| `docs/notes/pdf/` | Move all four files, including the feature matrix, extension points, and construct inventory. Keep PDF documentation as the canonical source for diagnostics and supported claims. |
| `docs/ip/pdf.md`, `docs/ip/pdf-approved-sources.md`, and `docs/ip/pdf-corpus-manifest*.json` | Move the complete PDF rights, source, and fixture records. Carry the cited PDF review briefs from `docs/ip/briefs/` where PDF owns them. Link to the canonical record for shared decisions. Preserve reviewer names, dates, source IDs, and pending approvals. |
| `docs/adr/0007` through `0012` and `0015` | Move or carry over the PDF-specific ADRs without renumbering. Keep cross-format ADRs, including `0013`, in their current repository and link to them. Update the ADR index in both places. |
| [PDF section of the roadmap](roadmap.md#pdf), documentation index, and README | Move PDF-owned roadmap items and delivery gate definitions. Link from Codecs to their new home. Keep the CLI, cross-format conformance, and shared layout material with its current owner and repair cross-repository links. |
| `docs/audits/`, historical release notes, and Office issue notes | Preserve their historical versions and dispositions in Codecs. Link from the new PDF docs to the relevant audit evidence at the pinned revision. For current PDF obligations, link to the new owner from active documentation. |
| `LICENSE`, packaging metadata, Git attributes, and Git ignores | Carry the current Apache-2.0 license, copyright and provenance terms, deterministic build settings, and relevant ignores. Preserve applicable notices and record the actual dependency and tool inventory for the new repository. |

Create a source manifest with the old and new paths, source commit, blob or SHA-256, and any intentional edit. Seed the new repository from the reviewed path list. Preserve traceability to the original Git history through the manifest and pinned links. A filtered history import is optional and should be reviewed for unrelated files, fixtures, rights, and provenance before use. Preserve existing issue and PR links by linking to their original records. Store test artifacts in CI with the usual retention policy.

## 3. Work units and acceptance gates

| Stage | Change | Exit evidence |
|---|---|---|
| A. Baseline | Freeze reviewed revisions and inventory files, published package versions, dependency closure, public API, tools, fixture links, downstream consumers, and publish permissions. Build and test the current layout from source on Windows and Linux. | Per-suite test counts and skips, strict corpus outcomes, package/API baselines, dependency graph, and exact source revisions. |
| B. Import | Create the draft PDF solution with the three runtime and three existing test projects. Bring over the moved documentation, controls, and build infrastructure. Update repository paths, links, and ownership. | Clean standalone checkout restores and builds without a sibling Codecs checkout. Imported runtime sources match the selected source baseline except for reviewed project or metadata edits. |
| C. Preserve checks | Port the library guards and fixture references. Implement CI and pack the three candidate libraries into an isolated feed. Prepare Codecs and any host validation branches against the candidate packages. | All PDF suites and guards execute on both platforms. Package-only consumers run successfully. Codecs unit, corpus, and conformance checks preserve existing outcomes and known limitations. |
| D. Cut over | Assign one publisher to each PDF package ID, release the approved candidate set, switch the CLI to the published package references, and remove the migrated paths from the old active solution. | Clean registry-only restores succeed. PDF packaging produces the three PDF libraries. Codecs packaging produces the remaining eleven libraries. Neither repository's publisher can publish the other repository's package IDs. |
| E. Close | Update ownership links and downstream handoff notes. Run the defined smoke checks again against packages downloaded from the registry. | Release manifest, per-suite TRX, corpus results, consumer evidence, new URLs and exact revisions, with a tested rollback pin. |

Review stages B and C as separate patches. Prepare paired changes for the new PDF repository and Codecs before approving stage D. Keep the old implementation available through the first successful candidate rehearsal.

## 4. Tests, guard ownership, and the CLI seam

| Current test or behavior | Owner after extraction and implementation work |
|---|---|
| PDF syntax, structure, security, decryption, resource limits, read/write, and regression tests | New PDF repository. Preserve suite and fixture coverage, the existing short fuzz tests, and named skips. |
| Optional-provider tests | New PDF repository. Keep the Fonts and Images suites separate. Check package compositions with the base alone, each provider independently, and both together. |
| `PdfClaimGuardTests`, `PdfTestControlGuardTests`, `PdfWriterConformanceGuardTests`, `PdfFontProvisioningTests` | New PDF repository. Retarget document and source paths. Maintain diagnostic and register coverage, approved-tool checks, checklist evidence, and the rule against relying on fonts installed on the host. |
| `PdfPhaseZeroGuardTests` | Move the rights, corpus, and PDF repository structure checks. Keep the external CLI process check in Codecs. Preserve the checks for PDF-specific types and dependencies in shared Core code and packages. Run the package form from the repository that can actually resolve the selected Core assemblies, and cover source ownership in Core or a pinned integration job. |
| `PdfDeliveryGuardTests` and `PdfGuardRoots` | Move packability, dependency-boundary, and PDF corpus provenance checks. Continue screening Codecs for committed PDF fixtures. Assign the CLI composition checks to Codecs and Writer head checks to Writer or a pinned integration checkout. The aggregate-discovery checks can skip in a standalone checkout today. Document where each assertion actually executes after the move before retiring its old copy. |
| `CliArchitectureTests` | Convert the project-reference assertions to package-reference assertions for **only** the PDF base and Images package. Keep the current read-only behavior assertion, ICC reader composition, and checks for absent font and image-filter services. Retain the package allowlist and CLI packability checks. |
| `PdfPasswordTests` in CLI tests | Break the current compile link to `src/tests/Broiler.Documents.Pdf.Tests/PdfTestEncryption.cs` before deleting the old PDF test tree. Keep a small test-only generator in Codecs for the existing deterministic CLI case, with attribution to the reviewed Broiler source. Verify the fixture bytes or digest at the seam and retain missing/wrong password, diagnostics, and output-redaction assertions. The PDF suite keeps its full generator. Keep generated PDF bytes in test workspaces. |
| CLI layout tests, corpus, and Office conformance | Keep with Codecs. Run against a CLI restored from the packed PDF candidates. Preserve the full baselines, including PDF input and rendering cases. Keep Office reference generation, transfer, resave, and reference archives with that integration suite. |

Record per-suite expected coverage from the fresh baseline and reconcile changes by test identity. Prove that PDF-owned guards execute in the new repository and that integration guards execute at their assigned host. Use a fresh results directory and a per-project non-empty check. Recalibrate the Codecs and PDF count floors against their selected suites.

## 5. Build, CI, and publish

### New PDF repository

- Carry the relevant parts of `Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`, `global.json`, `NuGet.config`, and the vendored `eng/Broiler.Packaging.props`. Keep Microsoft.Testing.Platform and xUnit and align the SDK selection in local builds and CI. Retain `System.Security.Cryptography.Pkcs` only in the test closure where it is currently referenced.
- Adapt `eng/run-tests.ps1`, `eng/pack.ps1`, `eng/verify-feed.ps1`, `eng/select-restore-feed.mjs`, and `eng/resolve-preview-version.mjs`, together with the existing script tests and feed template. Update the solution path, repository URL, tags, and results checks. Declare an exact three-ID package allowlist and check it before both artifact upload and push.
- Add pull request and main-branch CI for Windows and Linux. Restore against the public dependency feed, build Release, run the three test projects and migrated guards with timeouts, validate documentation links, and upload TRX and logs. A separate candidate job may use isolated, source-mapped local artifacts with pinned hashes. Keep the official restore gate public-feed-only.
- Move `.github/workflows/nightly-fuzz.yml`. Preserve the existing scheduled and manual entry points, timeout, seed reporting, and bounded campaigns. Run a short manual job and verify the target actually runs and emits replay information. Keep long fuzz runs advisory under the current policy.
- Build and pack deterministic candidates from one immutable commit. Validate package IDs and dependencies, XML docs, assembly identity, license metadata, repository URL and commit, SourceLink, contents, and `.snupkg` files. Inspect the base dependency closure for optional providers, DOM, UI, and other host dependencies. Compare public APIs against the selected published baselines. Record SHA-256 hashes for each package and symbol archive.
- Verify independent managed consumers restore the exact archives and exercise reading, writing, optional composition, and selected failure and permission behaviors. Repeat the library smoke on Windows and Linux with trimming and NativeAOT where supported. Require publish **and** execution for an AOT pass. Keep original and candidate evidence separate. Run approved performance scenarios under comparable conditions and preserve existing expectations for unverified scenarios. A registry restore alone proves package availability and dependency resolution.
- Stage a publish workflow that reuses the validated artifacts and verifies their manifest before pushing. For the first release, require explicit workflow dispatch and an approved environment. Resolve the next unused preview suffix across **all three** package IDs at release time. Consumer pins are clues to version history. Check actual registry versions before choosing a suffix. Verify package ownership and publication credentials, scoped to these IDs, before enabling the publisher. Validate symbol availability and package metadata on the destination feed after publication.

After the scripts have been adapted, the standalone repository should support this validation sequence from a clean checkout. Set `$CandidateVersion` to the full reviewed preview version before packing.

```powershell
dotnet restore Broiler.Documents.Codecs.Pdf.slnx --configfile NuGet.config
dotnet build Broiler.Documents.Codecs.Pdf.slnx -c Release --no-restore
./eng/run-tests.ps1 -Configuration Release
./eng/pack.ps1 -Version $CandidateVersion -NoRestore
./eng/verify-feed.ps1
./eng/verify-feed.ps1 -Only Broiler.Documents.Pdf
./eng/verify-feed.ps1 -Only Broiler.Documents.Pdf.Fonts
./eng/verify-feed.ps1 -Only Broiler.Documents.Pdf.Images
```

Feed verification above checks restore. Follow it with the managed, trimmed, and native execution jobs against those same archives.

### Remaining Codecs and aggregate CI

- Replace the CLI's direct PDF project references with central package pins for `Broiler.Documents.Pdf` and `Broiler.Documents.Pdf.Images` at the validated version. Check the resolved DLL hashes in the CLI runtime output as part of the candidate integration run.
- Keep Codecs CI running the CLI, corpus, and Office integration. Keep `office-conformance.yml`, `office-reference-data.yml`, and `office-resave.yml` and their scripts and baselines there. Remove PDF unit and fuzz jobs from Codecs once their new jobs have produced evidence. Teach the old pack and publish steps to reject the three migrated IDs and expect eleven library packages.
- Review the aggregate `Broiler/.github/workflows/documents-pdf.yml`. Its current job initializes and builds **Core only**. Correct its scope and naming. If aggregate integration needs a PDF check, point it at released PDF packages or the pinned candidate artifact integration job. Add a PDF source submodule only if aggregate source builds actually need it, with explicit gitlink and path triggers in that case.
- Keep existing external-tool approvals with their workload. The standalone `tests/pdf/tools/manifest.json` currently lists no approved tools. Existing Office workflow tooling belongs to that workflow's provenance and scope. Adding a PDF oracle to standalone CI needs the corresponding recorded review and a pinned tool. Keep the rights-aware corpus manifest and import rules in force.

## 6. Downstream validation and cutover

The current checkout identifies consumers in Codecs, Writer, Launcher, Plate, Browser, and Cells. Re-run the package and project reference scan at the selected revisions to catch new consumers. Keep existing consumers on their current versions until their owners opt into a tested upgrade.

| Consumer | Candidate check |
|---|---|
| **Codecs CLI and integration** | Restore exact PDF and Images artifacts, build and run the CLI tests, run the strict corpus, and compare case-level outcomes and roundtrips. Run the relevant already-approved Office conformance checks and preserve unrelated failures, skips, and seed/reference revisions. |
| **Writer** | Use its candidate package check and relevant desktop and WebAssembly smoke suites. Verify existing package composition, password flows, and enabled capabilities against actual checked-out host code. |
| **Launcher, Plate, Browser, and Cells** | Check each current package mix. Exercise applicable Linux, Windows, or WebAssembly paths and preserve their current PDF behaviors. Include Plate's print permission checks and the Cells PDF path. Report which hosts and targets actually ran. |

1. **Rehearse.** Pack the new repository revision with its selected Core revision and run the downstream branches against exact candidate artifacts. Compare API, behavior, fixture, test, and package closure evidence against the baseline. Record the last known-good compatible package set and prove it restores in the affected consuming solutions.
2. **Fence publication.** Freeze release activity for the three PDF package IDs in the old repository and review the new publisher's exact scope. Keep the existing Codecs source build usable until the new PDF package set is available. The new publisher owns these IDs after the handover.
3. **Publish only after approval.** Release the validated base package and the two matching providers. Await availability of all three exact versions and verify their hashes and contents before landing consumer pins. Preserve previously published versions and tags.
4. **Land the prepared Codecs change.** Switch CLI references and related guards, remove migrated projects and paths, wire the canonical documentation links, and confirm the old publisher excludes the PDF IDs. Verify the new PDF and remaining Codecs solutions restore independently from the public feed. Land host pin changes after their owners' validation.
5. **Observe and roll back if needed.** Before public publication, drop the candidate or postpone the Codecs cutover and keep the old source build as the operating setup. After publication, revert affected consumers to the recorded compatible package set if a regression appears. If publication is partial, keep downstream pins at the known-good set and resolve the incomplete candidate under the new publisher. Use a new preview version for revised bytes. Keep CI artifacts, commit references, and the record of who owns publication.

## 7. Completion checklist

- [ ] Reviewed source manifest accounts for every library, test, document, rights record, schema, and workflow in scope.
- [ ] PDF builds and tests independently on Windows and Linux. Source and package guards execute in their assigned repositories.
- [ ] All three package IDs and assembly identities are preserved, with package hashes, symbol archives, and verified runtime dependency closure.
- [ ] Managed, trimmed, and NativeAOT consumer results identify the actual artifacts and executed targets. Any verification gaps are recorded with an owner.
- [ ] Codecs corpus and relevant interoperability checks retain their reviewed baselines. Test count changes, skips, and per-case differences are reconciled.
- [ ] Publication ownership, version selection, candidate artifacts, and the rollback pin are reviewed before public release.
- [ ] Remaining Codecs packages, application capabilities, support claims, and licensing decisions have their existing scope. Links resolve from both repositories.

## Current source references

- [Codecs solution](../Broiler.Documents.Codecs.slnx) and [package inventory](../README.md#packages)
- [CLI project](../src/Broiler.Documents.Cli/Broiler.Documents.Cli.csproj), [CLI test project](../src/tests/Broiler.Documents.Cli.Tests/Broiler.Documents.Cli.Tests.csproj), and [CLI composition guards](../src/tests/Broiler.Documents.Cli.Tests/CliArchitectureTests.cs)
- [PDF delivery guards](../src/tests/Broiler.Documents.Codecs.Tests/PdfDeliveryGuardTests.cs), [PDF phase-zero guards](../src/tests/Broiler.Documents.Codecs.Tests/PdfPhaseZeroGuardTests.cs), and [repository discovery](../src/tests/Shared/RepositoryFiles.cs)
- [CI](../.github/workflows/ci.yml), [nightly fuzzing](../.github/workflows/nightly-fuzz.yml), [publishing](../.github/workflows/publish.yml), and [feed verification](../eng/verify-feed.ps1)
- [PDF notes](notes/pdf/README.md), [PDF roadmap and delivery gates](roadmap.md#pdf), [rights register](ip/pdf.md), and [approved sources](ip/pdf-approved-sources.md)
