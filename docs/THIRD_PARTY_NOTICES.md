# Third-party software notices

Layal's Windows application dependency graph currently includes the following NuGet packages.
Resolved versions for the build are recorded in the generated CycloneDX SBOM.

## Cairo font

- Asset: `src/Layal.Desktop/Assets/Fonts/Cairo[slnt,wght].ttf` (variable Arabic and Latin font).
- Source: Google Fonts, https://github.com/google/fonts/tree/main/ofl/cairo
- License: SIL Open Font License 1.1; the font is embedded as a WPF resource and distributed with its license.
- License text: `licenses/OFL-Cairo.txt`
- Provenance is recorded in `docs/THIRD_PARTY_LICENSES.json`; project-wide rights review remains separate.

## Emoji.Wpf

- Package: Emoji.Wpf version 0.3.4
- License declared by upstream package metadata: WTFPL
- Copyright: Copyright (C) 2017-2023 Sam Hocevar
- Project/source: https://github.com/samhocevar/emoji.wpf
- Package metadata: https://www.nuget.org/packages/Emoji.Wpf/0.3.4
- License text: licenses/WTFPL.txt

## Stfu

- Package: Stfu (transitive dependency; see the generated SBOM for the resolved version)
- License declared by upstream package metadata: WTFPL
- Copyright: Copyright (C) 2017-2024 Sam Hocevar
- Package metadata: https://www.nuget.org/packages/Stfu
- License text: licenses/WTFPL.txt

## JeremyAnsel.HLSL.Targets

- Package: JeremyAnsel.HLSL.Targets (transitive dependency; see the generated SBOM for the resolved version)
- License declared by upstream package metadata: MIT
- Copyright: Copyright (c) 2019-2022 Jérémy Ansel
- Project/source: https://github.com/JeremyAnsel/JeremyAnsel.HLSL.Targets
- Package metadata: https://www.nuget.org/packages/JeremyAnsel.HLSL.Targets
- License text: licenses/MIT-JeremyAnsel.HLSL.Targets.txt

## System.Numerics.Tensors

- Package: System.Numerics.Tensors version 9.0.0 (transitive dependency; confirmed in the CI-generated SBOM)
- License declared by upstream: MIT
- Project/source: https://github.com/dotnet/runtime
- Package metadata: https://www.nuget.org/packages/System.Numerics.Tensors/9.0.0
- License text: licenses/MIT-SystemNumericsTensors.txt

These notices capture license declarations published by the package sources. They are an inventory aid, not a legal opinion or certification of compatibility for every intended use or distribution model. Human review is still required for project licensing, included assets, and final distribution.

## NAudio.WinMM

- Package: NAudio.WinMM version 3.3.0 (direct dependency)
- License declared by upstream: MIT
- Project/source: https://github.com/naudio/NAudio
- Package metadata: https://www.nuget.org/packages/NAudio.WinMM/3.3.0
- License text: licenses/MIT-NAudio.txt

## NAudio.Core

- Package: NAudio.Core version 3.3.0 (transitive dependency)
- License declared by upstream: MIT
- Project/source: https://github.com/naudio/NAudio
- Package metadata: https://www.nuget.org/packages/NAudio.Core/3.3.0
- License text: licenses/MIT-NAudio.txt

## NAudio.Midi

- Package: NAudio.Midi version 3.3.0 (transitive dependency)
- License declared by upstream: MIT
- Project/source: https://github.com/naudio/NAudio
- Package metadata: https://www.nuget.org/packages/NAudio.Midi/3.3.0
- License text: licenses/MIT-NAudio.txt

## NAudio.Wasapi

- Package: NAudio.Wasapi version 3.3.0 (direct dependency for Windows default-output playback)
- License declared by upstream: MIT
- Project/source: https://github.com/naudio/NAudio
- Package metadata: https://www.nuget.org/packages/NAudio.Wasapi/3.3.0
- License text: licenses/MIT-NAudio.txt



## OpenCvSharp4

- Package: OpenCvSharp4 version 4.14.0.20261127 (direct dependency)
- License declared by upstream NuGet metadata: Apache-2.0
- Project/source: https://github.com/shimat/opencvsharp
- Package metadata: https://www.nuget.org/packages/OpenCvSharp4/4.14.0.20261127
- License text: licenses/Apache-2.0-OpenCvSharp.txt

## OpenCvSharp4.runtime.win

- Package: OpenCvSharp4.runtime.win version 4.14.0.20261127 (direct Windows x64 native runtime dependency)
- License declared by upstream NuGet metadata: Apache-2.0
- Project/source: https://github.com/shimat/opencvsharp
- Package metadata: https://www.nuget.org/packages/OpenCvSharp4.runtime.win/4.14.0.20261127
- License text: licenses/Apache-2.0-OpenCvSharp.txt

These upstream license declarations are recorded for notice completeness; project-level redistribution and legal review remain pending.


## Runtime-downloaded local AI and speech components (not bundled with Layal)

These components are downloaded to the current user's LocalAppData directory only after the user accepts the matching setup prompt. Model weights, Python environments and runtime executables are not bundled in the Layal installer or source package.

- **Ollama for Windows** — official installer: https://ollama.com/download. The installer is launched only after Windows Authenticode reports a valid signature whose subject contains “Ollama”. The installer is downloaded over HTTPS; Layal does not embed a provider/API key.
- **Qwen3.5 2B** — pulled by Ollama from the official Ollama model library: https://ollama.com/library/qwen3.5:2b. The model is downloaded at first local-chat setup, not distributed in the application package.
- **whisper.cpp Windows x64 CLI v1.9.1** — https://github.com/ggml-org/whisper.cpp/releases/tag/v1.9.1. The pinned binary archive is checked against its expected byte length and SHA-256 before extraction.
- **Whisper base model weights** — https://huggingface.co/ggerganov/whisper.cpp. The pinned model file is checked against its expected byte length and SHA-256 before use. Whisper remains the speech-recognition path.
- **VoiceTut-TTS model weights** — https://huggingface.co/mohammedaly22/VoiceTut-TTS/tree/b36bdf4416864d84f47ca77ce3decf34f6ab16cc. Apache-2.0. Downloaded only after explicit consent at the immutable model revision. Only model config, safetensors weights and tokenizer files are requested; the model repository's reference_speakers folder and all sample WAV files are excluded.
- **VoiceTut-TTS inference source** — https://github.com/MohammedAly22/VoiceTuT-TTS/tree/44cba00cd3ddb04b5213353e19e960045e332da7. Apache-2.0; installed into an isolated per-user Python virtual environment from a commit-pinned archive.
- **OmniVoice inference backbone** — https://github.com/k2-fsa/OmniVoice/tree/08be0b4ccbac3e13e374e86fbfead4b4cac343e2. Apache-2.0; installed from a commit-pinned archive into the same isolated environment.
- **Python / PyTorch / torchaudio and transitive dependencies** — installed into the per-user virtual environment only after the user accepts local voice setup. Python 3.10–3.12 must already be installed; PyTorch and torchaudio are pinned to 2.8.0, with CUDA selected when a compatible NVIDIA runtime is detected and CPU wheels otherwise. Exact resolved Python package versions are recorded locally; each dependency retains its own upstream license.

The 19 built-in VoiceTut demonstration speakers are not loaded or distributed by Layal. The model author's licensing clarification said the reference speakers discussed there were for demonstration/evaluation and not cleared for commercial use; the current model card's higher speaker count is not treated as evidence of new rights. Layal therefore uses Voice Design only, with no reference audio and no cloning. Apache-2.0 covers the identified model/source work; it does not by itself establish separate rights in the generated voice identity or prove human acoustic acceptance.

**Legacy Piper migration:** Piper is no longer an active Layal speech dependency. After Whisper and VoiceTut setup succeeds, Layal removes only its exact prior Piper runtime/archive and the two previously configured voice files (ar_JO-kareem-medium and en_US-lessac-medium) from Layal's own LocalAi data root. Reparse-point checks are performed before removal. No unrelated user files or other project folders are cleaned.

Upstream notices and model terms apply to the downloaded components separately from Layal. This inventory is informational and is not a legal opinion or an independent clearance of generated audio.

## PdfPig

- Package: PdfPig version 0.1.16 (stable release; pre-release builds are not used)
- License declared by upstream package metadata: Apache-2.0
- Source: https://github.com/UglyToad/PdfPig
- Package metadata: https://www.nuget.org/packages/PdfPig/0.1.16
- License text: licenses/Apache-2.0-OpenCvSharp.txt

## DocumentFormat.OpenXml

- Package: DocumentFormat.OpenXml version 3.5.1 (direct dependency)
- Package: DocumentFormat.OpenXml.Framework version 3.5.1 (transitive dependency)
- License declared by upstream: MIT
- Source/license: https://github.com/dotnet/Open-XML-SDK
- Package metadata: https://www.nuget.org/packages/DocumentFormat.OpenXml/3.5.1
- License text: licenses/MIT-DocumentFormat-OpenXml.txt

PdfPig and Open XML SDK are used for local extraction from user-selected PDF, DOCX and XLSX files. Scanned PDF/image OCR is provided separately by the bundled TesseractOCR engine. Macros are not executed, and a selected file is not sent to an AI provider unless the user reviews the extracted-text preview, attaches it, and explicitly presses Send.


## TesseractOCR

- Package: TesseractOCR version 5.5.5 (direct dependency; Apache-2.0)
- Project/source: https://github.com/Sicos1977/TesseractOCR
- Package metadata: https://www.nuget.org/packages/TesseractOCR/5.5.5
- License text: licenses/Apache-2.0-TesseractOCR.txt
- The package includes the Tesseract/Leptonica native OCR runtime. Its Windows native DLLs are built with Visual Studio 2026 and require the Microsoft Visual C++ v14 x64 Redistributable version 14.50 or later. The per-user installer checks this prerequisite and warns that local OCR will remain unavailable until it is installed, but it does not block installation or the use of other Layal features. It offers Microsoft's official download guidance without silently downloading or executing a system prerequisite; CI installs the Microsoft-signed x64 package before running OCR tests.

## Tesseract Arabic and English trained-data models

- Models: `ara.traineddata` and `eng.traineddata` from `tesseract-ocr/tessdata_fast`.
- Upstream source: https://github.com/tesseract-ocr/tessdata_fast/tree/87416418657359cb625c412a48b6e1d6d41c29bd
- License: Apache-2.0. The build downloads the files from this commit-pinned upstream repository and verifies their exact sizes and Git blob identities before use.
- Model weights are not committed to the source tree. They are included in Windows build output, the portable ZIP, and the installer so OCR works locally after installation without fetching model data at runtime.

## Microsoft.Extensions.DependencyInjection.Abstractions

- Package: Microsoft.Extensions.DependencyInjection.Abstractions version 10.0.3 (transitive dependency observed in the Windows product SBOM)
- License declared by NuGet: MIT
- Source/license: https://github.com/dotnet/runtime/blob/main/LICENSE.TXT
- Package metadata: https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions/10.0.3
- License text: licenses/MIT-Dotnet-Extensions.txt

## Microsoft.Extensions.Logging.Abstractions

- Package: Microsoft.Extensions.Logging.Abstractions version 11.0.0 (transitive dependency observed in the Windows product SBOM)
- License declared by NuGet: MIT
- Source/license: https://github.com/dotnet/runtime/blob/main/LICENSE.TXT
- Package metadata: https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions/11.0.0
- License text: licenses/MIT-Dotnet-Extensions.txt

These packages are pulled transitively by the local OCR engine's dependency graph. Their package metadata identifies MIT licensing; project-level legal review remains pending.

## Microsoft.Extensions.ObjectPool

- Package: Microsoft.Extensions.ObjectPool version 11.0.0 (transitive dependency of TesseractOCR 5.5.5)
- License declared by NuGet: MIT
- Source/license: https://github.com/dotnet/runtime/blob/main/LICENSE.TXT
- Package metadata: https://www.nuget.org/packages/Microsoft.Extensions.ObjectPool/11.0.0
- License text: licenses/MIT-Dotnet-Extensions.txt

## System.Diagnostics.DiagnosticSource

- Package: System.Diagnostics.DiagnosticSource version 11.0.0 (transitive dependency in the TesseractOCR 5.5.5 dependency graph)
- License declared by NuGet: MIT
- Source/license: https://github.com/dotnet/runtime/blob/main/LICENSE.TXT
- Package metadata: https://www.nuget.org/packages/System.Diagnostics.DiagnosticSource/11.0.0
- License text: licenses/MIT-Dotnet-Extensions.txt

## SSH.NET

- Package: SSH.NET version 2026.0.1 (direct dependency)
- License declared by upstream NuGet metadata: MIT
- Project/source: https://github.com/sshnet/SSH.NET
- Package metadata: https://www.nuget.org/packages/SSH.NET/2026.0.1
- License text: licenses/MIT-SSH.NET.txt
- This dependency is used only to parse the Ollama-owned local Ed25519 key and sign the Ollama Registry token challenge. The private key remains on the local machine; it is not transmitted. Project compatibility and legal review remain separate release gates.

## BouncyCastle.Cryptography

- Package: BouncyCastle.Cryptography version 2.7.0 (transitive dependency of SSH.NET 2026.0.1; resolved in the Windows product SBOM)
- NuGet package metadata declares the main library under the MIT X Consortium license: https://www.nuget.org/packages/BouncyCastle.Cryptography/2.7.0
- Upstream README states that a modified Bzip2 library included in this software is licensed under Apache License 2.0. The Apache 2.0 license text is retained at `licenses/Apache-2.0-OpenCvSharp.txt`; the Bouncy Castle MIT license text is retained at `licenses/MIT-BouncyCastle.txt`.
- Source: https://github.com/bcgit/bc-csharp
- This inventory reflects upstream statements, not a completed legal compatibility or redistribution review.

## Microsoft.Data.Sqlite and SQLitePCLRaw

- Package: Microsoft.Data.Sqlite version 11.0.0 and Microsoft.Data.Sqlite.Core version 11.0.0 (direct .NET 10 dependencies).
- License declared by NuGet: MIT; text: `licenses/MIT-Dotnet-Extensions.txt`.
- Project/source: https://github.com/dotnet/efcore
- Package metadata: https://www.nuget.org/packages/Microsoft.Data.Sqlite/11.0.0
- SQLite provider bundle: SQLitePCLRaw.bundle_e_sqlite3, SQLitePCLRaw.core, and SQLitePCLRaw.config.e_sqlite3 version 3.0.5; Apache-2.0; text: `licenses/Apache-2.0-SQLitePCLRaw.txt`.
- Source/license: https://github.com/ericsink/SQLitePCL.raw and https://www.nuget.org/packages/SQLitePCLRaw.bundle_e_sqlite3/3.0.5
- Native SQLite engine package: SQLite version 3.54.1; the upstream NuGet license page declares SQLite Public Domain; text: `licenses/SQLite-Public-Domain.txt`. https://sqlite.org/copyright.html
- Layal encrypts each serialized memory/task record with current-user Windows DPAPI before writing it as a SQLite BLOB. Table names, collection identifiers, row counts, schema, and SQLite page structure are not encrypted; this is not whole-database SQLCipher encryption.
- The old protected JSON file is retained unchanged as a one-time migration-source snapshot. It does not track later SQLite writes and is not a current backup; use the separate backup/export path for current recovery copies.
- Compatibility, native-binary redistribution, and final project-level legal review remain open.

## SQLitePCLRaw.provider.e_sqlite3

- Package: SQLitePCLRaw.provider.e_sqlite3 version 3.0.5 (transitive native provider resolved by the e_sqlite3 bundle).
- License declared by NuGet: Apache-2.0; text: `licenses/Apache-2.0-SQLitePCLRaw.txt`.
- Source/license: https://github.com/ericsink/SQLitePCL.raw and https://www.nuget.org/packages/SQLitePCLRaw.provider.e_sqlite3/3.0.5
- Native SQLite engine licensing is inventoried separately; final binary redistribution review remains pending.


## WebRtcVad.NET

- Package: WebRtcVad.NET version 1.0.0 (direct dependency of Layal.SpeechLanguage; pure managed C#; no native runtime files).
- NuGet package metadata declares MIT: https://www.nuget.org/packages/WebRtcVad.NET/1.0.0
- Source: https://github.com/devnull/WebRtcVad.NET/tree/mainline
- The upstream LICENSE also reproduces the WebRTC VAD algorithm's BSD 3-Clause notice. Both notices are retained in `licenses/MIT-WebRtcVad.NET.txt`.
- This is the classic GMM-based WebRTC VAD port, not a neural VAD. The adapter uses 16 kHz mono PCM16 frames of 10 ms and maps the binary result to 0/1 only to satisfy Layal's existing probability-shaped contract; this value is not a calibrated probability.
- Project compatibility, acoustic performance, and legal release review remain separate gates.

## Qwen3-Embedding 0.6B (optional local model)

- Model: `qwen3-embedding:0.6b`, optional user-managed Ollama runtime model; it is not bundled or auto-downloaded by Layal.
- Upstream model card declares Apache-2.0: https://huggingface.co/Qwen/Qwen3-Embedding-0.6B
- Ollama model library: https://ollama.com/library/qwen3-embedding:0.6b
- Layal uses Ollama `POST /api/embed` on loopback and records the model digest returned by `GET /api/tags`.
- Language coverage and model performance are upstream claims; actual Arabic Egyptian/MSA/English retrieval quality must be measured on a consented, human-reviewed Layal corpus.
- Model source/license noted; human legal review remains pending.
