---
paths:
  - "docs/**/*.md"
  - "README.md"
  - "CONTRIBUTING.md"
---
# Documentation rules
- Living docs describe the current state, in the present tense, and stay short: people and Claude both read them (tokens).
- `docs/PRINCIPLES.md` belongs to the owner. Propose changes; don't make them unasked.
- Closed iteration docs never change except dated lines under **Amendments**.
- Keep the index in `docs/iteration/README.md` in sync whenever an iteration's status or summary changes.
- New decisions get the next `DEC-NNN` id in `docs/DECISIONS.md`; superseded entries are marked, never deleted.
- Code samples in `docs/WIDGET_GUIDE.md` must match the current API: copy them from real code or tests.
