# Contributing to rbmanager

Bug reports and pull requests are welcome at <https://github.com/ruby/rbmanager>. For a bug, include the command you ran, its output, and the output of `rb version` and `rb list`.

Coding agents start from [AGENTS.md](AGENTS.md).

## Build and test

You need Windows and the .NET 8 SDK. `global.json` pins the feature band.

```powershell
dotnet build rbmanager.sln
dotnet test rbmanager.sln
```

The build writes `rb.exe` to `artifacts\bin\rbmanager\debug\`. Tests that need Visual Studio or network access skip themselves when it is missing. To run only the tests that need neither Visual Studio nor a built `rb.exe`:

```powershell
dotnet test rbmanager.sln --filter "Category=Unit|Category=Integration"
```

CI runs the whole suite on a machine with Visual Studio.

## Build the shipping rb.exe

This needs the MSVC linker, from Visual Studio or Build Tools with the C++ workload. The result is a self-contained NativeAOT executable of about 8 MB with no runtime dependency.

```powershell
dotnet publish src\rbmanager -r win-x64 -c Release -o artifacts\publish\rbmanager
```

## Build the MSI

```powershell
.\build-installer.ps1 -Version 0.3.1
```

The script wraps `rb.exe` in a per-user MSI with WiX 5, which NuGet provides, and writes it to `dist\`. The MSI produces the same layout as `rb setup` and removes it on uninstall. It is not part of the releases yet.

## Source layout

| Path | Contents |
| --- | --- |
| `src/rbmanager/` | The `rb` command (C#, NativeAOT) |
| `tests/rbmanager.Tests/` | The xUnit test suite |
| `overlay/` | Files added to every installed Ruby |
| `skill/` | The agent skill and guide that `rb skill` installs and prints |
| `src/rbmanager.Installer/`, `build-installer.ps1` | The MSI |
| `winget/` | The winget manifests |
| `docs/` | Documentation for users |
| `.agents/skills/` | Skills for agents that work on this repository |
| `tools/query.ps1` | Prints the tables of an MSI |

## Where the packages come from

The input is always the relocatable zip that the `binary-package` target of ruby/ruby produces. It is named `ruby-X.Y.Z-<arch>-mswinNN_MMM.zip` and holds one root directory with `bin/`, `lib/`, `include/`, `share/` and `LICENSES/`. rbmanager depends on nothing else in ruby/ruby.

[ruby/actions](https://github.com/ruby/actions) publishes the zips and regenerates the [binary index](https://cache.ruby-lang.org/pub/ruby/binaries/index.json) after each one. An `rb` that does not know the `schema` number of the index fails and points the user at the releases page.

The names follow Python's install manager ([PEP 773](https://peps.python.org/pep-0773/)). The command is `rb` as Python's is `py`, and the data directory is named after the language.

## Release

1. Update the version in `src/rbmanager/rbmanager.csproj` and `src/rbmanager.Installer/rbmanager.Installer.wixproj`.
2. Push a `v*` tag. `release.yml` runs the tests, builds `rb.exe` for x64 and ARM64, and attaches both with their checksums to a GitHub release. The release is a draft while the binaries are unsigned. See [docs/code-signing.md](docs/code-signing.md).
3. Publish the draft by hand. That starts `winget.yml`, which opens the update pull request on microsoft/winget-pkgs.
