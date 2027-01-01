# rbmanager

Distribution tooling for the official Ruby mswin binary packages.

The input is always the relocatable zip produced by the nmake-only
`binary-package` target in ruby/ruby (win32/Makefile.sub plus
tool/binary-package.rb): `ruby-X.Y.Z-<arch>-mswinNN_MMM.zip`, a single
root directory holding `bin/`, `lib/`, `include/`, `share/`, and
`LICENSES/`, built with `LOAD_RELATIVE` so the tree runs from any
location. The contract between ruby/ruby and this repository is nothing
more than that zip layout.

## rbmanager

rbmanager is a small version manager in the spirit of Python's install
manager (PEP 773): it fetches a binary-package zip, extracts it under
`%LOCALAPPDATA%\Ruby\rubies\`, and makes it available on PATH. No
elevation is required for rbmanager itself or for the per-user rubies;
see below for the one exception. Both names mirror pymanager: the
command is `rb` as pymanager's is `py`, and the data directory is named
after the language (`%LOCALAPPDATA%\Ruby`, like `%LocalAppData%\Python`)
rather than after the tool. rbmanager remains the product name.

```
rb setup [--yes]           copy rb onto PATH and set up the VC++ runtime
rb install <version|zip>   install a ruby binary package
rb install -u [<series>]   update installed rubies within their series (--update)
rb list                    list installed rubies
rb list --remote           list the builds the binary index offers
rb use <version>           switch the active ruby
rb uninstall <version>     remove an installed ruby
rb msvc <command...>       run a command with the MSVC build env applied
rb msvc enable [shell]     print the MSVC build env to eval (cmd|powershell)
rb msvc --list             list installed Visual Studio C++ toolchains
rb skill setup             install the rbmanager skill for coding agents
rb skill status            show where the skill is installed and if it is current
rb skill remove            remove the skill rb installed
rb skill show              print the guide the skill points agents at
rb version                 print the rbmanager version (also --version, -V)
```

`winget install Ruby.RubyInstallManager` puts rb on PATH and installs
the VC++ 2015-2022 redistributable as a dependency, so `rb setup` is
not needed after it. winget offers the x64 rb.exe only, which also runs
on ARM64 Windows under emulation.

Without winget, rb is a bare exe; `setup` copies it to
`%LOCALAPPDATA%\Ruby\bin` and puts that directory on the user PATH,
which stands in for an installer until the MSI channel ships. It also
checks for the VC++ 2015-2022 redistributable the official mswin
packages depend on, and offers to download and install it
(signature-verified, elevated); `--yes` skips the consent prompt.

`install` takes a version or a tag and resolves it through the binary
index published at
<https://cache.ruby-lang.org/pub/ruby/binaries/index.json> (regenerated
by ruby/actions after every package publish). `rb install 4.0.5` picks
that release, `rb install 4.0` the newest release of the series, and
`rb install ruby-dev` the newest master snapshot. A reissued release
resolves to its newest revision, and the superseded packages stay
reachable by their revisioned names such as `4.0.5-0`. The download is
verified against the sha256 recorded in the index. An unsigned build
(all dev snapshots are unsigned) installs with a warning. A zip path or
URL skips the index and installs directly.

`install --update` (or `-u`) follows pymanager's `py install --update`. Each installed release follows its series (`4.0`) and each dev snapshot its dev series (`4.1-dev`), on its own platform. A ruby installed from the index also follows the tag it was installed by, which `install` records in `.rbmanager-tag` beside it, so one installed as `ruby-dev` moves on to the next dev series. Each ruby moves to the newest build either of them resolves to. Naming a series or a recorded tag, as in `rb install --update 4.0`, limits the run to the rubies that follow it and resolves only that. Unlike pymanager, the newer build is installed next to the old one rather than over it, because gems live inside each ruby's tree. `current` follows only from the newest ruby it replaces, so a ruby picked with `rb use` stays active, and the old build stays until `rb uninstall` removes it. Prereleases follow no series.

On ARM64 Windows `install` takes the arm64 build of a version or tag
and falls back to the x64 build, which runs under emulation, with a
warning when there is none. `use` makes the same choice among the
installed rubies. A full package name such as
`ruby-3.4.12-x64-mswin64_140` picks that build either way.

`list --remote` prints what the index currently offers for this
machine, newest first, with the arm64 builds above the x64 ones on
ARM64: the package name, the channel, the platform, and the tags
`install` accepts for it. It is the counterpart of `list`, which shows
what is installed, and it exists so that nothing outside rbmanager has
to fetch and interpret the feed.

The feed's `schema` number is how an index that has moved on tells an
old rb so. Every command that reads the index (`install`,
`list --remote`) fails on an unknown schema with the running version
and <https://github.com/ruby/rbmanager/releases>, which is the one
signal rb can give about its own age.

`msvc` activates an installed Visual Studio (or Build Tools) MSVC
toolchain for building C extension gems and runs the rest of the
command line under it, as in `rb msvc gem install nokogiri`;
`msvc enable` prints the same environment for a shell to eval instead.
By default the newest install wins;
`--vsver <2017|2019|2022|2026|latest>` (or the
`RBMANAGER_VSVER` environment variable) pins a specific Visual Studio
version, and `msvc --list` shows what is installed. Apart from
`enable`, every word after `msvc` is the command to run, so future
`msvc` operations are spelled as flags. The environment targets x64,
so it cannot build extensions for an arm64 ruby.

A package builds gems only with the Visual Studio versions its headers accept. Ruby 3.2 and later work with 2022 and 2026. Older rubies need one specific version, so install it and pass `--vsver`, which is 2022 for Ruby 3.1, 2019 for 2.7 and 3.0, and 2017 for 2.3 to 2.6, as in `rb msvc --vsver 2019 gem install nokogiri`.

`rb msvc enable powershell | Invoke-Expression` activates the current PowerShell session, and `for /f "delims=" %L in ('rb msvc enable cmd') do @%L` does the same in cmd. The environment provides the compiler only. A gem that links a system library such as OpenSSL, zlib or libyaml also needs that library's headers and import libraries, which the mswin packages do not ship. The packages for Ruby 4.1 and later are built with clang-cl and build native gems with it too, so they also need the "C++ Clang Compiler for Windows" component of Visual Studio 2022 or later (`Microsoft.VisualStudio.Component.VC.Llvm.Clang`), which the C++ workload does not install by default. For Rust extension gems both commands set `LIBCLANG_PATH` to the Visual Studio Llvm directory unless it is already set, and installing rustup is left to the user. When the Visual Studio install lacks the Windows SDK libraries, or clang-cl for a ruby that needs it, both commands stop and say so instead of handing back an environment that cannot build.

`skill setup` teaches coding agents how to use rb and the mswin rubies. It writes an `rbmanager` skill to `%USERPROFILE%\.claude\skills` for Claude Code (or under `CLAUDE_CONFIG_DIR`) and to `%USERPROFILE%\.agents\skills`, which Codex and Antigravity read, for each agent whose configuration directory exists. `--agent <claude|codex|agy>` picks the agents instead, and `--dry-run` reports without writing. The skill only tells the agent to run `rb skill show`, which prints the guide built into rb (`skill/guide.md`), so upgrading rb updates what agents read. `skill status` reports each location as current, outdated, missing or foreign, and `skill remove` deletes only what rb installed, so a skill of the same name the user wrote is left alone. `rb setup` mentions `rb skill setup` when an agent is present but writes nothing into its configuration. Uninstalling rbmanager does not remove the skill, so run `rb skill remove` first.

`version` identifies the running binary, in cargo's shape, as in
`rbmanager 0.1.0 (9a1b2c3 2026-07-28)`. `--version` and `-V` print the
same line, so probing an unknown rb never lands in usage. The version
is the release tag the build came from, or the number in
`rbmanager.csproj` between releases. The commit and date are stamped in
at build time, and are omitted when there is no git checkout to read
them from.

The official mswin packages deliberately do not bundle
vcruntime140.dll (https://bugs.ruby-lang.org/issues/22180) and expect
the machine-wide Microsoft Visual C++ Redistributable instead. That
component installs per-machine, which is the one exception to the
no-elevation rule: when it is missing, `rb setup` offers to download
and install it through a single UAC prompt. Declining the consent
question or the UAC prompt leaves rbmanager and the installed rubies
intact; `rb setup` prints the installer URL so an administrator can
install it manually, and `rb install` / `rb use` merely warn that
ruby.exe cannot start until the runtime is present.

The active ruby is exposed through an NTFS directory junction
`%LOCALAPPDATA%\Ruby\current`, and `install` appends
`%LOCALAPPDATA%\Ruby\current\bin` to the user PATH once; switching
versions only re-points the junction. Junctions rather than symbolic
links because they need no privilege and no Developer Mode.

## Build and test

Regular development needs only the .NET 8 SDK (the feature band is
pinned by `global.json`):

```
dotnet build rbmanager.sln
dotnet test rbmanager.sln
```

Suites that need more than the SDK (Visual Studio, network access)
skip themselves when the environment lacks it. Every test carries a `Category` trait (`Unit`, `Integration`, `E2E`, `RequiresVS`, `Publish`, `Network`), so `dotnet test rbmanager.sln --filter "Category=Unit|Category=Integration"` runs only the part that needs neither Visual Studio nor a built exe. CI
(`.github/workflows/ci.yml`) runs the same build and the full suite
on windows-latest, where VS is present.

Publishing the shipping rb.exe additionally requires MSVC link.exe:

```
dotnet publish src\rbmanager -r win-x64 -c Release -o artifacts\publish\rbmanager
```

This produces a self-contained NativeAOT `rb.exe` (~6 MB) with no
runtime dependency.

## rbmanager MSI

For channels that want a real installer instead of the bare exe,
`build-installer.ps1` wraps rb.exe in a per-user MSI
(`src/rbmanager.Installer/`, a WiX v5 SDK-style project):

```
.\build-installer.ps1
```

The MSI installs `rb.exe` into `%LOCALAPPDATA%\Ruby\bin` and puts that
directory on the user PATH, producing exactly the layout `rb setup`
creates, and removes both again on uninstall. rbmanager is a single MSI
product line with a fixed UpgradeCode, so each MSI upgrades the previous install in place. WiX
5.0.2 comes in through the `WixToolset.Sdk` NuGet package, and ICE
validation runs as part of the build. The MSI is unsigned, and so is
the release rb.exe for now (see below).

An earlier iteration packaged each Ruby version as its own MSI. That
direction was dropped in favor of rbmanager; see the git history for
the sources and the verification record.

## Releases and code signing

Pushing a `v*` tag runs `.github/workflows/release.yml`, which builds
NativeAOT rb.exe for win-x64 and win-arm64 and attaches them with
`.sha256` checksums to a GitHub release. The win-arm64 rb.exe is
experimental and is published only there. rb.exe is the one binary
users download directly with a browser, so it faces SmartScreen with
the Mark of the Web attached; it is the first signing target, ahead of
the MSI and winget channels. CI builds stay unsigned.

Publishing the release by hand runs `.github/workflows/winget.yml`,
which opens the update pull request on microsoft/winget-pkgs.

Code signing is on hold, so the release binaries are unsigned for now.
The signing step stays in place, isolated in `.github/actions/sign` so
the provider can be replaced later. The signing policy is in
[docs/code-signing.md](docs/code-signing.md).

## CA trust bootstrap

The vcpkg-built OpenSSL in the binary packages has no usable trust
anchors on end-user machines (its baked OPENSSLDIR does not exist
there). Until ruby/openssl can read the Windows certificate store
natively through OpenSSL's winstore loader,
`overlay/site_ruby/rubygems/defaults/operating_system.rb` exports the
Windows ROOT store to a weekly-refreshed PEM cache under
`%LOCALAPPDATA%\Ruby` and sets `SSL_CERT_FILE` for the current
process only, deferring trust management to Windows Update instead of
shipping a CA bundle. rbmanager embeds this hook and injects it into
every runtime it extracts. The hook does
nothing when `SSL_CERT_FILE` or `SSL_CERT_DIR` is already set, and its
failure modes all degrade to the previous behavior.

## Layout

- `src/rbmanager/` — the version manager (C#, NativeAOT)
- `tests/rbmanager.Tests/` — the xUnit test suite
- `overlay/` — files layered onto every installed runtime
- `skill/` — the agent skill and guide `rb skill` installs and prints
- `src/rbmanager.Installer/`, `build-installer.ps1` — the rbmanager MSI
- `winget/` — the winget manifests submitted to microsoft/winget-pkgs
- `docs/` — the code signing policy
- `tools/query.ps1` — dump MSI tables via the WindowsInstaller COM API

Build output goes to `artifacts/` (`UseArtifactsOutput` in
`Directory.Build.props`), never into the project directories.
