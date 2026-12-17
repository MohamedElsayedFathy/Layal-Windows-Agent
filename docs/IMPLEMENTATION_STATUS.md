# Layal implementation status register

## Current verification snapshot — 17 December 2026

**Verified main SHA:** `8fc5e9ff497db4ed165de93c19b7ff5fe79b232a`.  
**Source version label:** 0.5.8 (internal metadata; not a signed public release).  
**Speech reference:** 2.6.1 (452 lexical entries, 52 topics, 98 grammar rules, 150 dialogue patterns, 63 verb paradigms).  
**Windows build:** GitHub Actions run [49776557522](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49776557522) — success, 0 warnings, 0 errors; 1,183 C# tests passed, 0 failed, 1 skipped.  
**Security:** Gitleaks and NuGet audit run [49776557780](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49776557780) — success; CodeQL run [49776557499](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49776557499) — success.  
**Release decision:** NO-GO for public/commercial distribution. The four manual Windows gates remain pending; project licensing, asset rights, and trusted Authenticode signing are not closed.

The 39-row requirement register's detailed classification is still a 13 December snapshot against SHA `224c30e913f8d88c546f69ea55425c5c9f886583`. It is historical evidence, not a fresh 17 December classification. The current source has changed since then, including speech reference 2.6.1 and later command-routing changes. Re-run the requirement-by-requirement traceability review before changing any requirement to complete.

See `docs/PROJECT_AUDIT_2026-12-17_AR.md` for the audit findings and parallel workstream branches. Preserve older dated snapshots as history; do not rewrite their historical baseline claims.

---

## Current source audit — 13 December 2026

**Authoritative source-code baseline:** `main` at `224c30e913f8d88c546f69ea55425c5c9f886583` (includes the speech-recording signal audit tool #483; last application C# source commit remains `151532a23c6f2df316ecae9cee18f653cef8c561`).  
**Current source version label:** 0.5.8 (internal source metadata; not a signed public release).  
**Current release decision:** internal development / public release NO-GO.  
**Current detailed roadmap:** `docs/MASTER_ROADMAP_EXECUTION_AR.md` (13 December 2026 addendum).  
**Requirement-level status:** `docs/REQUIREMENT_TRACEABILITY.csv`; the `status_snapshot_2026_12_08` column preserves the historical snapshot, and new columns `status_snapshot_2026_12_13` / `evidence_snapshot_2026_12_13` record the current 39-requirement review against this exact main SHA. The new snapshot classifies 13 as source-present/manual acceptance pending, 25 as partial, 1 as not implemented, and 0 as fully complete with all evidence.

### Confirmed changes after the 10 December source baseline

- PR #477: linguistic reference 2.6.0 — 452 lexical entries, 52 topics, 98 grammar rules, 150 dialogue patterns, and 63 verb paradigms. This is reference coverage, not speech accuracy evidence.
- PR #478 and #479: voice transcripts for supported commands are routed into the bounded native task executor; supported reading/creating/build/test/open-app commands require explicit targets and retain approvals. This is not unrestricted command understanding.
- PR #482: 200 balanced recording prompts, 50 per ar-EG, ar-MSA, en, and mixed locale. They remain unrecorded pending consented volunteers.
- PR #483: local WAV signal/corpus audit tool. It audits existing authorized recordings; it does not record speech, grant consent, transcribe audio, or calculate WER/CER.

### Current automated evidence on main (13 December 2026)

- Windows build run [49092934417](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49092934417): success; Release build reported 0 warnings and 0 errors; installer lifecycle completed.
- C# tests: 1,178 passed, 0 failed, 1 skipped out of 1,179; the separate live Ollama Registry test passed 1/1.
- Security and supply-chain run [49092934477](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49092934477): full-history secret scan and NuGet advisory/license audit succeeded.
- CodeQL run [49092934429](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49092934429): success.
- The CI display runner still detects one monitor; it does not certify mixed-DPI multi-monitor use or Narrator/NVDA/High Contrast acceptance on the owner’s desktop.

### Additional confirmed merges since the 6 December audit

- PR #460: localized UI Automation names for main-window controls; screen-reader and High Contrast acceptance remain manual.
- PR #461: read-only Git branch inventory tooling.
- PR #462: structural linguistic-reference coverage audit; not an audio-quality or semantic-understanding benchmark.
- PR #463: roadmap and README reconciliation.
- PR #464: optional classic WebRTC VAD adapter; no claim of a production neural VAD.
- PR #465: experimental normalized-LMS echo canceller; not an accepted production AEC.
- PR #466: opt-in local vector embedding index.
- PR #467: separately opted-in local semantic chat retrieval.
- PR #468: bounded native planner intake extended to twelve explicit command nodes.
- PR #469: explicit camera frame-analysis consent boundaries.
- PR #470: bounded file replacement and fact-check evidence commands.

Earlier capabilities listed in the 6 December audit remain present subject to their documented limits. Do not infer broader capability from the existence of a service or command.

### Historical automated evidence on the 10 December 2026 source baseline

- Windows build workflow: [run 48536245607 (#3051)](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/48536245607) — success on `864236c6d51f7877d89048b2a7049b5cecee26e4`; build reported 0 warnings and 0 errors.
- Security and supply-chain workflow: [run 48536245343 (#2740)](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/48536245343) — full-history exposed-secret scan and NuGet advisory/license inventory succeeded.
- CodeQL: [run 48536245458 (#147)](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/48536245458) — success on the same main head.
- C# test suite: 1,168 passed, 0 failed, 1 skipped; the separate live Ollama Registry test passed 1/1.
- Keyboard navigation acceptance: 32/32 automated cases passed.
- Native click-through, drag, GLB preview, and installer lifecycle jobs succeeded. The CI display/DPI runner detected only one monitor; mixed-DPI two-monitor behavior remains uncertified.
- The earlier maintenance baseline had 9 warning occurrences (nullable-flow and MSTEST0044). PRs #471, #472, and #473 resolved those warning sources. On the `main` source-code baseline `864236c6d51f7877d89048b2a7049b5cecee26e4`, Windows build #3051 reports **0 Warning(s) / 0 Error(s)**; the C# suite reports **1,168 passed, 0 failed, 1 skipped**, the separate live Ollama Registry test passes **1/1**, and keyboard acceptance passes **32/32**. The single-monitor CI runner still cannot certify mixed-DPI multi-monitor behavior, and manual accessibility/visual acceptance remains pending.

### Remaining product and release gates

- **Speech:** measured, human-reviewed WAV evidence for Egyptian Arabic, MSA, English, and mixed speech (WER/CER/RTF and listening/MOS) remains incomplete. VAD/AEC additions do not prove field speech quality or full-duplex acceptance.
- **Vision/camera:** owned-camera, codec, playback/export, and semantic-quality acceptance remain incomplete. OpenCV geometric regions are not object/person recognition or general video understanding.
- **Planning/understanding:** 12 explicit native command nodes are bounded command intake, not unrestricted natural-language planning. General reasoning, postconditions, and broader intent coverage remain incomplete.
- **Tools/MCP/Sandbox/storage:** real authorized app/site/API/MCP/Sandbox integration tests and user-profile backup/restore remain required.
- **Accessibility and Windows:** physical-device Narrator/NVDA, High Contrast, RTL/LTR visual checks, and mixed-DPI transitions remain pending.
- **Performance:** repeat captures on low/mid/high physical hardware remain pending.
- **Legal/release:** project-wide license is undeclared; all 16 asset rights-review records remain pending; three older assets still lack verified source/redistribution permission; trusted Authenticode signing is not configured/verified. NuGet CI is not legal clearance.

## Historical source audit — 6 December 2026 (superseded by the 10 December addendum)

**Authoritative main baseline:** 096df227e027b079b9f62e8c874847e8ea5f2167  
**Current source version label:** 0.5.8 (internal source metadata; not a signed public release).  
**Current release decision:** internal development / public release NO-GO.  
**Current detailed audit:** docs/IMPLEMENTATION_AUDIT_2026-12-06_AR.md.  
**Requirement-level status:** docs/REQUIREMENT_TRACEABILITY.csv.

### Confirmed recent merges on current main

- PR #342: current-user DPAPI protection for local diagnostic records and legacy-log migration path. Migration of old/rotated logs on a real Windows profile remains a manual acceptance gate.
- PR #343: explicitly consented local silent camera recording, per-clip and total-storage limits, and manual folder export/delete. Real camera/codec/playback acceptance remains open.
- PR #344: multilingual text reference 2.5.0 (434 entries, 50 topics, 95 grammar rules, 147 dialogue patterns, 60 verb paradigms); no audio benchmark is implied.
- PR #345: privacy-scoped Windows field performance capture for the selected Layal.exe process, producing local CSV/JSON. Low/mid/high physical device captures remain open.
- PR #346: consented model-free OpenCV visual-signal analysis; geometric contrast regions are not object/person recognition.
- PR #347: energy-based speech endpointing in explicitly consented continuous half-duplex voice sessions; not neural VAD, AEC, or full-duplex.
- PR #349: Arabic/English clarification for unknown goals and partially understood command sequences, preserving fail-closed behavior without adding executable intents or permissions. Merge commit: `096df227e027b079b9f62e8c874847e8ea5f2167`.

Earlier merged capabilities remain in source: Ctrl+8 static validation (#293), native tool wiring (#296), DPAPI SQLite (#297), local multimodal image analysis (#298), loopback MCP (#299), redacted diagnostics (#300), bounded lexical retrieval (#306), human-reviewed self-evaluation (#307), capability policy (#308), adaptive camera cadence (#309), Sandbox skills (#312), workspace snapshot UI (#313), bounded local plan proposals (#314), unknown/partial-goal clarification (#349), manual voice interruption (#315), and continuous consented half-duplex voice sessions (#326).

### Remaining product gates

- **Speech:** consented real WAV set with human-approved transcripts and measured WER/CER/RTF; listening review and MOS for Egyptian Arabic, MSA, English, and mixed speech. Current endpointing is energy-threshold only.
- **Vision/camera:** owned/authorized camera and codec acceptance; real playback/export; human review of local visual signals. The OpenCV analyzer is geometric, not semantic.
- **Understanding/planning:** general adaptive multi-step planning, unknown intents, dependency handling, replanning, and independent postcondition verification remain incomplete.
- **Tools/MCP/Sandbox/storage:** live tests with explicitly authorized Windows apps, websites, API endpoints, MCP servers, Sandbox isolation, and user-profile backup/restore.
- **Accessibility:** Ctrl+8 is covered by source validation and keyboard CI. Main-window screen-reader, High Contrast, RTL/LTR, and 100/150/200% manual matrix remains NOT TESTED. Historical USER-ACCEPTED Phase B is limited to Complete Setup.
- **Performance:** at least three repeat captures for comparable scenarios on low/mid/high Windows hardware. The collector does not measure per-process GPU/VRAM, temperatures, response latency, or speech metrics.
- **Legal/release:** project license not selected; asset rights review remains PENDING (16 asset rows: 13 with technical provenance evidence still requiring rights review, 3 with source/rights unverified); Authenticode signing with a real trusted certificate is not complete. NuGet audit is not legal clearance.

### CI evidence policy

PRs #342–#347 and #349 passed the required build, PowerShell acceptance, exposed-secret scan, and NuGet audit on their final heads before merge. This is automated evidence only and does not close any manual, hardware, or legal gate.

## Historical implementation record

The sections below preserve earlier milestone history and are not the authoritative status snapshot for 6 December 2026. Use the current audit and requirement traceability file when older milestone text conflicts.

## A/B/C final hardening — 19 November 2026

**Implementation status: MERGED into `main` by PR [#207](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/207) on 19 November 2026.** Merge commit: `ae7b94e513fd355afd4d8430b4ca1c903754e665`. The reviewed PR head `6a35fb15ffe20f1645a764315c24499be9d90c95` passed Windows Build/installer, PowerShell acceptance, Security/Supply-chain, and live Qwen lifecycle workflows. Post-merge Security and Windows Build both passed on the merge commit: Security run 44505850946 and Windows Build/installer run 44505851078.

- Persisted resource readiness carries the current catalog-definition identity. For the chat model, that identity also includes the selected Qwen tag; stale or legacy Ready entries return to Pending and cannot bypass startup readiness, storage planning, or model download reservation.
- Complete Setup renders an independent live status/progress row for every catalog resource. Real byte counts, speed, ETA, and current step are attached to the owning resource. Unknown-size pip/CUDA/install stages remain indeterminate rather than showing invented percentages.
- Qwen3.5 selection now supports the allow-listed `0.8b`, `2b`, `4b`, and `9b` tags. It uses measured available system RAM and, when available, the largest single NVIDIA adapter's measured free VRAM. It never combines memory across separate GPUs or infers free VRAM from an adapter name. The selected tag drives storage planning, Ollama pull, Registry manifest URI, local digest pin, health check, update/rollback, and recovery journal.
- A family-wide recovery journal supports interrupted-update recovery across tag changes, including the legacy 2B journal filename. The hardware budget is re-measured when the user starts setup; full setup is blocked when safe RAM capacity cannot be measured or does not satisfy the smallest variant's budget.
- Regression tests cover variant allow-listing, RAM/VRAM selection boundaries, per-variant readiness identity, selected-tag Registry resolution, storage accounting, and stale Ready invalidation.



**PR #207 acceptance evidence (reviewed head):**
- [Windows build, 832+ .NET tests, native desktop tests, installer lifecycle, source package, installer/portable ZIP, SBOM and SHA-256 — run 44504262880](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44504262880): PASS.
- [Full Windows PowerShell acceptance — run 44504262948](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44504262948): PASS.
- [Security, NuGet advisory/license audit and full-history Gitleaks — run 44504263055](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44504263055): PASS.
- [Live Qwen lifecycle on isolated Windows Ollama — run 44504263151](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44504263151): PASS. This exercised the existing 2B baseline and isolated model store; it is not a performance benchmark for every variant.
- [Post-merge Security/Supply-chain — run 44505850946](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44505850946): PASS on merge commit `ae7b94e...`. Post-merge Windows Build/installer run [44505851078](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44505851078) completed successfully, including the unsigned installer lifecycle and all release-evidence artifact uploads.

**Acceptance boundaries remain explicit:** Narrator/NVDA spoken output and full interactive High Contrast still require a real Windows evidence run. Exact pip/CUDA/temp dependency totals remain unknown and must stay labelled unknown. CI's synthetic hardware-policy tests do not substitute for inference speed/latency benchmarks on the user's target hardware. Authenticode signing, rights/legal closure, and public-release approval are separate; no release GO is implied.

---

## Phase B closeout — 18 November 2026

**Status: COMPLETE — USER-ACCEPTED WITH DOCUMENTED LIMITATIONS.** Latest `main` head after the Phase B documentation closeout is `0fd44c1e664fadf090f9e937e815bba684c1dc59` (PR #204). PR #203 added the PowerShell Complete Setup checker; PR #204 records the owner's Phase B closeout and limitations. The project owner explicitly requested that Phase B be closed and accepted the remaining Complete Setup wizard accessibility/storage checks on an assumed-success basis; this acceptance does not extend to the main window or the full application's accessibility matrix. This is an owner acceptance decision, not a claim that every manual test was independently executed or produced a PASS report.

- The user previously confirmed that the Complete Setup focus indicator was visible and the Tab/Shift+Tab order was logical.
- The PowerShell live checker did not complete in the recorded session: it correctly stopped before testing because Consent=On and StartEnabled=True. It did not launch Narrator, toggle High Contrast, or run its keyboard assertions. The owner nevertheless accepted the outstanding Narrator/NVDA and High Contrast items for Phase B closeout.
- Comprehensive fixed sizes for every pip/CUDA/WinGet/temp dependency remain unavailable. Those values stay explicitly unknown; the owner accepts this documented limitation. No guaranteed final download/storage total is claimed.
- This closeout applies to Phase B only. It does not close the broader Windows live-acceptance checklist, Phase C/D work, signing/legal gates, or change the public-release decision from NO-GO.


## Phase C closeout — Qwen Registry identity and model lifecycle (PR #205 merged)

**Status: IMPLEMENTED, MERGED, AND CI-ACCEPTED.** PR [#205](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/205) was merged into `main` on 19 November 2026. Merge commit: `d85a06b9a64f9fa931779e00957b62abee6b7aab`. The reviewed implementation head was `a88cae0ed4e191c0c5a873c0bf8ad35f7c820701`.

Operational behavior, trust boundaries and detailed evidence are documented in [`QWEN_MODEL_LIFECYCLE_AR.md`](QWEN_MODEL_LIFECYCLE_AR.md).

- The fixed HTTPS Registry client resolves only allow-listed Qwen3.5 tags (`0.8b`, `2b`, `4b`, `9b`), rejects redirects, bounds response size, validates supported media types, hashes the exact body bytes, and compares `Docker-Content-Digest` when supplied. The live Windows lifecycle evidence recorded under PR #205 exercised the 2B baseline.
- Ollama Bearer challenge handling uses the local Ed25519 key and exact SSH `Signature.Blob` wire format. The token realm must be HTTPS and on the exact Registry authority; private key bytes never leave the local profile.
- The live public Registry request returned HTTP 200 without a Bearer challenge. The actual Ollama Windows profile key was independently opened and used in a local signature probe whose signature was verified against its public key. No live signed Bearer-token acceptance is claimed because Registry did not issue a 401 challenge.
- Manifest-list handling accepts the parent and supported child image-manifest digests. The local Registry-backed pin records model identity, provenance, manifest size/time, parent digest and accepted model digests. Startup validation can work offline against an established pin and fails closed on missing or changed content.
- The explicit update action checks the Registry before pulling, creates a rollback alias and durable recovery journal, verifies candidate digest and local chat health before committing the new pin, and restores the previous model and pin on failure/cancellation. Startup recovers interrupted updates before using the model.
- The Qwen smoke check now explicitly suppresses reasoning and reserves a bounded output budget, avoiding a false empty-answer failure when a reasoning model consumes its output budget before producing user-visible text.
- The dedicated Windows lifecycle workflow used a disposable `OLLAMA_MODELS` directory. It verified the actual Ollama profile key, real manifest access, partial-download cancellation/resume, the installed digest, local chat health, and `ollama cp/rm` rollback without touching a user's model store.

**Verification on the reviewed PR head `a88cae0e`: all four workflows succeeded.**
- [Windows build, automated tests, desktop checks, package and installer lifecycle — run 44473228618](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44473228618): PASS.
- [Full Windows PowerShell acceptance — run 44473228725](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44473228725): PASS.
- [Security, NuGet advisory/license audit and full-history Gitleaks — run 44473228604](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44473228604): PASS.
- [Live Qwen model lifecycle — run 44473228601](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44473228601): PASS. Evidence records cancellation/resume after 14,583,224 bytes, installed digest `0689d44085e06d165161a8a9a1731344278cfb5aade63a3c3dbdb48ab54b130a`, Registry manifest digest `0b28bbb3449dcb370c881ce3afacc557047fc7ecbcacaeb280c92c2bf9f11beb`, 470 manifest bytes, 2,683,398,180 downloaded blob bytes, successful chat health, and rollback to the exact previous digest with a second health check.

**Post-merge verification:** the Security/Supply-chain workflow on merge commit `d85a06b9` also passed ([run 44474783285](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44474783285)). The post-merge Windows Build recheck was still running when this status entry was updated ([run 44474783315](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44474783315)); the four successful PR-head workflows above are the acceptance evidence for the merged source.

**Remaining boundaries:** this does not claim a separate publisher signature from Qwen; it establishes TLS/Registry-manifest digest integrity. A live signed Bearer exchange remains conditional on the Registry returning a real 401 challenge. Automatic variant selection is now implemented against measured RAM and single-adapter free VRAM; repeatable inference speed/latency comparisons on representative target devices remain open. Manual acceptance on the user's own Windows device, code signing, and legal/asset closure remain separate from CI and do not become complete merely because Phase C passed.

## Current source milestone — 0.5.8 after Phase B closeout, accessibility acceptance and speech-language update (2026-11-18)

**Previous `main` baseline before PR #201:** `cda051e61b04b02ab6df1600ee29315a43472528`, after the documentation-only merge of [PR #200](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/200). **Application-code baseline:** `f2e07ad463a3ceee5b30184afc4699ca03883e9e`, the squash merge of [PR #199](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/199). The baseline includes PRs [#191](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/191), [#192](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/192), [#194](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/194), [#195](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/195), [#197](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/197), [#198](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/198), and [#199](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/199). PR #195 improves resource-size planning and local Qwen digest-drift protection; PR #197 adds consent-gated speech-corpus evaluation; PR #198 pins the VoiceTut binary files individually; PR #199 hardens aggregate storage checks, resource-path relocation/migration, pip progress, and first-run accessibility coverage. This is a development source baseline, not a signed/public release.

**Phase A/B implementation status:** the Resource Catalog/Manager, verified/resumable downloads, local Python/PyTorch, Whisper/VoiceTut, Ollama/Qwen and OCR integration, and the Complete Setup wizard are implemented and merged. PR #199 adds per-volume combined capacity guards, dynamic pip wheel-size checks, migration with per-file SHA-256 verification, and WPF accessibility tests. On the Phase B implementation baseline `f2e07ad463a3ceee5b30184afc4699ca03883e9`, [Windows Build run 44134879589](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44134879589) and [Security / Supply-chain run 44134879577](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44134879577) both completed successfully.

**Phase B acceptance decision:** Phase B is now COMPLETE — USER-ACCEPTED WITH DOCUMENTED LIMITATIONS by the project owner's explicit decision dated 2026-11-18. This does not turn unexecuted Narrator/NVDA or High Contrast checks into technical PASS results: the live PowerShell checker stopped at its fail-safe precondition (Consent=On; StartEnabled=True) before those checks ran. The user's earlier manual confirmation covers visible keyboard focus and logical Tab/Shift+Tab order in Complete Setup. Remaining screen-reader/contrast checks were accepted on an assumed-success basis. Comprehensive pre-install sizes for every pip/CUDA/WinGet/temp artifact remain unknown and are accepted as a documented limitation; the UI must continue presenting them as unknown and must not claim a guaranteed total.

**Speech/language update — PR #201 merged:** `main` now includes linguistic-reference v2.1 with weighted Egyptian Arabic/MSA evidence, an explicit `ArabicUnspecified` result for weak or conflicting evidence, mixed-script segment coverage, regression tests, and corrected Whisper.cpp / VoiceTut Voice Design documentation. The classification remains transcript-based, not acoustic dialect recognition. No recordings or WER/CER results were added; speech-quality acceptance remains open for manual evaluation.

**Architecture boundary:** text chat uses the configured local Ollama/Qwen model after setup; without a configured local model, it falls back to the bounded `NativeConversationEngine`. There is no hosted chat model or silent cloud fallback. Task planning and tool execution always remain on `NativeLanguageParser` / `NativeAgentOrchestrator`, with the existing approvals and allow-listed tools; Qwen is not connected to task execution.

| Capability | Current implementation | Honest boundary |
|---|---|---|
| Text conversation | Local Qwen chat when configured; otherwise `NativeConversationEngine` handles the bounded intent, identity/time, memory, and extractive-document paths. | Open-ended generative chat requires the local Qwen model to be installed. If it is absent, the native fallback remains finite and template/rule based. |
| Task decisions and execution | `NativeLanguageParser` and `NativeAgentOrchestrator` select bounded plans and call the existing allow-listed `AgentToolExecutor`; local approvals remain mandatory for consequential actions. | Quick Ask reuses the main conversation route (configured local Qwen when available, bounded native chat otherwise); task planning remains separate. User-started saved routines now pass only their raw command lines to the native orchestrator; up to six lines are executed after whole-plan parsing, with one approval per consequential action. Descriptive routine text is shown only in the review window and is never sent as a model prompt. The current planner supports explicit, bounded sequences of up to six commands and parses the entire sequence before execution; each consequential operation requires its own approval. File creation is followed by a separately approved local read-back. It is not an unrestricted natural-language planner. |
| Learning | `NativeLearningService` stores explicit user-taught aliases and bounded verified/unverified execution outcomes in the protected local store. | This is rule/experience persistence, not training or fine-tuning model weights, not self-directed skill acquisition, and not proof of improving general reasoning. |
| Memory and documents | Memory search stays local; document extraction and summaries operate locally. | Summaries select source sentences; they do not paraphrase or infer beyond the document. |
| Voice | Optional local Whisper/VoiceTut resources provide local speech recognition/synthesis after Complete Setup. | Voice services are separate from text reasoning and task planning. Speech quality and live microphone/speaker acceptance remain device-dependent. |
| Vision | The independent text/task path refuses image analysis rather than sending selected images to a conversational provider. | Independent vision processing has not been implemented. |
| External APIs | Provider settings and REST/JSON connection catalog remain separate from the native conversation and task planner. | The native planner does not currently autonomously orchestrate arbitrary app APIs. |

**Automated verification on the Phase B application baseline:** [Windows Build run 44134879589](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44134879589) completed successfully on `f2e07ad463a3ceee5b30184afc4699ca03883e9`; its jobs include Release build, automated C# tests, keyboard navigation, mouse/click-through, DPI smoke checks, installer lifecycle, and evidence uploads. [Security / Supply-chain run 44134879577](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/44134879577) also passed on that same application baseline. PR #203 added the interactive Complete Setup PowerShell checker and was merged into `main` at `67ecd3c76f88b03ceb1c7ff33284042fc56c9e12`. These automated checks do not prove spoken Narrator/NVDA output, visual High Contrast quality, microphone/speaker quality, two-physical-monitor transitions, certificate-backed signing, or legal rights clearance; Phase B closure of its manual items is recorded as owner acceptance, not test evidence.

The matrix below is a historical 0.5.7 baseline and is superseded where it conflicts with the current 0.5.8 milestone above. It is retained as history rather than evidence of current branch behavior.


**Pre-audit main baseline (2026-10-29).** The protected `main` branch was at `8f0c9346992347faaaf3783e74510ad28605444a` and the desktop project declared version `0.5.7`. The Windows build passed on that baseline ([run 40683297849](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/40683297849)); security and supply-chain checks also passed ([run 40683297932](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/40683297932)). These are automated evidence only. Manual interactive Windows acceptance, screen-reader/high-contrast checks, physical multi-monitor/DPI transitions, and asset/license closure remain pending; a successful CI run does not make the release decision GO.

The matrix below is a traceability register. Implemented source, automated verification, real-provider/device behavior, and manual Windows acceptance are separate claims.

| Requirement | Status in source | Relevant files | Verification |
|---|---|---|---|
| Native WPF application and refreshed floating mascot | Release build and limited native input behavior verified in Windows CI; target-desktop visual acceptance pending | `App.xaml`, `Views/FloatingMascotWindow.*` | CI run 39863364728 plus manual Windows checklist |
| Tray actions, branded icon, live language switching, show/hide and exit | Implemented in source; tray-specific live hide/show, restart, and exit acceptance still pending | `Services/TrayService.cs`, `App.xaml.cs` | Manual target-desktop acceptance |
| Arabic/English UI foundation | Implemented, partially localized | `Views/MainWindow.xaml.cs` | Manual RTL/LTR and translation checks needed |
| DPAPI provider key | Implemented in source | `Services/DpapiSecretStore.cs` | Windows DPAPI test needed |
| OpenAI-compatible model probe/chat | Implemented in source; no hardcoded FreeLLM default on new install | `Services/OpenAiCompatibleClient.cs`, `Models/UserSettings.cs` | Requires user-configured compatible endpoint/key |
| External application REST/JSON APIs | Implemented in source: named connections, None/Bearer/custom-header auth, encrypted profile store, request test, `call_app_api` with explicit per-request consent and response-size limits; runtime acceptance pending | `Services/ApiConnectionService.cs`, `Models/ApiConnectionProfile.cs`, API integrations tab, `AgentToolExecutor.cs` | Windows CI and manual API test required; interactive OAuth and non-HTTP protocols are not supported by this generic connector |
| Tool calling client | Implemented in source | `OpenAiCompatibleClient.cs` | Model/provider tool-call compatibility unverified |
| Bounded multi-step agent loop with warning state for tool failure/declined actions | Implemented in source | `Services/AgentOrchestrator.cs`, `Views/MainWindow.xaml.cs` | Integration tests needed |
| Current time/system/workspace tools | Implemented in source | `Services/AgentToolExecutor.cs` | Requires runtime tests |
| File listing/reading/writing/replacement | Implemented with workspace limits and approvals | `AgentToolExecutor.cs` | Security and Windows tests needed |
| .NET build/test tools inside workspace | Implemented with confirmation and timeout | `AgentToolExecutor.cs` | Must test only using trusted projects |
| Window title list/activation | Implemented, opt-in plus confirmation | `AgentToolExecutor.cs`, `UserSettings.cs` | Requires Windows test |
| ZIP skill validation | Implemented in source | `Services/SkillPackageService.cs` | Needs valid/invalid package tests |
| Public GitHub skill directory import | Implemented in source with size limits | `SkillPackageService.cs`, Skills tab | Live GitHub integration unverified |
| Selected skills as untrusted references | Implemented in source, max 3; script content is not executed and no sandbox is provided | `AgentOrchestrator.cs`, Skills tab | Tool/provider integration and external skill import acceptance needed |
| Encrypted chat/task/memory persistence | Implemented with DPAPI-backed JSON | `ProtectedJsonStore.cs`, memory/task services | Windows account/profile test needed |
| Memory notes CRUD/search/export | Implemented in source | `MemoryService.cs`, Memory tab | UI/runtime tests needed; JSON export is plaintext |
| Local speech and optional cloud Realtime voice | Implemented in source: local model/runtime setup, integrity checks for cached speech resources, and buffering/backpressure safeguards exist; real microphone, speaker, model-download, and provider acceptance remain pending | `Services/LocalVoiceService.cs`, `Services/SpeechToTextService.cs`, `Services/LayalSpeechService.cs`, voice conversation services | Validate opt-in downloads and real-device speech on a disposable Windows profile; do not infer quality/readiness from unit tests alone |
| Read-only Windows UI Automation inspection | Implemented in source with consent, bounded traversal, single-flight background worker, and 8-second caller timeout; Windows CI build/tests pass, manual runtime acceptance pending | `Services/WindowsUiAutomationService.cs`, `Services/AgentToolExecutor.cs` | Manual Windows acceptance required |
| Approved native UI actions and text entry | Implemented in source: Button/Hyperlink/MenuItem/SplitButton InvokePattern, ValuePattern.SetValue on one uniquely identified visible non-password Edit field, and TogglePattern state-setting on one unique visible two-state CheckBox; fresh local approval and runtime-id/state revalidation, bounded traversal, no field-value read-back; runtime acceptance pending | `Services/WindowsUiAutomationService.cs`, `Services/AgentToolExecutor.cs` | Test on a disposable Windows sample app; no general mouse/keyboard, coordinates, screenshots, form submission, or application-success claim |
| General mouse/keyboard control and screen capture | Not implemented | — | Future milestone |
| Screen capture/visual UI control | Not implemented | — | Future milestone |
| Browser automation (initial milestone) | Implemented in source: separate Edge profile, loopback DevTools, approved navigation/page disclosure, unique CSS selector click/fill, revalidation after consent, password/file fields blocked; Windows CI build/tests pass, manual runtime acceptance pending | `Services/BrowserAutomationService.cs`, `AgentToolExecutor.cs` | Windows manual acceptance required; advanced research/download/upload and normal browser profile reuse remain unimplemented |
| User-selected images, webcam stills, and surroundings scan | Implemented in source; provider/device acceptance pending | Image attachment, local preview, one-shot scene description, opt-in 10-second observations, optional spoken observations, and explicit unsupported-provider errors | Test with a real camera and vision-capable model |
| Local ONVIF discovery and authenticated RTSP preview | Implemented in source; authorized-hardware acceptance pending | Consent-based multicast discovery, private-IP-only endpoint validation, authenticated ONVIF stream URI retrieval, and temporary RTSP credentials | Test with an owned ONVIF/RTSP camera; no password guessing or access bypass |
| Raw-video inference, recording, and object tracking | Not implemented | Frames are sampled for still-image analysis; no recorder or object tracker | Future milestone |
| MCP protocol integration | Not implemented | — | Future milestone |
| SQLite, vector memory/RAG, model training | Not implemented | — | Future milestone |
| Windows installer and signed release distribution | CI builds the installer/portable package and exercises installer lifecycle; signing is certificate-gated. A self-updater is not claimed as implemented. Manual acceptance, asset/license review, and signing configuration remain release gates | `tools/Build-LayalDistribution.ps1`, `tools/Test-LayalInstaller.ps1`, `installer/Layal.iss`, release workflows | Distribution checks passed on the pre-audit baseline; run the live Windows acceptance runner and close legal/signing evidence before public release |
| Automated C# test project | Windows CI succeeded on pre-audit baseline `8f0c9346992347faaaf3783e74510ad28605444a` | `tests/Layal.Tests/` | [Baseline Windows CI run 40683297849](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/40683297849); manual and hardware acceptance remain separate |

## Design/reliability changes carried forward from 0.4.0

- Previous release introduced a dark Aurora system; 0.5.0 replaces it with a soft light palette, white/pastel surfaces, readable dark text, gentler hover states, and subtle shadows.
- Mascot refreshed with a pearl-white shell, layered cyan/violet side modules, orbit details, eye highlights, and a dark high-contrast face display; state-driven expressions and gentle hover/idle animation remain.
- Saved mascot position can include negative coordinates for secondary monitors and is clamped to the virtual desktop.
- Exiting from the tray closes hidden windows so active tasks can receive cancellation.
- Tool failures or declined actions prevent the task from being shown as a clean success.
- Static XAML/resource/event validation script added under `tools/validate_project.py`.

## المرحلة الخامسة — القبول النهائي على Windows فعلي — 23 أكتوبر 2026

**الحالة: PENDING — بوابة القبول الحي لم تُغلق.** لا تتوفر في جلسة العمل هذه جلسة سطح مكتب Windows فعلية متصلة بجهاز الهدف؛ لذلك لم يتم تنفيذ اختبار يدوي على جهاز المستخدم، ولا يجوز وصف القبول الحقيقي بأنه ناجح.

- سُجلت أدلة CI للتفاعل وDPI بصفتها اختبارات داخل عامل Windows، لا بديلًا عن شاشة/ماوس الجهاز المستهدف. أحدث تشغيل للفرع هو [Windows build run 39982626010](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39982626010) على commit `53f31318051ddaef914da70804656bc25b782cfc`؛ كانت خطوات النقر الأصلي والسحب وفحص العرض/DPI ورفع أدلتها ناجحة، بينما ظل التشغيل نفسه قيد التنفيذ في خطوة حزمة التوزيع عند التحقق الأخير.
- أُضيف [سجل القبول الحي على Windows](WINDOWS_LIVE_ACCEPTANCE_REPORT_AR.md) ويتضمن مصفوفة حالات قابلة للتسجيل، وبيانات بيئة الاختبار، وأوامر تشخيص الشاشة/DPI وتمرير النقرات، وشروط PASS/FAIL/BLOCKED/NOT TESTED.
- لإغلاق البوابة، يجب تنفيذ القائمة على جهاز Windows تفاعلي باستخدام commit وartifact محددين؛ وحفظ الصور والسجلات وSHA-256؛ ومراجعة كل حالات الفشل/الحظر قبل إصدار قرار. لا تُعد نتائج RenderTargetBitmap أو عامل CI شهادة بتغيّر DPI الفعلي أو التعدد الفيزيائي للشاشات.
- تظل بوابتا التوقيع بشهادة Code Signing موثوقة ومراجعة تراخيص المشروع/الأصول منفصلتين عن القبول الحي، وتظل PR #6 مسودة وغير مدمجة.

## المرحلة السادسة — اعتماد الإصدار والإعداد للنشر — 23 أكتوبر 2026

**قرار الاعتماد الحالي: NO-GO — لا يُنشر إصدار عام الآن.** إعدادات الإصدار والمستندات جاهزة للمراجعة، لكن البوابات التقنية والقانونية والقبول الحي لم تُغلق كلها.

- أحدث Windows CI على commit `c5138a4ccae9b4b66215be03b8cd2bc4e1cce7ea` نجح: [run 39983593458](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39983593458). سجل 77/77 اختبارًا ناجحًا، و4/4 اختبارات تمرير نقرات، و6/6 اختبارات سحب/استعادة، و11 تحققًا آليًا للشاشة/DPI، ودورة حياة المثبّت والتحقق من 10 بصمات SHA-256. فحص الشاشة رصد شاشة واحدة فقط عند 96 DPI/100%، وأكد صراحةً أن اعتماد الشاشات/DPI غير مكتمل وأن القبول البصري اليدوي ما زال pending.
- نجحت فحوص الأمان/سلسلة التوريد في [run 39983593523](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39983593523)، بما فيها Gitleaks وNuGet vulnerability audit. جرد الرخص نفسه يسجل **PASS WITH OPEN LEGAL GATES** وليس اعتمادًا قانونيًا نهائيًا.
- أُضيف [سجل قرار الإصدار Go/No-Go](RELEASE_APPROVAL_AR.md) و[مسودة ملاحظات الإصدار 0.5.2](RELEASE_NOTES_0.5.2_AR.md). وتُميز الوثيقتان بين أدلة CI ومتطلبات النشر الفعلية.
- حزمة التوزيع المرجعية من CI [artifact 12514233645](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39983593458/artifacts/12514233645) غير موقعة ومحدودة الاحتفاظ؛ لا تُستخدم بدلًا من مخرجات tag إصدار موثوق.
- ما زال القبول على جهاز Windows فعلي والتوقيع الموثوق ومراجعة رخصة المشروع وحقوق الأصول ودمج معتمد على `main` وتشغيل tag موقّع ونشر GitHub Release بوابات مفتوحة. لم تُنشأ tag أو صفحة إصدار خلال هذه المرحلة؛ PR #6 ما زال Draft وغير مدمج.

## Remaining acceptance and integration gates

1. Execute the [manual Windows acceptance checklist](MANUAL_ACCEPTANCE_AR.md) on the target PC: tray/hide/show/exit, single/double/context clicks, keyboard focus, and settings persistence after a real restart.
2. Test actual Windows scaling at 100%, 125%, 150%, and 175%. On a two-monitor setup with different scale factors, run the DPI harness for 90 seconds while dragging Layal between displays and retain JSON/CSV evidence plus screenshots.
3. Verify real provider connection and tool-calling behavior with an explicitly configured compatible model; mocked HTTP tests do not establish external-service availability.
4. Exercise consequential tool approvals and denial paths with a disposable trusted workspace; confirm rejected approvals produce no side effects.
5. Complete live GitHub skill-import checks and Windows DPAPI persistence/export-warning checks. Camera, voice, MCP, browser DOM automation, installer/updater, and other features marked not implemented remain outside the verified 0.5.2 scope.
6. Run `VERIFY-LAYAL.ps1` on the target Windows machine if that machine is to be the acceptance environment, and retain the complete logs. Windows CI already passed the automated test gate for the code commit cited above; it does not close these remaining live-acceptance gates.


The authoritative current ledger is `MASTER_REQUIREMENT_REGISTER_AR.md`, with a CSV copy in `REQUIREMENT_TRACEABILITY.csv`. Check that ledger before every milestone/release.


## Phased visual-personality work — Stages 1–2 and Stage 3 Part 1 implemented; Part 2 automation verified in CI, live acceptance pending
- **Stage 1 — articulated 3D avatar:** separate WPF 3D nodes represent the head, torso, upper arms, forearms, hands, thighs, shins and feet. Independent joint transforms support posing; the 3D face includes eye whites, irises, pupils, brows, cheeks and mouth.
- **Stage 2 — cinematic motion and task-synchronized effects:** `MascotEffectStyleResolver` selects distinct motion styles for affection, task-orbit, speech, waiting, celebration, alerts, quiet states and default idle. Task symbols, colors and motion cadence vary by planning/research/reading/writing/coding/tool/validation/waiting/success/error state.
- Celebration particles use staggered eased bursts that fade out rather than repeating endlessly; hearts/flowers drift, task glyphs orbit, speech symbols wave, and warning/error glyphs pulse. Head, torso and joint pose values use damped transitions.
- **Stage 3 Part 1 — automated visual review:** the source now has a theme-aware ComboBox/ComboBoxItem template, a themed scrollbar track/thumb, a themed GroupBox template, stronger muted-text contrast, Latin isolation in Arabic UI text, checks for actually rendered button labels, and a smaller 900×560 DIP minimum window.
- The WPF visual regression test asserts the seven expected tabs exist in the right order and have non-empty viewports; it checks light/dark palette contrast, the chat-history ComboBox, Arabic/English button labels, LTR handling for URLs/API keys/model IDs, and the themed task GroupBox border.
- Latest automated visual package contains **208 PNGs** plus a manifest: 112 standard app renders (7 sections × 2 themes × 2 languages × 4 render scales), 28 compact-window renders (900×560 DIPs), and 68 mascot renders (17 moods × 4 render scales). The application screenshots are composited over the active theme backdrop; mascot-background transparency remains intentional.
- **Stage 3 Part 1 CI verification:** [Windows CI run 39825663174](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39825663174), commit `ea7a7cc62c484f04d8c6086f69c8afaa89c89e74`: Release build **0 warnings / 0 errors**; **73 passed, 0 failed, 0 skipped**. Source/test/visual/release artifacts were uploaded.
- **Stage 3 Part 2 — DPI and interaction acceptance:** the desktop app declares PerMonitorV2 DPI awareness, carries the WPF DPI-change compatibility switch, and isolates mascot hit-region geometry for tests. Its layered window now dynamically toggles `WS_EX_TRANSPARENT` based on pointer location to pass clicks from empty padding to other applications while keeping the mascot and visible task props interactive. Settings round-trip coverage includes persisted theme/language and mascot placement/options. [Windows CI run 39833062473](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39833062473) built Release with **0 warnings / 0 errors** and ran **77 passing tests, 0 failed, 0 skipped**.
- **Live hardware gate remains pending:** actual monitor scale changes at 100/125/150/175%, secondary-monitor movement, first-click and drag behavior around the click-through boundary, keyboard focus, and restart persistence still require recorded checks on an interactive Windows desktop. RenderTargetBitmap density captures do not simulate physical monitor DPI.
- The legacy avatar is procedural WPF 3D geometry/scene nodes (kept, collapsed, behind `UseSpriteCharacter`); the default on this branch is the sprite-based Layal character described in `docs/CHARACTER_DESIGN.md`. The legacy avatar is not an imported artist-authored mesh or DCC bone rig. The theme-aware gradients/cards provide a restrained glass-like finish, not true desktop acrylic blur.
- Plan: `docs/PHASED_EXECUTION_AR.md`. Manual checklist: `docs/MANUAL_ACCEPTANCE_AR.md`. PR #6 remains draft and unmerged; Live Windows hardware acceptance remains pending.
## Version 0.5.2 — automated regression test foundation

- Added MSTest-based suites for SettingsStore defaults/normalization/round-trip/corrupt-file recovery.
- Added skill ZIP tests for valid metadata, duplicate name policy, invalid front matter/name, missing SKILL.md, bounded Markdown reads, and invalid GitHub URL formats.
- Added agent-tool tests for unique tool definitions, approval denial side effects, workspace traversal rejection, create-file overwrite protection, and project-file validation before build approval.
- Added OpenAI-compatible HTTP client tests using an injectable HttpClient factory and fake HTTP handler, including authorization, endpoint construction, chat parsing, tool-call parsing, and invalid URL protection.
- Added Windows DPAPI-backed memory tests for save/search/update/delete persistence and JSON export; these are expected to run on Windows CI only.
- Expanded static validation to scan C# test sources and validate the test-project configuration.
- Updated Windows GitHub Actions to restore, build, run tests, and upload TRX results.
- **Execution status:** the current authoring environment lacks the .NET SDK, so `dotnet test` was not run locally. Windows CI later executed the suite successfully: 77 passed, 0 failed, 0 skipped in [run 39863364728](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39863364728) for code commit `034fa598d8ec219e6c59019984013ac649055e5b`. This verifies the automated-test gate for that commit; live acceptance remains separate.

## Final native input verification and anti-regression gate — 22 October 2026

Windows CI run [39852788070](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39852788070) completed successfully. It verified the Release build, native click-through and drag integration runs, all 77 automated tests, and evidence upload. The recorded native evidence reports:

- Transparent-padding click-through: **4 passed, 0 failed** — underlying baseline click, transparent upper-left pass-through, interactive mascot core without click leakage, and transparent bottom pass-through.
- Native drag/restart acceptance: **6 passed, 0 failed** — three drag vectors in differing directions, no leaked clicks during drag, position written to settings.json, and position restored after restarting Layal.exe.
- Automated C# tests: **77 passed, 0 failed, 0 skipped**.

The source validator now guards the native test modes and expected check counts, requires both dedicated CI steps, and rejects reintroducing WPF DragMove() in the mascot's drag path. The native drag suite also checks movement, click-through isolation, settings persistence, and position restoration after restart.

**Scope limit:** this is successful CI-desktop native input verification, not certification on a physical multi-monitor setup. Changing real Windows DPI scales (100/125/150/175%), moving between physical monitors, keyboard-focus acceptance, and visual manual acceptance remain separate live-Windows checks. PR #6 remains a draft and unmerged.


## Final verification and dark-mode regression prevention — 23 October 2026

Windows CI run [39857814475](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39857814475) completed successfully on commit `edee14701ed613fd9af320772ce1ec8ce537bba2`. The Release build reported **0 warnings / 0 errors**; static source validation, PowerShell parse, source hygiene, package validation, restore, build, native interaction checks, automated tests, test report validation, and artifact uploads all passed.

- Native transparent-padding click-through: **4 passed, 0 failed**.
- Native drag/restart acceptance: **6 passed, 0 failed**, including three directional drag cycles, no leaked clicks, position saved to `settings.json`, and position restored after restarting Layal.exe.
- Automated C# tests: **77 passed, 0 failed, 0 skipped**.
- New dark-mode regression gate in `MainWindowVisualSmokeTests.cs` invokes the actual `ThemeButton_Click` path for Light → Dark → Light and asserts live resource colors, button labels, control-surface/contrast checks, and persisted settings after reload. `validate_project.py` fails CI if the UI binding, save path, or regression coverage is removed.

Artifacts uploaded by this run include the Windows Release build, interactive-acceptance evidence, WPF visual-smoke snapshots, source package, and TRX test results.

**Remaining manual acceptance gate:** the above is CI-desktop native interaction verification, not validation on the user's physical display. Real Windows scale changes at 100/125/150/175%, secondary-monitor movement and DPI transition, keyboard focus, and visual clipping/overlap must still be recorded in the [manual acceptance checklist](MANUAL_ACCEPTANCE_AR.md). PR #6 remains a draft and unmerged.


## Display resolution, DPI, and multi-monitor acceptance — in progress

- Added `tools/Test-LayalDisplayDpi.ps1` to enumerate active monitors and record physical-pixel bounds/work areas, effective DPI, the floating Layal HWND bounds, its current monitor, `GetDpiForWindow`, and the window's DPI-awareness level.
- The same harness supports timed sampling for a manual cross-monitor drag. Run `-RequireMultipleMonitors -RequireMonitorTransition -RequireDpiTransition -ObserveSeconds 90` on a real PC with two displays configured at different Windows scaling levels; it saves JSON and CSV evidence.
- Windows CI runs a three-second topology smoke check and uploads `display-dpi-summary.json` and `display-dpi-samples.csv`. The CI runner's topology must not be interpreted as proof of a physical multi-monitor or 100/125/150/175% scale change.
- **Physical display acceptance remains pending** until a run on the target device records each monitor's resolution/scaling, confirms Layal crosses between displays without losing position or input behavior, and checks visual clipping/overlap. PR #6 remains draft and unmerged.


## Interaction and settings verification — automation added; live acceptance pending

- The WPF visual-smoke suite now exercises the real language-toggle button in both directions, the home shortcuts to Chat and Settings, immediate checkbox persistence for always-on-top and animations, the opt-in window-title inspection flag, mascot scale/opacity application to the live WPF window, provider URL/model validation without network access, and the show-mascot button after hiding the real window.
- SettingsStoreTests now asserts safe defaults, rejects an invalid theme name by normalizing to light mode, and round-trips AllowWindowTitleInspection.
- validate_project.py guards key XAML event wiring and the language/settings/provider save handlers, as well as the new end-to-end WPF regression assertions.
- **Windows CI verification passed:** [run 39862792692](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39862792692), commit `e1fe6f990aa95684bda0925a6f95885023073d5b`: Release build 0 warnings / 0 errors; 77 passed, 0 failed, 0 skipped; native click-through 4/4; drag/restart 6/6; display/DPI topology smoke 11 checks; artifacts uploaded.
- **Live Windows acceptance remains pending:** manually verify single/double click behavior, context-menu hide/show, restart persistence, and all configuration options in a user desktop session. The CI environment does not replace actual mouse interaction and restart testing on the target Windows machine.


## مطابقة المتطلبات وقبول حزمة الإصدار — 23 أكتوبر 2026

أُعيدت مطابقة سجل المتطلبات ومصفوفة `REQUIREMENT_TRACEABILITY.csv` بالأدلة الفعلية لحزمة 0.5.2. Windows CI الحالي [39863364728](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39863364728) على رأس الفرع `034fa598d8ec219e6c59019984013ac649055e5b` اجتاز Release build (**0 تحذيرات / 0 أخطاء**)، والاختبارات (**77/77**)، وتمرير النقرات (**4/4**)، والسحب/حفظ/استعادة الموضع (**6/6**)، وتشخيص DPI (**11 تحققًا**)، والتحقق من حزمة المصدر ورفع artifacts.

تم تحديث حالة المتطلبات التي لها دليل آلي محدد فقط. لم تُحوّل واجهات أو تكاملات غير مختبرة إلى «متحققة». لا تزال بوابات القبول اليدوي على Windows فعلية مطلوبة، خصوصًا tray والإخفاء/الإظهار، والنقر المفرد والمزدوج والقائمة السياقية، وإعادة التشغيل، ومقاييس 100/125/150/175%، وعبور شاشتين مختلفتي DPI. كشف CI شاشة واحدة عند 96 DPI / 100% فقط. كما أن Gate E غير مكتمل: المثبّت والتحديث والتراجع والإزالة والتوقيع الرقمي ومراجعة التراخيص/SBOM ليست مثبتة كجزء من حزمة الإصدار الحالية.


## المرحلة الرابعة — قرار سابق قبل استكمال مسار التوزيع — 23 أكتوبر 2026

> هذه لقطة قرار سابقة على استكمال حزمة التوزيع الذاتية واختبارات دورة حياة المثبّت. راجع القسم الأحدث في نهاية الملف للحصول على حالة Gate E المحدثة.

**القرار: صالح للاختبار الداخلي/التجريبي فقط؛ غير معتمد للدمج أو التوزيع النهائي حتى إغلاق بوابات القبول اليدوي.**

- اجتاز Windows CI run [39863364728](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39863364728) جميع خطوات workflow لشفرة الإصدار 0.5.2: فحص المصدر، والتحقق من ZIP، وRestore، وبناء Release، والاختبارات، ورفع الأدلة.
- تقرير TRX المحفوظ في artifact يثبت **77/77 اختبارًا ناجحًا**، دون فشل أو أخطاء أو timeouts. تقرير تمرير النقرات يثبت **4/4**، وتقرير السحب/الحفظ/الاستعادة بعد إعادة التشغيل يثبت **6/6**.
- اجتاز تشخيص العرض داخل CI، لكنه سجّل شاشة واحدة فقط عند **96 DPI / 100%** ولم يرصد انتقال شاشة أو DPI. لذلك تظل مقاييس Windows الحقيقية وتعدد الشاشات غير معتمدين.
- فُحصت سلامة ZIP لأرشيفات الأدلة والحزمة المستخرجة؛ حزمة Windows الحالية تحتوي `Layal.exe` وملفات DLL و`Layal.runtimeconfig.json` الذي يطلب `Microsoft.NETCore.App 10.0.0` و`Microsoft.WindowsDesktop.App 10.0.0`. هذه حزمة تشغيل معتمدة على تثبيت .NET 10، وليست مثبتًا ذاتي الاحتواء.
- **قرار PR #6: إبقاؤه Draft وعدم دمجه** حتى توثيق القبول الحي للماوس وTray وإعادة التشغيل واللغة/الثيم والشاشات وDPI على جهاز Windows الهدف. ولا تُعد النسخة منتجًا نهائيًا قابلًا للتوزيع؛ فالمثبت والتحديث والتراجع والإزالة والتوقيع ومراجعة SBOM/التراخيص ما زالت خارج الحزمة المتحققة.

## بدء معالجة الجاهزية للتوزيع النهائي — 23 أكتوبر 2026

أُضيف إلى الفرع مسار تجهيز للتوزيع بدل الاكتفاء بمجلد build معتمد على Runtime خارجي:

- installer/Layal.iss: مثبّت Inno Setup لكل مستخدم في %LOCALAPPDATA%\Programs\Layal، مع اختصارات وقيد إغلاق التطبيق أثناء الترقية. مجلد بيانات المستخدم %LOCALAPPDATA%\Layal منفصل ولا يحذفه المثبّت عند الإزالة.
- tools/Build-LayalDistribution.ps1 وBUILD-DISTRIBUTION.bat: نشر ذاتي التشغيل لـ Windows x64، وحزمة ZIP محمولة، وCycloneDX SBOM، وقائمة تبعيات، وبصمات SHA-256، وملف يعلن بوابات الإصدار المفتوحة.
- tools/Test-LayalInstaller.ps1: اختبار Windows آلي لمسار التثبيت والترقية والتراجع والإزالة مع تشغيل التطبيق وفحص بقاء ملف بيانات اختبار داخل مجلد بيانات المستخدم.
- tools/validate_distribution.py وWindows CI: فحص إعدادات المصدر والمخرجات، وسلامة ZIP وSBOM، وصحة البصمات؛ ورفع حزمة التوزيع كـ artifact.

**حالة التحقق الآلي:** اجتاز Windows CI دورة حياة المثبّت الموسعة في [run 39962310797](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39962310797): تثبيت بالمسار الافتراضي، فحص إصدار Registry واختصار Start، تشغيل التطبيق، ترقية، رجوع، وإزالة الملفات والاختصار وسجل الإزالة مع بقاء محتوى بيانات المستخدم. اختبارات C# الآلية في التشغيل نفسه اجتازت **77/77**.

**القيود المتبقية:** يستخدم الرجوع fixture اصطناعيًا من المصدر الحالي مع رقم أقدم، فلا يثبت توافق binary تاريخي حقيقي أو ترحيل بيانات قديمة. الحزمة غير موقعة، ومراجعة الترخيص/SBOM وإشعارات الأصول ما زالت مفتوحة، والقبول اليدوي على جهاز Windows الهدف مطلوب، خصوصًا Tray واللغة/الثيم وتغيّر DPI والشاشات المتعددة.

لذلك يظل القرار **حزمة تجريبية قابلة للاختبار، وليست إصدارًا عامًا معتمدًا** حتى إغلاق التوقيع الرقمي والتراخيص والقبول اليدوي وقرار الإصدار.


## المرحلة الثالثة — الأمان والتبعيات والتراخيص — 23 أكتوبر 2026

أُضيف إلى الفرع مسار قابل لإعادة الإنتاج لتدقيق سلسلة التوريد:

- Directory.Build.props يفعّل NuGet Audit على الاعتماديات المباشرة والمتعدية بمستوى low، ويوقف البناء إذا تعذّر جلب قاعدة الاستشارات الأمنية.
- tools/audit_nuget.py يصدر تقرير JSON ويوقف CI إذا وجد استشارات ثغرات أو تقريرًا لا يمكن تفسيره. يراجع هذا التدقيق ملف الحل، بما فيه حزم الاختبارات، وليس مشروع الواجهة وحده.
- Workflow أمني مستقل يشغّل Gitleaks على تاريخ Git كامل؛ أضيف Dependabot لتحديث NuGet وإجراءات GitHub أسبوعيًا.
- أضيفت مراجعة SBOM مقابل قائمة مكونات/رخص، ونصوص WTFPL وMIT وإشعارات الطرف الثالث إلى المثبت والحزمة المحمولة.

المتبقي قانونيًا: رخصة Layal نفسها ما زالت غير معلنة، ولم يوثّق المستودع بعد مصدر وحقوق إعادة توزيع أصول الشخصية/المرجع/أيقونة Tray. لذلك لا تمنح إشعارات الطرف الثالث رخصة للمشروع، وتبقى المراجعة القانونية والقبول اليدوي والتوقيع الرقمي مفتوحة. حالة النجاح/الفشل الآلية لهذه الإضافات تتحدد بنتيجة CI للكوميت الجديد.


### المرحلة الرابعة — التوقيع الرقمي وسلامة الملفات — 23 أكتوبر 2026

مسار التوقيع والتحقق مضاف إلى الفرع: `tools/Sign-LayalFile.ps1` يوقّع التطبيق والمُثبّت عبر Authenticode/SHA-256 وختم RFC 3161، بينما `tools/Verify-LayalDistributionIntegrity.ps1` يطابق كل مخرجات التوزيع مع `SHA256SUMS.txt` ويتحقق من توقيعي التطبيق والمُثبّت عند استخدام مسار إصدار موقّع. الـ workflow يمنع رفع artifacts إصدار عند غياب أسرار الشهادة أو فشل التوقيع/التحقق.

**الدليل الفعلي المتاح الآن:** [Windows CI run 39976840663](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39976840663) على commit `19fd097d5f3232158c70858c3a570ca54c6fa0c8` اجتاز البناء وفحص الحزمة. تحقق من 10 بصمات SHA-256، وأكد حالة التوقيع غير الموقّع صراحةً، ثم انتهى التحقق النهائي `PASS`. هذا اختبار سلامة الحزمة غير الموقعة وليس اختبارًا لشهادة موثوقة.

**ما زال مفتوحًا:** لم تُضبط أسرار شهادة Code Signing فعلية، ولم يُنفذ إصدار tag ناجح موقّع مع timestamp. لا تعتمد الإصدار على أنه موقّع قبل اجتياز هذه البوابة؛ وتبقى قواعد حماية إنشاء tags مسؤولية إعدادات المستودع.


مراجعة إضافية لمرحلة 4: تم توسيع التوقيع والتحقق ليشملا Layal.dll أيضًا، لأنها تجميعة .NET التي تحتوي شفرة التطبيق وليس Layal.exe وحده. عند توفر شهادة موثوقة، يجب أن يُوقَّع الملفان قبل إنشاء ZIP، ثم يتحقق الفاحص من توقيع الاثنين بالإضافة إلى المُثبّت. ويظل تشغيل PR CI الحالي غير موقّع لأن مسار PR لا يستخدم أسرار الشهادة.


دليل CI لتوسيع سلامة التوزيع: [run 39981225471](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/39981225471) على commit `216b16df00a6bf8719bb4560306f144a72956555` اجتاز جميع خطوات Windows CI. أظهر سجل البناء أن `Layal.exe` و`Layal.dll` والمُثبّت غير موقعة لعدم وجود أسرار الشهادة، وأن مدقق التوزيع تحقق من 10 بصمات SHA-256 وأعاد `Generated package validation: PASS`. هذا دليل على سلامة الحزمة غير الموقعة، وليس اعتماد هوية ناشرها.

## Official Layal character (branch `feature/layal-character`)
- **Source present, not yet verified on Windows.** Artwork (`Assets/Characters`), `CharacterExpressionMap`, the character layer in `FloatingMascotWindow`, the Home-tab welcome banner, updated hit-test geometry and new C# tests are in the source. The authoring environment could not run the WPF compiler, MSTest, Windows CI or a live desktop, so build, the updated hit-test tests, click-through/drag acceptance and visual review are **pending**.
- Static evidence only: XAML parses, project/release/license validators pass, and the non-WPF logic was compiled and exercised outside WPF.
- Known limits: no blink/mouth frames for Layal (only the robot blinks); no sad/worried portrait; expression portraits are cut from 160 px tiles; concept-sheet provenance is unconfirmed and listed as `PROVENANCE_REVIEW_REQUIRED`.
