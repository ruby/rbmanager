<div align="center">

# rbmanager

**Official Ruby for Windows, one command away**

[![Release](https://img.shields.io/github/v/release/ruby/rbmanager?style=for-the-badge&color=CC342D)](https://github.com/ruby/rbmanager/releases)
[![CI](https://img.shields.io/github/actions/workflow/status/ruby/rbmanager/ci.yml?branch=master&style=for-the-badge&label=CI)](https://github.com/ruby/rbmanager/actions/workflows/ci.yml)
[![License](https://img.shields.io/github/license/ruby/rbmanager?style=for-the-badge&color=4B5563)](LICENSE)

[Quickstart](#quickstart) •
[Native gems](#build-native-gems) •
[Coding agents](#works-with-your-coding-agent) •
[Guide](docs/guide.md) •
[Releases](https://github.com/ruby/rbmanager/releases)

</div>

## What is rbmanager?

rbmanager installs the Ruby packages that the Ruby project builds for Windows, and switches between them with one small command, `rb`.

```console
> rb install 4.1
Resolved 4.1 to ruby-4.1.0-x64-mswin64_140
Downloading https://cache.ruby-lang.org/pub/ruby/binaries/mswin64/ruby-4.1.0-x64-mswin64_140.zip ...
Extracting ruby-4.1.0-x64-mswin64_140 ...
Installed ruby-4.1.0-x64-mswin64_140

> rb list
  ruby-3.4.13-x64-mswin64_140
* ruby-4.1.0-x64-mswin64_140
```

- **Nothing to compile.** Rubies are ready-made packages of about 20 MB, checked against a sha256 before they are installed.
- **Every version you need.** Install any series from Ruby 2.3 to 4.1, or try the next Ruby with a recent snapshot of master.
- **Switch instantly.** Rubies live side by side, each with its own gems, and `rb use` changes the active one in every terminal.
- **Native gems with Visual Studio.** `rb msvc gem install` finds your compiler and sets it up for you.
- **Stays in your user folder.** Rubies need no administrator rights, and everything is in `%LOCALAPPDATA%\Ruby`.
- **Native on ARM64.** `rb` picks ARM64 builds on ARM64 Windows, and falls back to x64 when there is none.

## Quickstart

### 1. Install rb

```powershell
winget install Ruby.RubyInstallManager
```

This also installs the Visual C++ runtime that Ruby needs, which may ask for administrator rights. No winget? [Download `rb` and run `setup`](docs/guide.md#installing-rb).

### 2. Install Ruby

Open a new terminal:

```powershell
rb install 4.1
```

### 3. Use it

Open a new terminal once more, so that it finds Ruby:

```powershell
ruby -v
gem install sinatra
```

## Build native gems

With Visual Studio or its free Build Tools installed, put `rb msvc` in front of the command:

```powershell
rb msvc gem install bigdecimal
rb msvc bundle install
```

There is no developer prompt to open and no environment to set up. The guide lists [which Visual Studio each Ruby needs](docs/guide.md#which-visual-studio).

## Works with your coding agent

```powershell
rb skill setup
```

Claude Code, Codex and Antigravity then know how to run Ruby, switch versions and build gems on your machine, instead of guessing from Linux habits. This needs rb 0.3.1 or later.

## Everyday commands

| Command | Action |
| --- | --- |
| `rb install 4.1` | Install the newest 4.1 release and make it active |
| `rb install ruby-dev` | Install the newest snapshot of master |
| `rb install --update` | Install newer builds of the series you have |
| `rb list` | List installed rubies |
| `rb list --remote` | List the rubies you can install |
| `rb use 3.4.13` | Switch the active ruby |
| `rb uninstall 3.4.13` | Remove a ruby and its gems |
| `rb msvc <command>` | Run a command with the Visual Studio compiler |

The [guide](docs/guide.md) covers every command and option.

## Get help and contribute

Report bugs in [GitHub Issues](https://github.com/ruby/rbmanager/issues) with the output of `rb version` and `rb list`. To build rbmanager or send a change, see [CONTRIBUTING.md](CONTRIBUTING.md).

rbmanager is released under the [BSD 2-Clause License](LICENSE). Release binaries are not code-signed yet. See the [code signing policy](docs/code-signing.md).
