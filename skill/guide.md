# Ruby on Windows with rbmanager

Ruby here is the official mswin build (`x64-mswin64_140`, or `arm64-mswin64_140` on ARM64 Windows), compiled with MSVC up to 4.0 and with clang-cl, in the same ABI, from 4.1 on. It is not RubyInstaller and has no MSYS2 or MinGW toolchain. Do not install another Ruby distribution or build Ruby from source to work around a problem unless the user asks for it.

## Where Ruby lives

Paths here are written for PowerShell. In cmd, write `%LOCALAPPDATA%` for `$env:LOCALAPPDATA`. PowerShell runs such a path only through the call operator, as in `& "$env:LOCALAPPDATA\Ruby\current\bin\ruby.exe" -v`.

- `rb list` shows the installed rubies and marks the active one with `*`. `rb list --remote` shows what can be installed.
- Each ruby is a full tree under `$env:LOCALAPPDATA\Ruby\rubies\<package name>`. The active one is the junction `$env:LOCALAPPDATA\Ruby\current`, and `$env:LOCALAPPDATA\Ruby\current\bin` is on the user PATH.
- If `ruby` is not found, the shell was probably started before rbmanager changed PATH. Call `$env:LOCALAPPDATA\Ruby\current\bin\ruby.exe` directly or start a new shell.
- `ruby -v` and `RUBY_PLATFORM` identify the build. `rb version` identifies rbmanager.

## Choosing a Ruby

- A missing version is installed, not built. `rb install 4.0.5` takes that release, `rb install 4.0` the newest 4.0, `rb install ruby-dev` the newest master snapshot. Downloads are verified against the sha256 in the binary index.
- `rb install` and `rb use` re-point `current`, which changes Ruby for every shell and process of the user, including other agents. To run something under a ruby that is not active, call `$env:LOCALAPPDATA\Ruby\rubies\<package name>\bin\ruby.exe` by full path, or put that `bin` first on PATH for that command when it starts child processes (`bundle exec`, `rake`). If you do switch with `rb use`, note the active one first and switch back afterwards.
- Gems are installed inside each ruby's tree. A newly installed ruby has none of the gems installed into another.
- `rb install --update` installs newer builds next to the old ones. `rb uninstall <name>` removes one.

## Commands in bin

- `gem` exists only as `gem.cmd`. `ruby -S gem` and `ruby <bin>\gem` fail with LoadError. Typing `gem` in a shell works through PATHEXT, but a program that starts processes without a shell (Ruby's `system("gem", ...)`, `Process.spawn`, Node's `spawn`) must name `gem.cmd`.
- `bundle`, `rake` and other gem executables have both a `.bat` or `.cmd` wrapper and the Ruby script.

## Native extensions

The package ships only Ruby's own headers and import library, no compiler. `rb msvc` runs a command with an installed Visual Studio or Build Tools MSVC environment applied:

```
rb msvc gem install <gem>
rb msvc bundle install
rb msvc enable powershell | Invoke-Expression
```

- The last form activates the current PowerShell for several build commands. `rb msvc --list` shows the installed toolchains and `--vsver <year>` picks one.
- Ruby 3.2 and later build gems with Visual Studio 2022 or 2026. Older rubies need `--vsver 2022` (3.1), `--vsver 2019` (2.7 and 3.0) or `--vsver 2017` (2.3 to 2.6). With another version the build stops at `MSC version unmatch` in Ruby's `config.h`.
- A ruby from 4.1 on builds native gems with clang-cl, which needs the "C++ Clang Compiler for Windows" component (`Microsoft.VisualStudio.Component.VC.Llvm.Clang`) of Visual Studio 2022 or later on top of the C++ workload. `ruby -rrbconfig -e "puts RbConfig::CONFIG['CC']"` shows which compiler a ruby uses. An rb that does not check for it lets the build fail with "You have to install development tools first." instead.
- When no toolchain, no Windows SDK or no clang-cl the ruby needs is installed, `rb msvc` says so and what to install. Pass that on to the user rather than installing Visual Studio yourself.
- A gem that links a C library (OpenSSL, zlib, libyaml, libffi, libxml2, SQLite, libpq) also needs that library's headers and import libraries, which the package does not include. vcpkg provides them. The `x64-windows-static-md` triplet links the library into the extension, so no extra DLL has to be on PATH at run time. Point the build at it with forward slashes, as in `rb msvc gem install psych -- --with-opt-dir=C:/vcpkg/installed/x64-windows-static-md`, or for Bundler `bundle config set build.psych --with-opt-dir=C:/vcpkg/installed/x64-windows-static-md`. A backslash path is mangled by mkmf and the library is silently reported as not found.
- Failures that come from the gem rather than from Ruby or rbmanager: `cl : Command line error D8021` for a GCC-only flag the gem adds to CFLAGS, `__attribute__`, variable-length arrays, POSIX-only headers or types (`unistd.h`, `pid_t`), and bundled libraries built with `configure` and GNU make. Check whether a newer release of the gem builds, then report the failure to the gem rather than patching the installed ruby.
- Rust extensions (rb-sys) need rustup with the `stable-x86_64-pc-windows-msvc` toolchain, which the user installs. Run the build under `rb msvc`, which also sets `LIBCLANG_PATH` to Visual Studio's x64 libclang for bindgen.
- `rb msvc` sets up an x64 environment only. For an arm64 ruby, build from the ARM64 developer command prompt (`vcvarsarm64.bat`) instead. A native gem must match the platform of the ruby that loads it.

## Runtime prerequisites

- The rubies need the Microsoft Visual C++ 2015-2022 Redistributable. Without it `ruby.exe` does not start and exits with `-1073741515` (`0xC0000135`). `rb setup` offers to install it.
- The package ships no CA bundle. A RubyGems hook installed by rbmanager exports the Windows root certificate store to `$env:LOCALAPPDATA\Ruby\windows-root-certs.pem` and sets `SSL_CERT_FILE` for the process. It runs when RubyGems loads, so `ruby --disable-gems` gets no trust anchors and HTTPS fails certificate verification. Set `SSL_CERT_FILE` to that file in that case. A user-set `SSL_CERT_FILE` or `SSL_CERT_DIR` is left alone.
- On ARM64 Windows rb prefers arm64 builds. An x64 ruby runs under emulation.

## PowerShell

- PowerShell splits a bare argument that starts with `-` at a `.` or `:`. `ruby -Ilib/4.1.0 x.rb` reaches Ruby as `-Ilib/4` plus a script named `.1.0`, and `ruby -W:no-experimental` as `-W:` plus a script named `no-experimental`. Quote such arguments: `ruby '-W:no-experimental'`.
- Braces start a script block, so quote arguments such as `'v1^{commit}'`.
- `\"` is not an escape in PowerShell and reaches the program with its backslash. Put a one-liner that needs nested quotes into a script file.
- `.cmd` wrappers run through cmd.exe, so `%` and `^` in their arguments are expanded again there.

## Ruby code that runs on Windows

- Backticks and `system` or `spawn` with a single string go through cmd.exe, which knows no `/dev/null` and no POSIX quoting. Pass the arguments as separate strings and use `File::NULL`.
- `File.read`, `File.write` and `IO.popen` are text mode on Windows and convert line endings. Use `File.binread`, `File.binwrite` and `"rb"` or `"wb"` to keep bytes as they are, as when patching a file or piping a diff into `git apply`.
- `Dir.glob` treats a backslash as an escape, so a pattern built from a Windows path matches nothing and returns `[]` without an error. Turn the directory into forward slashes first.
- The locale encoding follows the console code page. Under a CP932 or CP437 console, non-ASCII text in `-e`, ARGV and command output arrives in that code page. Code that reads such text should name its encoding instead of relying on the locale. MSVC tools (`cl`, `nmake`) also print in the console code page.
