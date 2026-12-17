# AGENTS.md — Rules for AI coding assistants

Şalter is a WPF (C# 7.3, .NET Framework 4.6.1) desktop application that monitors an ATEN PDU (power distribution unit)
over SNMP and switches its 16 outlets on and off. Product owner: Ali Bedir (writes in Turkish). Repository:
`alibedr/Salter`. Sister project with the same working style: `alibedr/Vision`.

This file holds the project rules for any AI assistant. Details live in [`docs/`](docs/README.md); if this file and
`docs/` ever disagree, `docs/` and the code win — then fix this file. Claude Code also reads [`CLAUDE.md`](CLAUDE.md).

## Before you change anything

1. Read [`docs/architecture.md`](docs/architecture.md) for the layer you touch, and [`docs/snmp.md`](docs/snmp.md) for
   anything that talks to the device.
2. Check [`docs/decisions.md`](docs/decisions.md) so you do not re-propose something already decided or rejected.
3. If the product owner asked to discuss first ("önce konuşalım", "direkt başlama"), or the change adds UI or touches
   architecture: **propose a plan and wait for approval. Do not write code yet.**

## Non-negotiable technical rules

- **No third-party dependency** without the product owner's approval (decision D1): the exe must run from a copied
  folder on closed networks. SNMP, MVVM helpers, theme and logging are our own code.
- OIDs, scales and control values live in settings (`OidMap`, `AppSettings`), never hard-coded in logic. A wrong OID
  must be fixable from the Settings page without rebuilding.
- UI and SNMP stay separate: views → view models → services → SNMP. Views never call SNMP; services never touch WPF.
- No control is touched from a background thread. `PduPoller` raises events on the thread pool; view models marshal
  with their `Dispatcher`.
- Every network call is async with a `CancellationToken`; the UI thread never waits on the network.
- Error isolation: a value that cannot be read leaves only its own field empty ("—"); other outlets keep working.
- Expected failures come back as results (`OpResult`) or `SnmpException` with a Turkish message; never crash the UI.
- Destructive actions (outlet off, reboot, SET from diagnostics) ask for confirmation with the safe choice ("Vazgeç")
  focused.
- UI text, messages, logs, comments, commit messages and user documents are **Turkish**; identifiers are English.
- New `.cs` / `.xaml` files must be added to `Salter.csproj` (or `SalterTests/SalterTests.csproj`): old-style projects
  do not pick up files automatically.

## Definition of done for a change

1. Implemented on a branch from `main` (never on `main`), without unrelated refactoring.
2. Tests added or updated in `SalterTests` (regression test for every bug) — [`docs/testing.md`](docs/testing.md).
3. CI green on the branch (build + all tests). Report the CI summary line; never claim a result CI did not produce.
4. Documentation updated in the same branch where affected (`README.md`, `docs/`, `release/SurumNotlari.md`).
   Before merging a code change: refresh `release/Salter/` from the branch build (the unzipped `Salter.zip`) and
   update `release/SurumNotlari.md`. The repository's `release/` folder always holds the current release, like Vision.
5. Version: every merge to `main` raises it, **but ask first** — propose a number (minor for features, patch for a
   bug fix), then set exactly the number the product owner approves in `AppInfo.cs`.
6. Branch build (`Salter.zip` from the `build-<branch>` pre-release) handed to the product owner with what to test.

## Merging and releasing

- Merge **only** when the product owner explicitly approves ("mergeleyebiliriz").
- CI on `main` publishes `v<version>` and removes older releases. Never re-use a version number.
