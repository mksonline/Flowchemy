---
name: iteration-run
description: Plan and build an iteration one milestone at a time, following the iteration protocol.
argument-hint: "[iteration number] [milestone, e.g. M2]"
disable-model-invocation: true
---
# Run an iteration

Arguments: $ARGUMENTS
Iteration number N (default: the iteration marked In progress, else the latest Planned) and an optional milestone (default: the first one not done).

## 0. Load context economically
- `docs/iteration/README.md`: protocol, revisit mode and the index (the condensed history of every iteration).
- `docs/iteration/iteration_N_*.md`: the whole file, including "Owner decisions" and the progress log.
- The previous iteration: only its **Outcome** and **Follow-ups**.
- Other docs only as the work needs them. If the index says `Revisit mode: full`, read every iteration doc in full instead.

## 1. Revisit (first session of the iteration only)
- Ask the `architecture-reviewer` subagent for a consolidation review limited to the previous iteration's follow-ups and the code this iteration will touch. Ask for ≤ 25 lines: duplication to move into base classes or helpers, boilerplate to update, dead code, stale docs.
- Do the refactors worth doing now first, as behaviour-preserving changes with tests green, in their own commit (`refactor: …`). Log the rest under the iteration's "Revisit and refactor".
- If a refactor changes what an older iteration doc describes, add a dated line under that doc's **Amendments**.

## 2. Plan (first session, or when the plan is missing)
- Confirm or refine the milestones. For each: deliverable, demo step, tests, projects touched, Core changes and why.
- Present the plan and wait for the owner's go-ahead (unless they already said go). Then set status **In progress** in the doc and the index, and create the branch `iteration/N-<slug>` if it doesn't exist.

## 3. Build the milestone
- Small steps, code and tests together; inner loop with quiet builds and filtered test runs.
- Follow `CLAUDE.md`; area rules in `.claude/rules/` load automatically.
- Finish with `dotnet run scripts/check.cs` (before it exists: full build plus full test run): all green, gates met.
- Run the milestone's demo step yourself where possible (start the app in the background, exercise the page or endpoint, stop it).
- Commit: `feat(<area>): <milestone summary> (iteration N, M<x>)`.

## 4. Hand-off
- Append one line to the progress log: date · milestone · what changed · demo result · next step. Tick the milestone.
- Tell the owner what to demo and how, anything that needs their decision, and the next command: `/clear` then `/iteration-run N M<next>`, or after the last milestone `/audit` then `/iteration-close N`.
