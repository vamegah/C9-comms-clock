#!/usr/bin/env python3
"""Generate and verify the deterministic synthetic CommsClock fixture."""

from __future__ import annotations

import argparse
import hashlib
import json
import tempfile
from pathlib import Path
from typing import Any

import numpy as np

DATASET_ID = "c9-synthetic-2026"
SCHEMA_VERSION = "1.0.0"
FORMULA_VERSION = "1.0.0"
GENERATOR_VERSION = "1.0.0"
CREATED_AT = "2026-01-14T00:00:00Z"
MAP_ZONES = ("River", "TopLane", "BotLane", "MidLane", "BaseUs", "BaseThem")

CALLS = [
    {
        "id": "CALL_FORCE_OBJECTIVE",
        "gold_swing": 1.0,
        "objective_swing": 1.0,
        "risk": 1.4,
        "source": "design",
        "rationale": "High reward objective contest; elevated risk reflects forced fight with enemy tempo.",
        "synthetic": True,
    },
    {
        "id": "CALL_TRADE_SIDE",
        "gold_swing": 0.6,
        "objective_swing": 0.8,
        "risk": 0.7,
        "source": "design",
        "rationale": "Lower-variance cross-map trade; moderate objective yield, low confrontation risk.",
        "synthetic": True,
    },
    {
        "id": "CALL_RESET_SCALE",
        "gold_swing": 0.2,
        "objective_swing": 0.3,
        "risk": 0.4,
        "source": "design",
        "rationale": "Low immediate yield, lowest risk; preserves resources for next objective window.",
        "synthetic": True,
    },
    {
        "id": "CALL_BAIT_AND_COLLAPSE",
        "gold_swing": 1.2,
        "objective_swing": 1.1,
        "risk": 1.9,
        "source": "design",
        "rationale": "Highest upside on a converted bait; highest risk if the bait is not taken.",
        "synthetic": True,
    },
]

PARAMETERS = {
    "formula_version": FORMULA_VERSION,
    "clamp": {
        "gold_denominator": 5000,
        "objective_denominator": 3,
        "alive_denominator": 5,
        "minute_base": 20,
        "minute_span": 20,
    },
    "weights": {"gold": 0.6, "objective": 0.4, "risk": 0.3},
    "risk_escalation": 0.5,
    "gold_escalation_alive": 0.5,
    "gold_escalation_minute": 0.25,
    "source": "design",
    "rationale": "Design-approved normalization, scoring weights, and context multipliers define the synthetic outcome formula.",
    "synthetic": True,
}


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def json_bytes(value: Any) -> bytes:
    return (json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False) + "\n").encode("utf-8")


def canonical_parameter_value(value: Any) -> Any:
    if isinstance(value, dict):
        return {key: canonical_parameter_value(value[key]) for key in sorted(value)}
    if isinstance(value, list):
        return [canonical_parameter_value(item) for item in value]
    return value


def model_sha256(calls: list[dict[str, Any]], parameters: dict[str, Any]) -> str:
    canonical = {
        "calls": sorted(calls, key=lambda call: call["id"]),
        "parameters": canonical_parameter_value(parameters),
        "formula_version": FORMULA_VERSION,
    }
    encoded = json.dumps(canonical, ensure_ascii=False, separators=(",", ":"), allow_nan=False).encode("utf-8")
    return sha256(encoded)


def clamp(value: float, lower: float, upper: float) -> float:
    return max(lower, min(upper, value))


def context_terms(state: dict[str, Any], parameters: dict[str, Any]) -> tuple[float, float, float, float]:
    limits = parameters["clamp"]
    gold = clamp(state["gold_diff"] / limits["gold_denominator"], -1, 1)
    objective = clamp(
        (state["objective_score_us"] - state["objective_score_them"]) / limits["objective_denominator"],
        -1,
        1,
    )
    alive = clamp((state["alive_us"] - state["alive_them"]) / limits["alive_denominator"], -1, 1)
    minute = clamp((state["minute"] - limits["minute_base"]) / limits["minute_span"], 0, 1)
    return gold, objective, alive, minute


def risk_effective(state: dict[str, Any], call: dict[str, Any], parameters: dict[str, Any]) -> float:
    _, _, alive, _ = context_terms(state, parameters)
    return call["risk"] * (1 + parameters["risk_escalation"] * max(0, -alive))


def score_state(state: dict[str, Any], call: dict[str, Any], parameters: dict[str, Any]) -> float:
    _, objective, alive, minute = context_terms(state, parameters)
    gold_effective = call["gold_swing"] * (
        1 + parameters["gold_escalation_alive"] * alive
    ) * (1 + parameters["gold_escalation_minute"] * minute)
    objective_effective = call["objective_swing"] * (1 + parameters["risk_escalation"] * objective)
    risk_effective_value = call["risk"] * (
        1 + parameters["risk_escalation"] * max(0, -alive)
    )
    weights = parameters["weights"]
    return (
        weights["gold"] * gold_effective
        + weights["objective"] * objective_effective
        - weights["risk"] * risk_effective_value
    )


def make_state(index: int, rng: np.random.Generator, calls: list[dict[str, Any]]) -> dict[str, Any]:
    call_options = sorted(call["id"] for call in calls)
    call_by_id = {call["id"]: call for call in calls}
    while True:
        state = {
            "id": f"S-{index:04d}",
            "minute": int(rng.integers(0, 46)),
            "gold_diff": int(rng.integers(-8000, 8001)),
            "objective_score_us": int(rng.integers(0, 4)),
            "objective_score_them": int(rng.integers(0, 4)),
            "map_zone": MAP_ZONES[int(rng.integers(0, len(MAP_ZONES)))],
            "alive_us": int(rng.integers(1, 6)),
            "alive_them": int(rng.integers(1, 6)),
            "call_options": call_options,
            "synthetic": True,
        }
        scores = {
            call_id: score_state(state, call_by_id[call_id], PARAMETERS)
            for call_id in call_options
        }
        ordered_values = sorted(scores.values())
        baseline_value = (ordered_values[1] + ordered_values[2]) / 2
        if sum(abs(value - baseline_value) > 1e-9 for value in scores.values()) < 3:
            continue

        closest_distance = min(abs(value - baseline_value) for value in scores.values())
        closest_calls = [
            call_by_id[call_id]
            for call_id, value in scores.items()
            if abs(abs(value - baseline_value) - closest_distance) <= 1e-9
        ]
        median_call = min(
            closest_calls,
            key=lambda call: (risk_effective(state, call, PARAMETERS), call["id"]),
        )["id"]
        state["baseline"] = {"value": baseline_value, "median_call": median_call}
        state["scores"] = scores
        return state


def generate(seed: int, project: str, fixture_dir: Path) -> list[Path]:
    del project  # Accepted for the cross-project generator contract.
    data_dir = fixture_dir.parent
    fixture_dir.mkdir(parents=True, exist_ok=True)
    data_dir.mkdir(parents=True, exist_ok=True)

    calls_path = data_dir / "calls.json"
    parameters_path = data_dir / "parameters.json"
    calls_path.write_bytes(json_bytes(CALLS))
    parameters_path.write_bytes(json_bytes(PARAMETERS))

    model_hash = model_sha256(CALLS, PARAMETERS)
    rng = np.random.Generator(np.random.PCG64(seed))
    states = [make_state(index, rng, CALLS) for index in range(1, 121)]
    generator_hash = sha256(Path(__file__).read_bytes())
    states_document = {
        "dataset_id": DATASET_ID,
        "schema_version": SCHEMA_VERSION,
        "generator_version": GENERATOR_VERSION,
        "generator_sha256": generator_hash,
        "seed": seed,
        "synthetic": True,
        "source": "generated",
        "n": len(states),
        "created_at": CREATED_AT,
        "model_sha256": model_hash,
        "formula_version": FORMULA_VERSION,
        "states": states,
    }
    states_path = fixture_dir / "states.json"
    states_path.write_bytes(json_bytes(states_document))

    manifest = {
        "files": [
            {
                "path": "states.json",
                "sha256": sha256(states_path.read_bytes()),
                "row_count": len(states),
                "schema_version": SCHEMA_VERSION,
            },
            {
                "path": "../calls.json",
                "sha256": sha256(calls_path.read_bytes()),
                "row_count": len(CALLS),
            },
            {
                "path": "../parameters.json",
                "sha256": sha256(parameters_path.read_bytes()),
                "row_count": 1,
            },
        ],
        "dataset_id": DATASET_ID,
        "generator_sha256": generator_hash,
        "seed": seed,
        "synthetic": True,
        "created_at": CREATED_AT,
    }
    manifest_path = fixture_dir / "manifest.json"
    manifest_path.write_bytes(json_bytes(manifest))
    return [states_path, manifest_path, calls_path, parameters_path]


def verify(seed: int, project: str, fixture_dir: Path) -> bool:
    with tempfile.TemporaryDirectory(prefix="c9-fixture-verify-") as temporary_directory:
        temporary_fixture_dir = Path(temporary_directory) / "data" / "fixtures"
        generated_paths = generate(seed, project, temporary_fixture_dir)
        committed_paths = [
            fixture_dir / "states.json",
            fixture_dir / "manifest.json",
            fixture_dir.parent / "calls.json",
            fixture_dir.parent / "parameters.json",
        ]
        return all(
            committed.exists() and committed.read_bytes() == generated.read_bytes()
            for committed, generated in zip(committed_paths, generated_paths, strict=True)
        )


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--seed", type=int, default=20260101)
    parser.add_argument("--project", default="commsclock")
    parser.add_argument("--out", type=Path, default=Path("data/fixtures/"))
    parser.add_argument("--verify", action="store_true")
    args = parser.parse_args()
    fixture_dir = args.out if args.out.is_absolute() else Path.cwd() / args.out

    if args.verify:
        if not verify(args.seed, args.project, fixture_dir):
            print("Fixture verification failed: generated bytes differ from committed artifacts.")
            return 1
        print("Fixture verification passed.")
        return 0

    generated_paths = generate(args.seed, args.project, fixture_dir)
    print(f"Generated {len(generated_paths)} deterministic fixture artifacts.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())