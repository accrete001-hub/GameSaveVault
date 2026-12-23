# GameSave Vault release gates

The available v0.1 source stores settings in JSON and couples storage operations to WPF event handlers. Restore overwrites files individually after making a snapshot. A failure between writes can leave a mixed save. Preserve legacy snapshots and validate a migration before adopting the new format.

| Screen | User story and acceptance criteria | Test scenarios |
|---|---|---|
| Overview | See actual protection status and trigger a backup from real library records. | Empty vault, stale backup, offline disk, failed job. |
| Game Library | Discover supported saves and register custom folders without duplicate or overlapping roots. | Steam custom libraries, unsupported games, junctions, moved and missing saves. |
| Backups | Run manual, scheduled and game-exit backups, search and sort history, verify SHA-256. | Locked file, changed source, interrupted write, repeat exits, corrupt archive, full disk. |
| Recovery | Verify before mutation, capture current state, and retain recoverable originals after interruption. | Failed staging, locked directory, process kill at each rename, absent and empty save. |
| Migration | Export verified snapshots and import into an explicitly selected game without writing to live saves. | Clean Windows profile, ZIP traversal, absolute paths, ADS, case collisions, malformed manifest, oversized payload, hash mismatch. |
| Storage | Use an identified external SSD, show actual usage and apply retention per game. | Disconnect during backup and restore, different disk at same drive letter, reconnect, retention failure. |
| Activity | Inspect persisted operation results and receive actionable notifications. | Filter successes and failures, restart, test tray visibility, check failure messages. |
| Settings | Persist automatic backup controls, retention, and light, dark and system themes. | Restart, system theme change, DPI scaling, keyboard navigation, tray exit. |
| Installer | Install and uninstall graphically with desktop and Start menu shortcuts and Ctrl+Alt+G launch. | Clean non-admin account, reinstall, shortcut launch, uninstall with vault preservation. |

Release requires a clean Windows install and uninstall cycle, restore fault injection, removable-drive testing, a large-vault benchmark, keyboard and scaling checks, and visual review against both approved images.
