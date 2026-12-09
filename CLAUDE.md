# CLAUDE.md

Instructions for Claude in this repository. The shared project rules are in [`AGENTS.md`](AGENTS.md) — **read it
first**; it is the single source for workflow, testing, documentation, versioning and merge rules. This file only adds
what is specific to working as Claude here.

Documentation index: [`docs/README.md`](docs/README.md).

## Read before implementing

| Task | Read |
|---|---|
| Any change | `AGENTS.md`, [`docs/architecture.md`](docs/architecture.md), [`docs/decisions.md`](docs/decisions.md) |
| Device communication, OIDs, outlet control | [`docs/snmp.md`](docs/snmp.md) |
| UI, theme, new screens | [`docs/ui.md`](docs/ui.md) |
| Tests | [`docs/testing.md`](docs/testing.md) |
| Build, release, versions | [`docs/build-and-release.md`](docs/build-and-release.md) |

## Working with the product owner

- Reply in **Turkish**, plainly and briefly. Explain what changed, the CI test result, what to test, and what is not
  verified on the real PDU.
- If asked to discuss first ("önce konuşalım", "direkt başlama"): analyse and propose, no code.
- Prefer fewer buttons; propose UI additions before building them. For visual changes, a design mock-up first is
  welcome (the first version was designed on a canvas before coding).
- Merge only after explicit approval. An approval to *add* something is not an approval to *merge* it.
- Before every merge, ask which version number to use (propose one); change `AppInfo.cs` only to the approved number.

## Environment facts (Claude session)

- Linux container, **no .NET Framework / WPF toolchain**: code cannot be compiled or tested locally. Push and use CI
  (`.github/workflows/build-exe.yml`); wait for the run and read its log (`N test, N geçti, 0 kaldı`).
- Doc-only commits do not trigger CI (`paths-ignore: **.md, docs/**`): `gh workflow run build-exe.yml --ref <branch>`
  if a build is needed.
- Use the REST API via `gh api` (GraphQL calls have failed with 403 in these sessions):
  - runs: `gh api "repos/alibedr/Salter/actions/runs?branch=<b>&per_page=1"`
  - failed step log: `gh api repos/alibedr/Salter/actions/jobs/<job-id>/logs`
  - release asset: `gh api -H "Accept: application/octet-stream" repos/alibedr/Salter/releases/assets/<id> > Salter.zip`
  - open a PR: `gh api -X POST repos/alibedr/Salter/pulls --input pr.json` (UTF-8, Turkish text kept)
- Working-tree line endings are CRLF for `*.cs`, `*.xaml`, `*.md`, `*.csproj`, `*.json`, `*.xml` (`.gitattributes`).
- When generating C# with Python, a `\n` meant for a C# string must be written as `\\n` in the Python source.
- Language level is C# 7.3: no switch expressions, `using var`, `??=`, nullable reference types, ranges or tuples
  (`System.ValueTuple` is not in .NET 4.6.1 without a package).
- XAML: a `Run` bound to a read-only property needs `Mode=OneWay`; a binding `StringFormat` with `{0}` must be quoted
  (`StringFormat='Çıkış {0}'`).
- Commit messages: Turkish subject + body, ending with the attribution lines the session requires. PR bodies: "Özet"
  and "Test" sections, ending with the session's attribution lines.

## Delivering builds

After CI is green on a branch, download `Salter.zip` from the `build-<branch>` pre-release and send it to the product
owner as a file, with a short Turkish summary of what to test (simulator first, then the real PDU).
