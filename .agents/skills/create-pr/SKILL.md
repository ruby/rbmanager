---
name: create-pr
description: Write commit messages and pull request descriptions for ruby/rbmanager. Use when committing a change, or when preparing or editing a pull request.
---

# Create a pull request

Open a pull request, or post anything else on GitHub, only when the user asked for it. Show the title and the description first.

## Commits

- Put one logical change in each commit. Keep a refactoring apart from the behavior change that needs it.
- Write a short and specific subject that says what changes.
- Leave the body out when the subject is enough. Otherwise explain the reason in one to three sentences.
- Do not retell the diff or list the files.
- Do not use `#123`, `@name` or `[ci skip]`. Write the full URL of an issue on its own line if the commit needs it.

```
Stop rb msvc when the ruby needs a missing clang-cl

Ruby 4.1 and later build gems with clang-cl, and without it the build failed with a message about missing development tools.
```

## Title

GitHub lists the titles in the release notes. Describe the effect for users, not the method that changed.

## Description

- Start with what a user sees go wrong, and how to reproduce it. Then give the cause and the reason for this fix.
- Aim for 150 words or fewer, in short paragraphs.
- Put commands, options, file names and method names in backticks.
- For a new command or option, show a short example with its output.
- State only what you ran and saw. Say so when something is untested, such as ARM64.

## Before you open it

1. Run the checks in `AGENTS.md`.
2. Read `git diff master...HEAD` once more, and remove unrelated changes and comments that repeat the code.
3. If the change affects a command, an option or its output, update the documentation with the `change-cli` skill.
