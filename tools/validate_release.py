#!/usr/bin/env python3
"""Check a Layal source ZIP before delivery. Does not replace Windows build or security review."""
from __future__ import annotations
import re
import sys
import zipfile
from pathlib import Path

try:
    from .local_data_policy import is_local_only_archive_member, is_local_only_path
except ImportError:  # Direct script execution from tools/
    from local_data_policy import is_local_only_archive_member, is_local_only_path

ROOT = Path(__file__).resolve().parent.parent
errors: list[str] = []
required = [
    "Layal.sln",
    "README_AR.md",
    "README.md",
    "docs/MASTER_REQUIREMENT_REGISTER_AR.md",
    "tools/validate_project.py",
    "tools/VERIFY-LAYAL.ps1",
    "tools/Invoke-LayalFinalAcceptance.ps1",
    "docs/POWERSHELL_FINAL_ACCEPTANCE_AR.md",
    ".github/workflows/windows-final-acceptance.yml",
    "tools/package_source.py",
    "tools/local_data_policy.py",
    "tests/python/test_local_data_policy.py",
    "tools/validate_github_workflows.py",
    "tests/python/test_github_workflow_security.py",
    ".github/workflows/codeql.yml",
    "docs/CICD_SECURITY_REVIEW_AR.md",
    ".github/workflows/windows-build.yml",
    "src/Layal.Desktop/Layal.Desktop.csproj",
    "src/Layal.Desktop/App.xaml",
    "src/Layal.Desktop/Views/MainWindow.xaml",
    "src/Layal.Desktop/Views/FloatingMascotWindow.xaml",
    "tests/Layal.Tests/Layal.Tests.csproj",
    "tests/Layal.Tests/SettingsStoreTests.cs",
    "tests/Layal.Tests/SkillPackageServiceTests.cs",
    "tests/Layal.Tests/MemoryServiceTests.cs",
    "tests/Layal.Tests/AgentToolExecutorTests.cs",
    "tests/Layal.Tests/OpenAiCompatibleClientTests.cs",
    "docs/AUTOMATED_TESTS_AR.md",
    "docs/DISTRIBUTION_AR.md",
    "docs/THIRD_PARTY_LICENSES.json",
    "docs/THIRD_PARTY_NOTICES.md",
    "docs/PROJECT_LICENSE_STATUS_AR.md",
    "docs/SECURITY_SUPPLY_CHAIN_AR.md",
    "docs/TTS_HUMAN_LISTENING_MANIFEST_TEMPLATE.json",
    "Directory.Build.props",
    ".github/dependabot.yml",
    ".github/workflows/security-supply-chain.yml",
    "licenses/WTFPL.txt",
    "licenses/MIT-JeremyAnsel.HLSL.Targets.txt",
    "licenses/PROJECT-LICENSE-STATUS.md",
    "tools/audit_nuget.py",
    "tools/evaluation/validate_training_dataset.py",
    "tests/python/test_training_dataset_preflight.py",
    "tools/evaluation/validate_full_product_acceptance.py",
    "tests/python/test_full_product_acceptance.py",
    "tools/evaluation/validate_vector_retrieval_acceptance.py",
    "tests/python/test_vector_retrieval_acceptance_validator.py",
    "tools/evaluation/validate_semantic_vision_acceptance.py",
    "tests/python/test_semantic_vision_acceptance_validator.py",
    "tools/evaluation/validate_duplex_audio_acceptance.py",
    "tests/python/test_duplex_audio_acceptance_validator.py",
    "docs/FULL_PRODUCT_ACCEPTANCE_MANIFEST_TEMPLATE.json",
    "docs/FULL_PRODUCT_ACCEPTANCE_RUNBOOK_AR.md",
    "docs/SPEECH_QUALITY_THRESHOLDS_TEMPLATE.json",
    "tools/Collect-LayalFieldPerformance.ps1",
    "tools/evaluation/compare_field_performance.py",
    "tests/python/test_field_performance_comparison.py",
    "docs/FIELD_PERFORMANCE_ACCEPTANCE_AR.md",
    "tools/validate_licenses.py",
    "installer/Layal.iss",
    "BUILD-DISTRIBUTION.bat",
    "tools/Build-LayalDistribution.ps1",
    "tools/Test-LayalInstaller.ps1",
    "tools/Start-LayalLiveAcceptance.ps1",
    "tools/validate_distribution.py",
    "tools/Sign-LayalFile.ps1",
    "tools/Verify-LayalDistributionIntegrity.ps1",
    "docs/CODE_SIGNING_AR.md",
    "docs/RELEASE_GATE_EVIDENCE.json",
    "docs/RELEASE_READINESS_GATE_AR.md",
    "tools/validate_release_readiness.py",
    "tests/python/test_manual_release_gate.py",
    "docs/acceptance/ACCESSIBILITY_ACCEPTANCE_TEMPLATE.json",
    "docs/acceptance/CAMERA_HARDWARE_ACCEPTANCE_TEMPLATE.json",
    "docs/acceptance/MICROPHONE_HARDWARE_ACCEPTANCE_TEMPLATE.json",
    "docs/acceptance/INTEGRATION_LIVE_ACCEPTANCE_TEMPLATE.json",
    "docs/acceptance/STORAGE_MIGRATION_ACCEPTANCE_TEMPLATE.json",
    "docs/acceptance/RELEASE_LIFECYCLE_ACCEPTANCE_TEMPLATE.json",
    "docs/acceptance/RELEASE_LEGAL_DECISION_TEMPLATE.json",
    "docs/acceptance/README_AR.md",
]
for rel in required:
    if not (ROOT / rel).is_file():
        errors.append(f"Required release file missing: {rel}")

project_text = (ROOT / "src/Layal.Desktop/Layal.Desktop.csproj").read_text(encoding="utf-8")
match = re.search(r"<Version>([^<]+)</Version>", project_text)
version = match.group(1) if match else "unknown"

sensitive_patterns = [
    (re.compile(r"(?i)\bsk-(?:proj|ant)-[A-Za-z0-9_-]{16,}"), "possible provider API key"),
    (re.compile(r"\bgh[pousr]_[A-Za-z0-9]{25,}\b"), "possible GitHub token"),
    (re.compile(r"\bgithub_pat_[A-Za-z0-9_]{20,}\b"), "possible GitHub fine-grained token"),
    (re.compile(r"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----\s+[A-Za-z0-9+/=\r\n]{100,}-----END (?:RSA |EC |OPENSSH )?PRIVATE KEY-----"), "private key material block"),
]
scan_suffixes = {".cs", ".csproj", ".sln", ".props", ".targets", ".xaml", ".json", ".toml", ".yml", ".yaml", ".md", ".ps1", ".bat", ".config", ".iss", ".py", ".xml", ".txt", ".sh"}
for path in ROOT.rglob("*"):
    if not path.is_file():
        continue
    relative = path.relative_to(ROOT)
    if is_local_only_path(relative) or any(part in {"bin", "obj", ".git", ".vs", "__pycache__", ".venv", "venv", "hf-cache", ".cache"} for part in relative.parts):
        continue
    if path.suffix.lower() in {".pfx", ".p12", ".key"}:
        errors.append(f"Private signing key file must never be committed: {relative}")
    if path.suffix.lower() not in scan_suffixes:
        continue
    try:
        data = path.read_text(encoding="utf-8")
    except (UnicodeDecodeError, OSError):
        continue
    for pattern, label in sensitive_patterns:
        if pattern.search(data):
            errors.append(f"{label} pattern found in {relative}")

if len(sys.argv) > 1:
    archive_path = Path(sys.argv[1]).resolve()
    if not archive_path.is_file():
        errors.append(f"Archive not found: {archive_path}")
    else:
        try:
            with zipfile.ZipFile(archive_path) as zf:
                bad = zf.testzip()
                if bad:
                    errors.append(f"Corrupt ZIP member: {bad}")
                names = set(zf.namelist())
                for rel in required:
                    if not any(n == rel or n.endswith("/" + rel) for n in names):
                        errors.append(f"Archive is missing required file: {rel}")
                for name in names:
                    normalized = name.replace("\\", "/")
                    parts = normalized.split("/")
                    if is_local_only_archive_member(normalized):
                        errors.append(f"User-specific runtime data must not be included in source ZIP: {name}")
                    if "bin" in parts or "obj" in parts or ".git" in parts or ".vs" in parts or "__pycache__" in parts or ".venv" in parts or "venv" in parts or "hf-cache" in parts or ".cache" in parts:
                        errors.append(f"Build/cache output must not be included: {name}")
                    if "artifacts" in parts:
                        errors.append(f"Generated artifacts/logs must not be included in source ZIP: {name}")
        except zipfile.BadZipFile as exc:
            errors.append(f"Invalid ZIP archive: {exc}")

print(f"Layal source/release validation | version {version}")
print(f"Required files checked: {len(required)}")
print("Working tree checks: " + ("PASS" if not errors else "FAIL"))
for err in errors:
    print("ERROR:", err)
if len(sys.argv) > 1 and Path(sys.argv[1]).is_file():
    print("Archive checks: " + ("PASS" if not errors else "FAIL"))
else:
    print("Archive checks: SKIPPED (provide a ZIP path to check packaged contents)")
print("LIMITATION: Pattern scanning is not a complete secrets scanner and cannot prove runtime correctness.")
raise SystemExit(1 if errors else 0)
