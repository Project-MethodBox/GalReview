#!/usr/bin/env python3
"""GalReview FSRS profile v1 - independent reference implementation.

This file is the *reference* side of the parity check described in
docs/parity-fsrs.md. It is written from the published FSRS-4.5 equations and
is deliberately independent of the C# implementation in
backend/KnowledgeService/KnowledgeService.Domain/Mastery/FsrsScheduler.cs.

It regenerates:
  - docs/fsrs-parity-fixture.json            (human readable golden data)
  - backend/KnowledgeService/KnowledgeService.Tests/Fixtures/FsrsParityFixtures.cs
                                                    (xUnit golden data)

Run:  python scripts/fsrs-reference/fsrs_reference.py
"""
from __future__ import annotations

import json
import math
import os
from dataclasses import dataclass
from datetime import datetime, timedelta, timezone

DECAY = -0.5
FACTOR = 19.0 / 81.0
MIN_STABILITY = 0.1
MIN_RETENTION = 0.8
MAX_RETENTION = 0.97
DEFAULT_RETENTION = 0.9
MAX_INTERVAL_DAYS = 36500.0

WEIGHTS = [
    0.40255, 1.18385, 3.173, 15.69105,
    7.1949, 0.5345,
    1.4604, 0.0046,
    1.54575, 0.1192, 1.01925,
    1.9395, 0.11, 0.29605, 2.2698,
    0.2315, 2.9898,
    0.51655, 0.6621,
]

STEP_AGAIN = 10.0 / 1440.0
STEP_HARD = 1.0
STEP_GOOD = 1.0
STEP_EASY = 4.0

STATE_LEARNING = "Learning"
STATE_REVIEW = "Review"
STATE_RELEARNING = "Relearning"

GRADE_AGAIN, GRADE_HARD, GRADE_GOOD, GRADE_EASY = 1, 2, 3, 4
GRADE_NAMES = {GRADE_AGAIN: "Again", GRADE_HARD: "Hard", GRADE_GOOD: "Good", GRADE_EASY: "Easy"}


def step_days(grade: int) -> float:
    return {GRADE_AGAIN: STEP_AGAIN, GRADE_HARD: STEP_HARD,
            GRADE_GOOD: STEP_GOOD, GRADE_EASY: STEP_EASY}[grade]


def clamp(value: float, low: float, high: float) -> float:
    return max(low, min(high, value))


def initial_difficulty(grade: int) -> float:
    return clamp(WEIGHTS[4] - math.exp(WEIGHTS[5] * (grade - 1)) + 1.0, 1.0, 10.0)


def initial_stability(grade: int) -> float:
    return WEIGHTS[grade - 1]


def retrievability(elapsed_days: float, stability: float) -> float:
    if stability <= 0:
        return 0.0
    return (1.0 + FACTOR * max(0.0, elapsed_days) / stability) ** DECAY


def interval_for_retention(stability: float, retention: float) -> float:
    retention = clamp(retention, MIN_RETENTION, MAX_RETENTION)
    raw = stability / FACTOR * (retention ** (1.0 / DECAY) - 1.0)
    return clamp(raw, 1.0, MAX_INTERVAL_DAYS)


def next_difficulty(difficulty: float, grade: int) -> float:
    damped = difficulty + (-WEIGHTS[6] * (grade - 3)) * (10.0 - difficulty) / 9.0
    reverted = WEIGHTS[7] * initial_difficulty(4) + (1.0 - WEIGHTS[7]) * damped
    return clamp(reverted, 1.0, 10.0)


def stability_after_success(stability: float, difficulty: float,
                            retrievability_at_review: float, grade: int) -> float:
    hard_penalty = WEIGHTS[15] if grade == GRADE_HARD else 1.0
    easy_bonus = WEIGHTS[16] if grade == GRADE_EASY else 1.0
    growth = (1.0 + math.exp(WEIGHTS[8]) * (11.0 - difficulty)
              * stability ** (-WEIGHTS[9])
              * (math.exp((1.0 - retrievability_at_review) * WEIGHTS[10]) - 1.0)
              * hard_penalty * easy_bonus)
    return max(MIN_STABILITY, stability * growth)


def stability_after_lapse(stability: float, difficulty: float,
                           retrievability_at_review: float) -> float:
    value = (WEIGHTS[11] * difficulty ** (-WEIGHTS[12])
             * ((stability + 1.0) ** WEIGHTS[13] - 1.0)
             * math.exp(WEIGHTS[14] * (1.0 - retrievability_at_review)))
    return max(MIN_STABILITY, value)


@dataclass(frozen=True)
class Card:
    stability: float
    difficulty: float
    state: str
    due: datetime
    last_review: datetime | None
    reps: int
    lapses: int


@dataclass(frozen=True)
class ReviewLog:
    rating: int | None
    stability: float
    difficulty: float
    state: str
    due: datetime
    elapsed_days: float
    retrievability: float
    interval_days: float
    desired_retention: float
    migrated: bool
    scheduled_adjust: bool
    reason: str


def review(card: Card, grade: int, now: datetime,
           retention: float = DEFAULT_RETENTION) -> tuple:
    retention = clamp(retention, MIN_RETENTION, MAX_RETENTION)
    if card.last_review is None:
        elapsed = 0.0
        retrievable = 0.0
        stability = initial_stability(grade)
        difficulty = initial_difficulty(grade)
        state = STATE_RELEARNING if grade == GRADE_AGAIN else STATE_LEARNING
        reps = 0 if grade == GRADE_AGAIN else 1
        lapses = 1 if grade == GRADE_AGAIN else 0
        interval = step_days(grade)
    else:
        elapsed = max(0.0, (now - card.last_review).total_seconds() / 86400.0)
        retrievable = retrievability(elapsed, card.stability)
        short_term = elapsed < 1.0 and card.state in (STATE_LEARNING, STATE_RELEARNING)
        if short_term:
            stability = max(MIN_STABILITY, card.stability * math.exp(WEIGHTS[17] * (grade - 3)))
            difficulty = clamp(card.difficulty + (-WEIGHTS[6] * (grade - 3))
                               * (10.0 - card.difficulty) / 9.0, 1.0, 10.0)
            state = STATE_RELEARNING if grade == GRADE_AGAIN else card.state
            reps = card.reps + (1 if grade >= GRADE_HARD else 0)
            lapses = card.lapses + (1 if grade == GRADE_AGAIN else 0)
            interval = step_days(grade)
        else:
            difficulty = next_difficulty(card.difficulty, grade)
            if grade == GRADE_AGAIN:
                stability = stability_after_lapse(card.stability, difficulty, retrievable)
                state = STATE_RELEARNING
                reps = card.reps
                lapses = card.lapses + 1
                interval = step_days(GRADE_AGAIN)
            else:
                stability = stability_after_success(card.stability, difficulty, retrievable, grade)
                state = STATE_REVIEW
                reps = card.reps + 1
                lapses = card.lapses
                interval = interval_for_retention(stability, retention)

    due = now + timedelta(days=interval)
    updated = Card(stability, difficulty, state, due, now, reps, lapses)
    log = ReviewLog(grade, stability, difficulty, state, due, elapsed,
                    retrievable, interval, retention, False, False,
                    "FSRS:" + GRADE_NAMES[grade])
    return updated, log


def migrate_from_sm2(interval_days: int, easiness_factor: float, repetitions: int,
                      lapses: int, due: datetime, last_review) -> Card:
    stability = max(MIN_STABILITY, float(interval_days))
    difficulty = clamp(11.0 / 2.0 - easiness_factor, 1.0, 10.0)
    state = STATE_REVIEW if repetitions > 0 else STATE_LEARNING
    return Card(stability, difficulty, state, due, last_review, repetitions, lapses)


EPOCH = datetime(2026, 1, 5, 8, 0, 0, tzinfo=timezone.utc)

GOLDEN_CARDS = [
    ("new-card", 0.0, 0.0, STATE_LEARNING, 0.0, None, 0, 0),
    ("day1-good", 1.0, 3.0, STATE_LEARNING, 0.0, 1.0, 1, 0),
    ("day6-good", 6.0, 3.0, STATE_REVIEW, 0.0, 6.0, 2, 0),
    ("stable-30d", 30.0, 4.5, STATE_REVIEW, 0.0, 30.0, 6, 0),
    ("stable-120d", 120.0, 6.2, STATE_REVIEW, 0.0, 120.0, 12, 1),
    ("lapsed", 20.0, 7.5, STATE_REVIEW, 0.0, 45.0, 8, 3),
    ("relearning", 0.5, 8.0, STATE_RELEARNING, 0.0, 0.2, 3, 2),
    ("easy-card", 60.0, 2.5, STATE_REVIEW, 0.0, 60.0, 9, 0),
    ("high-difficulty", 15.0, 9.5, STATE_REVIEW, 0.0, 15.0, 5, 4),
    ("overdue", 10.0, 5.0, STATE_REVIEW, -7.0, 24.0, 7, 1),
]

MIGRATION_CASES = [
    (0, 2.5, 0, 0, 0.1, 3.0, STATE_LEARNING),
    (1, 2.5, 1, 0, 1.0, 3.0, STATE_REVIEW),
    (6, 2.6, 2, 0, 6.0, 2.9, STATE_REVIEW),
    (15, 2.5, 4, 0, 15.0, 3.0, STATE_REVIEW),
    (30, 2.36, 6, 1, 30.0, 3.14, STATE_REVIEW),
    (60, 2.7, 9, 0, 60.0, 2.8, STATE_REVIEW),
    (120, 2.22, 12, 2, 120.0, 3.28, STATE_REVIEW),
    (365, 2.5, 20, 0, 365.0, 3.0, STATE_REVIEW),
    (10, 1.3, 3, 5, 10.0, 4.2, STATE_REVIEW),
    (7, 1.95, 2, 1, 7.0, 3.55, STATE_REVIEW),
]


def build_fixture() -> dict:
    cases = []
    for name, stability, difficulty, state, due_days, last_review_days, reps, lapses in GOLDEN_CARDS:
        last_review = None if last_review_days is None else EPOCH - timedelta(days=last_review_days)
        due = EPOCH + timedelta(days=due_days)
        card = Card(stability, difficulty, state, due, last_review, reps, lapses)
        for grade in (GRADE_AGAIN, GRADE_HARD, GRADE_GOOD, GRADE_EASY):
            current = card
            steps = []
            for step in range(3):
                now = EPOCH if step == 0 else current.due
                current, log = review(current, grade, now, DEFAULT_RETENTION)
                steps.append({
                    "step": step + 1,
                    "reviewedAt": now.isoformat().replace("+00:00", "Z"),
                    "rating": log.rating,
                    "stability": round(log.stability, 6),
                    "difficulty": round(log.difficulty, 6),
                    "state": log.state,
                    "elapsedDays": round(log.elapsed_days, 6),
                    "retrievability": round(log.retrievability, 6),
                    "intervalDays": round(log.interval_days, 6),
                    "due": log.due.isoformat().replace("+00:00", "Z"),
                })
            cases.append({
                "card": name,
                "rating": GRADE_NAMES[grade],
                "initial": {
                    "stability": round(stability, 6),
                    "difficulty": round(difficulty, 6),
                    "state": state,
                    "due": due.isoformat().replace("+00:00", "Z"),
                    "lastReview": None if last_review is None else last_review.isoformat().replace("+00:00", "Z"),
                    "reps": reps,
                    "lapses": lapses,
                },
                "steps": steps,
            })
    return {
        "profile": "fsrs-profile-v1",
        "generatedBy": "scripts/fsrs-reference/fsrs_reference.py",
        "epoch": EPOCH.isoformat().replace("+00:00", "Z"),
        "desiredRetention": DEFAULT_RETENTION,
        "weights": WEIGHTS,
        "cases": cases,
        "migrationCases": [
            {
                "intervalDays": m[0], "easinessFactor": m[1], "repetitions": m[2], "lapses": m[3],
                "expectedStability": m[4], "expectedDifficulty": m[5], "expectedState": m[6],
            }
            for m in MIGRATION_CASES
        ],
    }


def csharp_number(value: float) -> str:
    text = repr(round(value, 6))
    if text.endswith(".0"):
        text = text[:-2]
    return text


def main() -> None:
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    fixture = build_fixture()

    fixture_path = os.path.join(root, "docs", "fsrs-parity-fixture.json")
    with open(fixture_path, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(fixture, handle, ensure_ascii=False, indent=2)
        handle.write("\n")

    lines = [
        "// <auto-generated>",
        "//   Generated by scripts/fsrs-reference/fsrs_reference.py - DO NOT EDIT BY HAND.",
        "//   Regenerate with:  python scripts/fsrs-reference/fsrs_reference.py",
        "//   Profile: fsrs-profile-v1   Epoch: " + fixture["epoch"],
        "// </auto-generated>",
        "",
        "namespace KnowledgeService.Tests.Fixtures;",
        "",
        "/// <summary>",
        "// Golden FSRS values produced by the independent Python reference implementation.",
        "// The xUnit parity test asserts the C# scheduler matches these within 0.01 day.",
        "// </summary>",
        "internal static class FsrsParityFixtures",
        "{",
        "    internal const string Profile = \"fsrs-profile-v1\";",
        "    internal const string Epoch = \"" + fixture["epoch"] + "\";",
        "    internal const double DesiredRetention = " + csharp_number(fixture["desiredRetention"]) + ";",
        "",
    ]
    for case in fixture["cases"]:
        initial = case["initial"]
        var = "Parity_" + case["card"].replace("-", "_") + "_" + case["rating"]
        lines.append("    internal static readonly FsrsParityCase " + var + " = new(")
        lines.append("        \"" + case["card"] + "\",")
        lines.append("        \"" + case["rating"] + "\",")
        lines.append("        " + csharp_number(initial["stability"]) + ",")
        lines.append("        " + csharp_number(initial["difficulty"]) + ",")
        lines.append("        \"" + initial["state"] + "\",")
        lines.append("        \"" + initial["due"] + "\",")
        lines.append("        " + ("null" if initial["lastReview"] is None else "\"" + initial["lastReview"] + "\"") + ",")
        lines.append("        " + str(initial["reps"]) + ",")
        lines.append("        " + str(initial["lapses"]) + ",")
        lines.append("        new FsrsParityStep[]")
        lines.append("        {")
        for step in case["steps"]:
            lines.append("            new(")
            lines.append("                \"" + step["reviewedAt"] + "\",")
            lines.append("                " + str(step["rating"]) + ",")
            lines.append("                " + csharp_number(step["stability"]) + ",")
            lines.append("                " + csharp_number(step["difficulty"]) + ",")
            lines.append("                \"" + step["state"] + "\",")
            lines.append("                " + csharp_number(step["elapsedDays"]) + ",")
            lines.append("                " + csharp_number(step["retrievability"]) + ",")
            lines.append("                " + csharp_number(step["intervalDays"]) + ",")
            lines.append("                \"" + step["due"] + "\"),")
        lines.append("        });")
        lines.append("")
    lines.append("    internal static readonly FsrsParityCase[] All = new[]")
    lines.append("    {")
    for case in fixture["cases"]:
        var = "Parity_" + case["card"].replace("-", "_") + "_" + case["rating"]
        lines.append("        " + var + ",")
    lines.append("    };")
    lines.append("")
    lines.append("    internal static readonly FsrsMigrationCase[] Migrations = new FsrsMigrationCase[]")
    lines.append("    {")
    for m in fixture["migrationCases"]:
        lines.append("        new(")
        lines.append("            " + str(m["intervalDays"]) + ",")
        lines.append("            " + csharp_number(m["easinessFactor"]) + ",")
        lines.append("            " + str(m["repetitions"]) + ",")
        lines.append("            " + str(m["lapses"]) + ",")
        lines.append("            " + csharp_number(m["expectedStability"]) + ",")
        lines.append("            " + csharp_number(m["expectedDifficulty"]) + ",")
        lines.append("            \"" + m["expectedState"] + "\"),")
    lines.append("    };")
    lines.append("}")
    lines.append("")

    cs_path = os.path.join(root, "backend", "KnowledgeService", "KnowledgeService.Tests",
                           "Fixtures", "FsrsParityFixtures.cs")
    with open(cs_path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\n".join(lines))

    print("cards:", len(GOLDEN_CARDS), "cases:", len(fixture["cases"]))
    print("wrote", fixture_path)
    print("wrote", cs_path)
    for case in fixture["cases"][:6]:
        step = case["steps"][0]
        print(" ", case["card"], case["rating"], "S=%.4f D=%.4f I=%.4f" % (step["stability"], step["difficulty"], step["intervalDays"]))


if __name__ == "__main__":
    main()
