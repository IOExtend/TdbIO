# AGENTS.md — TdbIO

## Start here

- Read [CONTRIBUTING.md](CONTRIBUTING.md), [README.md](README.md) and the relevant documentation in [docs/](docs/). Check the current branch, working tree and existing issues/PRs before changing code. Keep changes focused; discuss large changes first. Do not overwrite unrelated work.
- TdbIO reads Tekla Structures files without vendor software. The native engine and JSON output are in `src/TdbIO`; `src/TdbIO.Scene` converts to IOScene; `src/TdbIO.Cli` handles commands. Tests live in `tests/TdbIO.Tests` and `tests/TdbIO.Scene.Tests`. CONTRIBUTING.md has a detailed map of format readers.

## Boundaries and conventions

- Keep container/framing code in `Internal/Container`, typed decoding in `Internal/Parsing`, geometry interpretation in `Internal/Geometry`, native records in `Model` and JSON output in `Internal/Json`, under the engine. The existing IFC exporter stays in `Compatibility/Ifc`; preserve its public entry points. The scene adapter uses only public engine APIs; do not add IOScene or other IOExtend dependencies to the engine. Exporters apply their own units.
- Follow .editorconfig and nearby code; keep nullable references and warnings-as-errors enabled. Write short English comments explaining why and XML documentation for public APIs. The library stays silent; use exceptions and warnings as documented.
- Preserve native identities and unknown data. Name raw fields by their stored offset until their meaning is confirmed; do not invent values, claim a proxy is exact geometry, or hide unsupported parts. Add focused regression tests for intentional behavior changes. Keep API and package compatibility unless the change is explicitly agreed and documented.

## Build and validate

Use the SDK from global.json and install the .NET 8 runtime as well. From the repository root:

```sh
dotnet restore TdbIO.slnx
dotnet build TdbIO.slnx -c Release --no-restore
dotnet test TdbIO.slnx -c Release --no-build
dotnet test tests/TdbIO.Tests/TdbIO.Tests.csproj -c Release -p:BuildNativeCoreOnly=true --artifacts-path ./artifacts/native-core-check
dotnet test tests/TdbIO.Scene.Tests/TdbIO.Scene.Tests.csproj -c Release -p:BuildNativeCoreOnly=true --artifacts-path ./artifacts/native-core-check
```

- Run focused tests while iterating, then the Release suite on both net8.0 and net10.0. CI runs on Windows, Linux and macOS. For packaging changes run `dotnet pack TdbIO.slnx -c Release --no-build -o artifacts` and follow the package dependency check in CI. For release-workflow changes use `pwsh -NoProfile -File tests/ReleaseWorkflow.Tests.ps1` with local stand-ins; do not publish packages or create release tags as part of validation.
- Compare before/after `tdbio info`, `tables` and `text` for reader changes; compare JSON, Scene JSON and IFC for model/export changes using identical inputs and options. JSON and Scene JSON must stay byte-identical for unaffected behavior; normalize only the IFC timestamp and random spatial IDs as described in CONTRIBUTING.md. Keep outputs outside the repository and test CLI changes through the actual CLI.
- Use synthetic fixtures by default. `TDBIO_TEST_VECTORS` points to private manifests and vectors; `TDBIO_TEST_FILES` points to private Tekla inputs found by extension. Tests skip unavailable fixtures. See [docs/test-fixtures.md](docs/test-fixtures.md). Do not report skipped tests or unperformed native Tekla checks as passing.

## Clean-room and pull requests

- Author code independently. Never commit vendor code, SDK internals, headers, binaries, decompiled/leaked source, customer data, private models or identifying details of private files. Keep test artifacts and credentials outside version control; use a GitHub noreply commit email.
- For each PR, state the problem, scope, relevant tests, exact commands and results (including skipped checks), before/after output differences and remaining limitations. Use an imperative commit message. Do not merge or tag releases unless explicitly requested. Follow [SECURITY.md](SECURITY.md) for security reports.
