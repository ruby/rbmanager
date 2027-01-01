---
name: run-tests
description: Run rb from this rbmanager checkout without touching the user's installed rubies, and run its tests. Use before running dotnet test, when trying a command from a bug report, and when a test fails or is skipped for an unclear reason.
---

# Run tests

Everything here runs on Windows, in PowerShell, from the root of the repository.

## Choose the tests

Build once, then pass `--no-build`. After editing a file, build again, because `--no-build` tests the previous build without a warning.

```powershell
dotnet build rbmanager.sln

# One test class
dotnet test rbmanager.sln --no-build --filter "FullyQualifiedName~SkillTests"

# The quick set, which needs only the SDK
dotnet test rbmanager.sln --no-build --filter "Category=Unit|Category=Integration"

# Everything
dotnet test rbmanager.sln --no-build
```

| Category | Needs |
| --- | --- |
| `Unit`, `Integration` | The .NET SDK |
| `E2E` | The built `rb.exe` |
| `RequiresVS` | Visual Studio or Build Tools with the C++ workload |
| `Publish` | The MSVC linker. Publishes `rb.exe` with NativeAOT first |
| `Network` | `RBMANAGER_TEST_NETWORK=1` |

- Tests skip themselves when something is missing, and the run still succeeds. Read the skipped count. `Publish` also skips when the publish itself fails, so an error that only NativeAOT reports can look like a skip.
- Read the number of tests that ran, because a filter can match fewer tests than you meant.
- The categories can run at the same time as separate `dotnet test --no-build` processes.

## Try a command by hand

Redirect everything that `rb` writes, then run the build output by path.

```powershell
$rb = "$PWD\artifacts\bin\rbmanager\debug\rb.exe"
$scratch = Join-Path $env:TEMP "rb-scratch-$PID"
$env:RBMANAGER_ROOT = "$scratch\Ruby"
$env:RBMANAGER_ENV_KEY = "Software\rbmanager-tests\manual-$PID"
$env:RBMANAGER_HOME = "$scratch\home"
$env:CLAUDE_CONFIG_DIR = $env:CODEX_HOME = $null

& $rb install 4.1.0
& $rb list
& "$env:RBMANAGER_ROOT\current\bin\ruby.exe" -v
& $rb uninstall 4.1.0
```

Set the variables in the same shell as the commands. In a new shell they are gone, and `rb` works on the user's real installation.

| Variable | Replaces |
| --- | --- |
| `RBMANAGER_ROOT` | `%LOCALAPPDATA%\Ruby` |
| `RBMANAGER_ENV_KEY` | `HKCU\Environment`, where the user PATH is |
| `RBMANAGER_HOME` | The user profile that `rb skill` looks in |
| `RBMANAGER_INDEX_URL` | The binary index, as a URL or a file |
| `RBMANAGER_OS_ARCH` | The architecture of the machine, `X64` or `Arm64` |
| `RBMANAGER_VC_REDIST_KEY`, `RBMANAGER_VCRUNTIME` | The places checked for the VC++ runtime |
| `RBMANAGER_VSWHERE`, `RBMANAGER_VSDEVCMD` | The discovery of Visual Studio |

- `rb setup` offers to run the VC++ installer when the runtime is missing. Never pass `--yes`.
- `RBMANAGER_VSVER` is not a test variable. Users set it, so a value in your shell changes what `rb msvc` picks.

## Write a test

- In-process tests change environment variables and the console, so they belong to the `Serial` collection and use `RbSandbox`, `EnvScope` and `ConsoleCapture`.
- Tests that start `rb.exe` use `E2eSandbox`, which passes the redirections to the child only. They run in parallel.
- Give every test class a `Category` trait. The quick set leaves out a class without one.
- Assert the exit code and the stream. Errors and warnings go to stderr.
- To cover ARM64 on an x64 machine, set `RBMANAGER_OS_ARCH` and point `RBMANAGER_INDEX_URL` at a local file. This checks which build is chosen, not that the build runs.
