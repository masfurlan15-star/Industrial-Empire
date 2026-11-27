---
name: operational-learning
description: >-
  Capture real engineering errors, proven root causes, verified fixes, and
  automated prevention checks into docs/development/OPERATIONAL_LEARNING.md.
  Use after resolving any non-trivial build, tooling, Godot, .NET, or test failure.
---

# Operational Learning Protocol

Industrial Empire uses evidence-based operational learning (never model fine-tuning or guesswork).

## When to Trigger
- Any non-trivial toolchain, MSBuild, Godot .NET, serialization, determinism, or test failure.
- Any environment quirk (e.g., Windows PowerShell 5.1 behavior, .NET SDK 10 template defaults) that could recur in future milestones.

## Procedure
1. Reproduce the failure with an exact command and observe the raw error output.
2. Identify the **proven** root cause (never log unverified speculation).
3. Apply the minimal fix and add or update an automated check (unit test, integration test, or script guard) to prevent recurrence.
4. Append a concise entry to `docs/development/OPERATIONAL_LEARNING.md` using fields:
   - `ID` (`OL-NNN`), `Date`, `Milestone`
   - `Symptom`
   - `Verified Root Cause`
   - `Fix Applied`
   - `Prevention Mechanism` (exact script or test path)
   - `Reusable Rule`
5. Update a skill or automation script only if it concretely saves future work.
