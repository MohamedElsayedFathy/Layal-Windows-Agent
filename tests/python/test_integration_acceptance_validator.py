import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_integration_acceptance.py"
SPEC = importlib.util.spec_from_file_location("validate_integration_acceptance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class IntegrationAcceptanceValidatorTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "evidence").mkdir()
        self.report = self.root / "integration-live-acceptance.json"
        domains = {}
        for domain, required in MODULE.DOMAIN_TESTS.items():
            evidence = f"evidence/{domain}/session.txt"
            (self.root / evidence).parent.mkdir(parents=True, exist_ok=True)
            (self.root / evidence).write_text(f"{domain} evidence", encoding="utf-8")
            domains[domain] = {
                "tests": {name: "PASS" for name in required},
                "evidence": [evidence],
            }
        self.payload = {
            "schemaVersion": 1,
            "appCommit": "c" * 40,
            "windowsVersion": "Windows 11 test build",
            "runId": "integration-run-01",
            "authorizationConfirmed": True,
            "domains": domains,
        }

    def tearDown(self):
        self.temporary.cleanup()

    def test_accepts_complete_four_domain_report(self):
        self.assertEqual([], MODULE.validate_report(self.payload, self.report))

    def test_rejects_boolean_schema_version(self):
        payload = json.loads(json.dumps(self.payload))
        payload["schemaVersion"] = True
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("schemaVersion must be integer 1" in error for error in errors))

    def test_rejects_missing_domains_and_missing_checks(self):
        payload = json.loads(json.dumps(self.payload))
        payload["domains"].pop("sandbox")
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("exactly mcp, browser, api, and sandbox" in error for error in errors))

        payload = json.loads(json.dumps(self.payload))
        payload["domains"]["mcp"]["tests"].pop("loopbackOnly")
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("mcp must contain exactly" in error for error in errors))

    def test_rejects_evidence_from_a_different_domain(self):
        payload = json.loads(json.dumps(self.payload))
        payload["domains"]["mcp"]["evidence"] = ["evidence/api/session.txt"]
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("mcp evidence must be stored under evidence/mcp/" in error for error in errors))

    def test_rejects_non_pass_denial_and_cancellation_results(self):
        payload = json.loads(json.dumps(self.payload))
        payload["domains"]["browser"]["tests"]["uploadDeclineNoEffect"] = "NOT TESTED"
        payload["domains"]["sandbox"]["tests"]["cancellationKillsProcessTree"] = "FAIL"
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("browser.uploadDeclineNoEffect must be PASS" in error for error in errors))
        self.assertTrue(any("sandbox.cancellationKillsProcessTree must be PASS" in error for error in errors))

    def test_rejects_unapproved_environment_and_raw_endpoint_fields(self):
        payload = json.loads(json.dumps(self.payload))
        payload["authorizationConfirmed"] = False
        payload["domains"]["mcp"]["endpoint"] = "http://127.0.0.1:3001/mcp"
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("authorizationConfirmed" in error for error in errors))
        self.assertTrue(any("mcp must contain exactly tests and evidence" in error for error in errors))

    def test_rejects_evidence_path_escape(self):
        payload = json.loads(json.dumps(self.payload))
        payload["domains"]["api"]["evidence"] = ["evidence/../../private.txt"]
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("remain inside evidence" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
