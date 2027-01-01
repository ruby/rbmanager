---
name: change-cli
description: Add or change an rb command, option, message or exit code in rbmanager, and update the documentation that belongs to it. Use when editing Program.cs, Msvc.cs or Skill.cs in a way users can see, and when editing README.md, docs/guide.md or skill/guide.md.
---

# Change the command line

## Conventions

- Follow cargo for the names of commands and options and for the shape of the output.
- Everything after `rb msvc` is the user's command, except `enable`. A new operation of `rb msvc` is therefore a flag, such as `--list`, never a word.
- Print results to stdout, and warnings and errors to stderr. An error is one line that starts with `rb: ` and says what the user can do next.
- Exit with 0 on success, 1 on failure and 2 for wrong usage. `rb msvc <command...>` exits with the status of the command.
- Throw an exception for a failure. `Main` prints it and exits with 1.
- Do not write into the configuration of another tool unless the user ran a command for that purpose.
- `install` never replaces an installed ruby, because its gems live in the same tree.

## Where to write

| Change | Place |
| --- | --- |
| Any command or option | `Usage()` in `src/rbmanager/Program.cs` and `docs/guide.md` |
| A command that most users need | The table in `README.md` as well |
| Something a coding agent must know to use Ruby on Windows | `skill/guide.md` |
| How to build, test or release rbmanager | `CONTRIBUTING.md` |

- `skill/SKILL.md` and `skill/guide.md` are built into `rb.exe`. Keep their line endings LF. Installed copies of `SKILL.md` are compared byte for byte, so an edit to it makes `rb skill status` report every installed copy as outdated. Prefer `guide.md`.
- Keep `README.md` short enough to read in a minute or two. It shows what rbmanager does for the reader and links to the guide for the rest.
- Copy the output in an example from a real run.

## Before you finish

1. Run the changed command as the `run-tests` skill describes, including one failure.
2. Add or change a test for the output and the exit code.
3. Search for the old name or wording with `git grep`.
