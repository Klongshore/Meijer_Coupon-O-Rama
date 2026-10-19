# Meijer_Coupon-O-Rama

## Agent skills

### Issue tracker

Issues live in GitHub Issues on Klongshore/Meijer_Coupon-O-Rama, managed with the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Uses the five default labels: needs-triage, needs-info, ready-for-agent, ready-for-human, wontfix. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `CONTEXT.md` plus `docs/adr/` at the repo root. See `docs/agents/domain.md`.

## Pull requests

Never squash-merge or rebase-merge. Always merge PRs with a merge commit (`merge_method: merge` / `gh pr merge --merge`) so every individual commit stays in `main`'s history.
