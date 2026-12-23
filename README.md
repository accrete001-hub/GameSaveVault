# GameSave Vault

An experimental Windows game-save backup and recovery project built with C# and .NET 10.

**Status: early development.** This repository contains a standalone snapshot engine and a synthetic QA harness, not a production-ready Windows application or installer. Do not rely on this version as your only backup of real game saves.

## Current implementation

- Create staged ZIP snapshots and verify archive integrity with SHA-256.
- Check archive paths and enforce file-count and size bounds.
- Stage restores and preserve the previous save directory and a safety snapshot.
- Run synthetic regression tests using temporary files.

## Build and test

Requires Windows and the .NET 10 SDK.

```console
dotnet build GameSaveVault.Core/GameSaveVault.Core.csproj
dotnet run --project GameSaveVault.QA/GameSaveVault.QA.csproj
```

The test harness uses synthetic saves. See [engineering notes](ENGINEERING.md) for current limitations and [release gates](RELEASE-GATES.md) for planned functionality and acceptance criteria.

## Roadmap

- Durable restore transaction recovery and fault injection.
- WPF desktop UI and database integration.
- Game detection and manual registration.
- Scheduled backups, retention, external-drive support and migration.
- Windows installer and accessibility testing.

## Contributing

Bug reports, test cases, documentation and focused pull requests are welcome. Use disposable test data rather than production save directories. Explain the change and include reproduction or test steps.
