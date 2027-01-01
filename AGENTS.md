# AGENTS.md

rbmanager is a version manager for the official Ruby mswin packages on Windows. The command is `rb`, a single C# executable published with NativeAOT from `src/rbmanager/` and tested in `tests/rbmanager.Tests/`. It runs only on Windows, and so do its tests. `CONTRIBUTING.md` has the build, the source layout and the release process. `docs/guide.md` describes what every command does.

## Skills

Skills for working on this repository are in `.agents/skills/`. If your tool did not load them, read the `SKILL.md` before you start the task:

- `run-tests`: try `rb` from this checkout, or run the tests.
- `change-cli`: add or change a command, an option or its output.
- `create-pr`: write a commit message or a pull request.

`skill/` is something else. It holds the skill that `rb skill setup` installs for rbmanager's users, and it is built into `rb.exe`. Instructions about developing rbmanager do not belong there.

## Protect the user's environment

- The `rb` on PATH is the user's installed copy, not your build. Run `artifacts\bin\rbmanager\debug\rb.exe` after `dotnet build`.
- `setup`, `install`, `use`, `uninstall`, `skill setup` and `skill remove` change the user's PATH, active Ruby or agent configuration. Run them only with the redirections in the `run-tests` skill.
- Do not install the VC++ runtime, Visual Studio or another Ruby to get past an error. Report what is missing.

## Check your change

- `dotnet build rbmanager.sln` must finish without warnings.
- Run the related test class while you work, and every category once at the end.
- Read the number of skipped tests. A skipped `RequiresVS` or `Publish` test has proved nothing.
- Confirm that a regression test fails without the fix.
- Do not weaken or delete a test to make it pass.

## Code

- The shipped executable is NativeAOT. Do not add code that depends on runtime reflection. JSON goes through the source-generated `IndexJsonContext` or `JsonDocument`.
- Do not add a NuGet package to `src/rbmanager` without asking.
- A test must not touch the real `%LOCALAPPDATA%\Ruby`, the user PATH or the network. Use the helpers in `tests/rbmanager.Tests/Support/`.
- Match the comment density of the surrounding file. A comment says why, not what.
- Do not change the MSI `UpgradeCode`. Upgrades stop working when it changes.

## Keep the change small

- Do not edit version numbers or the manifests in `winget/` unless the task is a release.
- Keep `README.md` a short introduction. Details go to `docs/guide.md`, and development notes to `CONTRIBUTING.md`.
- `docs/` is for people who use rbmanager. Do not put design notes, plans or test inventories there.
- Build output goes to `artifacts/` and `dist/`, which git ignores.

## Security

Never describe a suspected vulnerability in a public issue or pull request. Report it as described at <https://www.ruby-lang.org/en/security/>.
