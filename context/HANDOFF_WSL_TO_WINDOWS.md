# Handoff: WSL to Windows

Date: 2026-10-20. Repo: `spc-software`. Branch: `main` at `14f482c`.

## Locations

- Working copy (Windows): `C:\Programmes\spc-software`
- Previous Windows clone (backup): `C:\Programmes\spc-software.bak-20261020-1804`. Delete only after explicit approval.
- Original (WSL): `/home/pablo/Programmes/spc-software`. Kept untouched.

## Current state

- Payment search (SPC 2.0): implemented and validated on SQL Server TEST, not production.
  - Pending: human visual acceptance and physical-print check.
- Uncommitted work: payment search files, `odd/tasks/payment-search.md`, `odd/tasks/payment-circuit-local-commit.md`, `context/SPC_SCOPE_AND_CONTINUITY.md`.
- Do not touch: `.playwright-cli/` (keep unstaged) and the literal path `SPC.API/bin\Debug/`.
- Stash: `stash@{0}` "backup: paused PR3 runner and session work before origin/main integration". Stashes are local to the repo and are not shared through git.
- No commit or push has been made for payment search. Do not commit or push without explicit user authorization.

## Memory (Engram)

Memory is exported to `.engram/` (git-versioned chunks) with `engram sync`.

On Windows, after `git pull` (or after copying this repo):

```powershell
cd C:\Programmes\spc-software
C:\Users\Pablo\bin\engram.exe sync --status
C:\Users\Pablo\bin\engram.exe sync --import
```

Then recover context with the memory tools, searching for topic key `spc/handoff/wsl-to-windows-2026-10-20`.

## Test database (Docker)

- The SPC TEST database is not a file in the repo. It lives in container `sql-spc` (`mcr.microsoft.com/mssql/server:2022-latest`), with data in named volume `spc-sql-data`.
- The container runs on the Docker Desktop engine on Windows. WSL and Windows share that engine, so no data migration is needed.
- Start Docker Desktop on Windows first. Confirm with `docker ps` that `sql-spc` is `Up` and publishes `127.0.0.1:1433`. If the `docker` CLI is missing in WSL, enable WSL integration in Docker Desktop settings.
- Do not copy `C:\Users\Pablo\SPC.mdf` or `SPC_log.ldf`. They are old files, not the current test database.

## Git notes

- `origin` is `git@github.com:salamonepablo/spc-software.git` (SSH). The Windows machine needs an SSH key for push and pull.
- The Windows copy has `core.filemode=false` to avoid false mode changes on drvfs.
- `node_modules` in the copy is a symlink to a WSL path (`/mnt/c/Users/Pablo/.cache/...`). Reinstall dependencies on Windows if needed.
