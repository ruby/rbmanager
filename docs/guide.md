# rbmanager guide

- [Installing rb](#installing-rb)
- [Installing rubies](#installing-rubies)
- [Switching and removing](#switching-and-removing)
- [Updating](#updating)
- [Building native gems](#building-native-gems)
- [ARM64 Windows](#arm64-windows)
- [Coding agents](#coding-agents)
- [Files and PATH](#files-and-path)
- [Visual C++ runtime](#visual-c-runtime)
- [HTTPS certificates](#https-certificates)

## Installing rb

`winget install Ruby.RubyInstallManager` puts `rb` on PATH and installs the Visual C++ runtime that Ruby needs.

Without winget, download `rb-x64.exe` or `rb-arm64.exe` from the [releases page](https://github.com/ruby/rbmanager/releases) and run it once with `setup`:

```powershell
.\rb-x64.exe setup
```

`setup` copies the file to `%LOCALAPPDATA%\Ruby\bin\rb.exe`, adds that directory to your PATH, and offers to install the Visual C++ runtime if it is missing. `--yes` skips the question. To upgrade `rb`, run `setup` from the newer download.

The executables are not code-signed yet, so Windows may warn about a downloaded one. Each has a `.sha256` file beside it on the releases page. See the [code signing policy](code-signing.md).

`rb version` prints the version, the commit and its date.

## Installing rubies

| Command | Installs |
| --- | --- |
| `rb install 4.0.10` | That release |
| `rb install 4.0` | The newest 4.0 release |
| `rb install 4` | The newest Ruby 4 release |
| `rb install 4.2-dev` | The newest snapshot of the 4.2 development series |
| `rb install ruby-dev` | The newest snapshot of master |
| `rb install <zip or URL>` | A package you have, without using the index |

`rb list --remote` shows every build that the [binary index](https://cache.ruby-lang.org/pub/ruby/binaries/index.json) offers for your machine, with the names `install` accepts. The download is checked against the sha256 in the index. A build that is not code-signed installs with a warning.

A release that was packaged again resolves to its newest revision.

The ruby you install becomes the active one.

## Switching and removing

```powershell
rb list
rb use 3.4.13
rb uninstall 3.4.13
```

`use` takes a version and picks the newest installed release that starts with it, so `rb use 4.1` switches to the newest 4.1. If other installed rubies match too, it names them in a warning. `uninstall` takes any part of an installed name and stops with an error if it matches more than one ruby. Write the full version there, because `4.1` also matches `3.4.12`.

`use` changes the active ruby for all your terminals at once. There is no setting for a single project. To run another version without switching, call it by its path:

```powershell
& "$env:LOCALAPPDATA\Ruby\rubies\ruby-3.4.13-x64-mswin64_140\bin\ruby.exe" -v
```

Each ruby has its own gems, which `uninstall` removes with it.

## Updating

`rb install --update`, or `-u`, installs the newest build of each series you have. A release stays in its series, such as 4.0, and a snapshot in its development series. A ruby installed as `ruby-dev` moves on to the next series with master. Prereleases are not updated.

`rb install --update 4.0` updates only that series.

The new build is installed next to the old one, because the old one holds your gems. If the old one was active, the new one becomes active. Remove the old one with `rb uninstall` when you no longer need it.

## Building native gems

The packages contain no compiler. `rb msvc` finds Visual Studio or Build Tools, and runs a command with its environment:

```powershell
rb msvc gem install bigdecimal
rb msvc bundle install
```

To set up the current terminal instead:

```powershell
rb msvc enable powershell | Invoke-Expression
```

```bat
for /f "delims=" %L in ('rb msvc enable cmd') do @%L
```

### Which Visual Studio

| Ruby | Visual Studio | Option |
| --- | --- | --- |
| 4.1 and later | 2022 or 2026, with "C++ Clang Compiler for Windows" | |
| 3.2 to 4.0 | 2022 or 2026 | |
| 3.1 | 2022 | `--vsver 2022` |
| 2.7 and 3.0 | 2019 | `--vsver 2019` |
| 2.3 to 2.6 | 2017 | `--vsver 2017` |

Install the C++ workload, which includes the Windows SDK. Ruby 4.1 and later are built with clang-cl and use it for gems too. The workload does not include it by default, so add the component `Microsoft.VisualStudio.Component.VC.Llvm.Clang`.

`rb msvc --list` shows what is installed. The newest is used unless you choose one, as in `rb msvc --vsver 2019 gem install bigdecimal`, or set `RBMANAGER_VSVER`.

### Gems that need a library

`rb msvc` provides the compiler only. A gem that uses OpenSSL, zlib, libyaml or another C library also needs the headers and import libraries of that library, for example from [vcpkg](https://vcpkg.io/):

```powershell
rb msvc gem install psych -- --with-opt-dir=C:/vcpkg/installed/x64-windows-static-md
```

Write the path with forward slashes.

### Gems written in Rust

Install [rustup](https://rustup.rs/) yourself. `rb msvc` sets `LIBCLANG_PATH` to the copy in Visual Studio unless you have set it.

## ARM64 Windows

`rb` prefers ARM64 builds. If a version has none, it installs the x64 build, which runs under emulation, and prints a warning. To choose the x64 build yourself, give the full name, such as `ruby-3.4.13-x64-mswin64_140`.

winget installs the x64 `rb.exe`, which also works on ARM64. The native `rb-arm64.exe` is experimental and is available on the releases page.

`rb msvc` sets up an x64 environment only. To build gems for an ARM64 ruby, use the ARM64 developer command prompt of Visual Studio.

## Coding agents

`rb skill setup` teaches Claude Code, Codex and Antigravity to use Ruby on your machine. It needs rb 0.3.1 or later.

| Command | Action |
| --- | --- |
| `rb skill setup` | Install the skill for each agent found |
| `rb skill status` | Show where it is installed and whether it is current |
| `rb skill remove` | Remove what `rb` installed |
| `rb skill show` | Print the guide that the agents read |

The skill goes to `%USERPROFILE%\.claude\skills`, or to `CLAUDE_CONFIG_DIR` if you set it, and to `%USERPROFILE%\.agents\skills` for Codex and Antigravity. `--agent claude`, `codex` or `agy` chooses one agent, and `--dry-run` changes nothing. A skill of the same name that you wrote yourself is left alone.

The skill makes the agent run `rb skill show`, so the guide is always the one for your `rb`. Run `rb skill remove` before you uninstall rbmanager.

## Files and PATH

Everything is under `%LOCALAPPDATA%\Ruby`:

| Path | Contents |
| --- | --- |
| `bin\rb.exe` | `rb`, when installed by `rb setup` |
| `rubies\<name>\` | One complete Ruby with its gems |
| `current` | A junction to the active ruby |
| `windows-root-certs.pem` | The [certificate](#https-certificates) cache |

The first `rb install` adds `current\bin` to your user PATH. Switching only changes where `current` points, so PATH stays the same.

## Visual C++ runtime

Ruby needs the Microsoft Visual C++ 2015-2022 Redistributable, which the packages [do not contain](https://bugs.ruby-lang.org/issues/22180). Without it `ruby.exe` does not start. winget installs it together with `rb`, and `rb setup` offers to install it after checking its signature.

This is the only step that needs administrator rights. If you decline, `rb setup` prints the address of the installer so that an administrator can run it later.

## HTTPS certificates

Ruby trusts the certificates that Windows trusts. rbmanager adds a small RubyGems hook to each ruby, which exports the Windows root certificates to a file, refreshes it weekly, and sets `SSL_CERT_FILE` for the Ruby process. If you set `SSL_CERT_FILE` or `SSL_CERT_DIR` yourself, the hook does nothing.

The hook runs when RubyGems loads, so `ruby --disable-gems` does not use it.
