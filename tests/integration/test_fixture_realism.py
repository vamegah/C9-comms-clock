import hashlib
import json
import re
import subprocess
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))

import generate_fixture


class FixtureRealismTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.data_dir = ROOT / "data"
        cls.fixture_dir = cls.data_dir / "fixtures"
        cls.states_document = json.loads((cls.fixture_dir / "states.json").read_text(encoding="utf-8"))
        cls.calls = json.loads((cls.data_dir / "calls.json").read_text(encoding="utf-8"))
        cls.parameters = json.loads((cls.data_dir / "parameters.json").read_text(encoding="utf-8"))

    def test_committed_fixture_meets_realism_contract(self):
        self.assertEqual("c9-synthetic-2026", self.states_document["dataset_id"])
        self.assertEqual(120, self.states_document["n"])
        self.assertIs(self.states_document["synthetic"], True)
        self.assertEqual(120, len(self.states_document["states"]))

        permitted_zones = {"River", "TopLane", "BotLane", "MidLane", "BaseUs", "BaseThem"}
        allowed_calls = sorted(call["id"] for call in self.calls)
        for state in self.states_document["states"]:
            self.assertIs(state["synthetic"], True)
            self.assertEqual(4, len(state["call_options"]))
            self.assertEqual(allowed_calls, state["call_options"])
            self.assertIn(state["map_zone"], permitted_zones)

            values = [state["scores"][call_id] for call_id in allowed_calls]
            ordered = sorted(values)
            expected_baseline = (ordered[1] + ordered[2]) / 2
            self.assertAlmostEqual(expected_baseline, state["baseline"]["value"], places=12)
            self.assertGreaterEqual(
                sum(abs(value - expected_baseline) > 1e-9 for value in values),
                3,
            )

            candidates = []
            alive_delta = max(-1, min(1, (state["alive_us"] - state["alive_them"]) / 5))
            risk_multiplier = 1 + 0.5 * max(0, -alive_delta)
            for call in self.calls:
                value = state["scores"][call["id"]]
                candidates.append((
                    abs(value - expected_baseline),
                    call["risk"] * risk_multiplier,
                    call["id"],
                ))
            minimum_distance = min(candidate[0] for candidate in candidates)
            closest = [candidate for candidate in candidates if abs(candidate[0] - minimum_distance) <= 1e-9]
            expected_median = min(closest, key=lambda candidate: (candidate[1], candidate[2]))[2]
            self.assertEqual(expected_median, state["baseline"]["median_call"])

        for call in self.calls:
            self.assertEqual("design", call["source"])
            self.assertTrue(call["rationale"].strip())
            self.assertIs(call["synthetic"], True)
        self.assertEqual("design", self.parameters["source"])
        self.assertTrue(self.parameters["rationale"].strip())
        self.assertIs(self.parameters["synthetic"], True)

    def test_data_contains_only_approved_labels_and_design_text(self):
        approved_strings = {
            "dataset_id", "schema_version", "generator_version", "generator_sha256", "seed", "synthetic",
            "source", "n", "created_at", "model_sha256", "formula_version", "states", "id", "minute",
            "gold_diff", "objective_score_us", "objective_score_them", "map_zone", "alive_us", "alive_them",
            "call_options", "baseline", "value", "median_call", "scores", "gold_swing", "objective_swing",
            "risk", "rationale", "clamp", "gold_denominator", "objective_denominator", "alive_denominator",
            "minute_base", "minute_span", "weights", "gold", "objective", "risk_escalation",
            "gold_escalation_alive", "gold_escalation_minute", "c9-synthetic-2026", "1.0.0", "generated",
            "design", "2026-01-14T00:00:00Z", "CALL_FORCE_OBJECTIVE", "CALL_TRADE_SIDE", "CALL_RESET_SCALE",
            "CALL_BAIT_AND_COLLAPSE", "River", "TopLane", "BotLane", "MidLane", "BaseUs", "BaseThem",
            "High reward objective contest; elevated risk reflects forced fight with enemy tempo.",
            "Lower-variance cross-map trade; moderate objective yield, low confrontation risk.",
            "Low immediate yield, lowest risk; preserves resources for next objective window.",
            "Highest upside on a converted bait; highest risk if the bait is not taken.",
            "Design-approved normalization, scoring weights, and context multipliers define the synthetic outcome formula.",
        }

        def strings(value):
            if isinstance(value, dict):
                for key, child in value.items():
                    yield key
                    yield from strings(child)
            elif isinstance(value, list):
                for child in value:
                    yield from strings(child)
            elif isinstance(value, str):
                yield value

        documents = (self.states_document, self.calls, self.parameters)
        unapproved = [
            value
            for document in documents
            for value in strings(document)
            if value not in approved_strings
            and not re.fullmatch(r"S-\d{4}", value)
            and not re.fullmatch(r"[0-9a-f]{64}", value)
        ]
        self.assertEqual([], unapproved)

    def test_formula_is_deterministic_for_one_hundred_runs(self):
        state = self.states_document["states"][0]
        call = next(item for item in self.calls if item["id"] == state["call_options"][0])
        hashes = {
            hashlib.sha256(
                repr(generate_fixture.score_state(state, call, self.parameters)).encode("ascii")
            ).hexdigest()
            for _ in range(100)
        }
        self.assertEqual(1, len(hashes))

    def test_generator_verifies_committed_artifacts(self):
        result = subprocess.run(
            [sys.executable, str(ROOT / "scripts" / "generate_fixture.py"), "--verify"],
            cwd=ROOT,
            check=False,
            capture_output=True,
            text=True,
        )
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()