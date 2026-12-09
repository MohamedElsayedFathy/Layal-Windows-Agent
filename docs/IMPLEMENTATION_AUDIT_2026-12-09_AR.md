# تدقيق التنفيذ وخطة الإغلاق — 9 ديسمبر 2026

## خط الأساس

- Repository: MohamedElsayedFathy/Layal-Windows-Agent
- main HEAD: 5ec98d2d8887fde2dd3642a8d901277852446738
- Code baseline for the 39-row traceability snapshot: 56ac3575136f5412af9e277e1aa555148e44600e. PR #459 changed documentation only.
- Last observed CI on main HEAD 5ec98d2: Windows build run 48085446259 passed; CodeQL run 48085446146 passed; security/supply-chain run 48085446091 passed.
- Tree inventory at the code baseline: 646 tracked files (225 src, 168 tests, 160 docs, 61 tools, remainder root/config/license assets).

## حالة المتطلبات

| التصنيف | العدد |
|---|---:|
| مصدر موجود — قبول عملي غير متحقق | 6 |
| جزئي | 33 |
| مكتمل بكل أدلة القبول | 0 |

Priority counts in the traceability register: P0=23, P1=15, P2=1. These numbers represent requirement closure, not raw code presence.

## تصحيح الأوصاف القديمة

- Browser: Edge service supports navigation, page reading, Bing search/evidence paths, element preview/click/fill, and constrained upload/download services. Native planner does not expose every browser action; real Edge acceptance remains open.
- Windows UIA: limited metadata inspection, invocation, safe text entry, and binary checkbox state after approval. It is not general mouse/keyboard control.
- MCP: Streamable HTTP client exists, restricted to manually configured loopback endpoints with bounded discovery and calls. Live server acceptance remains open.
- Skills: ZIP/GitHub import and package validation exist. Optional execution through Windows Sandbox exists after approval and package identity checks; isolation acceptance is still required.
- Storage: SQLite collection storage with DPAPI-protected content and legacy migration paths exist. Real profile migration/backup/restore/failure-recovery evidence remains open.
- Vision: still-image analysis through explicitly configured loopback multimodal model exists, alongside OpenCV geometric scene analysis, geometric motion-region tracking, ONVIF/RTSP camera support, and silent local recording. Independent semantic vision and semantic object/activity tracking across video are not implemented/accepted.
- Audio: Whisper.cpp STT and VoiceTut TTS are wired locally. VoiceTut MSA routing is exploratory; no production MSA-specific voice support is demonstrated. No consented golden WAV results for WER/CER/MOS/RTF have been accepted. Runtime remains half-duplex; no production AEC/neural VAD/full-duplex engine is integrated.
- Planner: bounded native rules plus local model-proposed command text validated against native allowlists; explicit plans have a six-command limit. This is not general adaptive planning.
- Memory: protected SQLite and lexical retrieval exist; vector embeddings/index/Vector RAG and model-weight training do not.

## بوابات القبول الخارجية

- ASR: at least 30 consented, human-transcribed WAV cases for each locale ar-EG, ar-MSA, en, mixed; measured WER/CER/critical-token error/RTF with all eligible samples included.
- TTS: at least five actual WAV samples per locale/engine, three independent reviewers per sample, measured MOS and RTF, with owner-approved thresholds.
- Microphone/device: 13 test cases per locale, including consent, cancellation, silence, noisy conditions, device changes, and privacy shutdown.
- Full-duplex: requires selected, pinned, licensed AEC/VAD engines and real double-talk, echo-leakage, interruption, device-change, and privacy acceptance. The current frame adapter is not an engine.
- Camera: real authorized webcam/ONVIF/RTSP and codec tests, consent revocation, recording/playback/export/deletion, and semantic review of approved stills.
- Accessibility: 12 independent sessions across Arabic/English, 100/150/200% scale, Narrator/NVDA, keyboard-only, High Contrast, bidi text and clipping.
- Storage: real Windows profile migration, backup/restore, DPAPI account boundaries and partial-failure recovery.
- Performance: three repeat captures for comparable low/mid/high hardware; do not invent GPU/VRAM/temperature/latency values.
- Legal/release: select a project LICENSE; resolve legal review for all 16 asset records (currently PENDING; 13 have provenance evidence but still need legal review, 3 source/right unverified); obtain real Authenticode certificate and timestamp; clean-device install/upgrade/rollback/uninstall.

## ترتيب تنفيذ الدفعات

1. Documentation/status reconciliation and read-only branch inventory.
2. Main-window UI Automation coverage and remaining accessibility work.
3. Linguistic reference coverage audit and qualified content review.
4. Consented speech corpus and measured ASR/TTS acceptance; then approved AEC/VAD engine selection.
5. Expand bounded planner capabilities and unify tool routing through PermissionBroker with independent postconditions.
6. Semantic vision evaluation, then approved video-frame pipeline only after hardware/resource/privacy tests.
7. Live integration acceptance for MCP/Edge/REST/Gmail/Sandbox and storage/profile migration.
8. Performance/accessibility field evidence.
9. Rights, project license, Authenticode signing and release gate.

## وضع الإصدار

NO-GO for public distribution. CI success does not close manual hardware, human linguistic, legal, rights-holder, or trusted-code-signing gates.

## القيود التي لا يمكن إغلاقها من المستودع وحده

Raw voice recordings, physical camera captures, Windows Narrator/NVDA sessions, device performance traces, OAuth account approval, license-holder decisions, asset-rights permissions and a trusted signing certificate must be supplied or approved by the owner/testers. Validators can enforce evidence format and integrity; they cannot generate truthful evidence for those external actions.
