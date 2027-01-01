using RbManager.Tests.Support;

namespace RbManager.Tests;

// Msvc activation exercised with a stub VsDevCmd.bat, so no real
// Visual Studio is needed. Serial (env vars, console, the Msvc.VsWhere
// static). The stub is invoked by ActivatedDelta as
// `cmd /s /c "call "stub" -arch=... -no_logo && set"`.
[Trait("Category", "Integration")]
[Collection(Serial.Name)]
public class MsvcActivationTests : IDisposable
{
    // The clang-cl check reads the ruby on PATH, so the host's own ruby is
    // kept out of it.
    private readonly EnvScope _path = new();

    public MsvcActivationTests() => _path.Set("PATH", Environment.SystemDirectory);

    public void Dispose() => _path.Dispose();

    private const string NoDefault = "NoDefaultCurrentDirectoryInExePath";
    private const string PwshUnset =
        "Remove-Item Env:\\NoDefaultCurrentDirectoryInExePath -ErrorAction SilentlyContinue";
    private const string CmdUnset = "set \"NoDefaultCurrentDirectoryInExePath=\"";

    private static string Bat(TempDir tmp, params string[] lines)
    {
        string path = tmp.At($"bat-{Guid.NewGuid():N}.bat");
        File.WriteAllText(path, "@echo off\r\n" + string.Join("\r\n", lines) + "\r\n");
        return path;
    }

    private static Dictionary<string, string> Delta(string bat) =>
        Msvc.ActivatedDelta(bat)
            .ToDictionary(t => t.Item1, t => t.Item2, StringComparer.OrdinalIgnoreCase);

    // A VsDevCmd.bat at the layout position Msvc derives installationPath
    // from (<installationPath>\Common7\Tools\VsDevCmd.bat), so the sibling
    // VC\Tools\Llvm tree resolves the way it does in a real install.
    private static string VsLayoutBat(TempDir tmp, string root, params string[] lines)
    {
        string dir = tmp.At(root, "Common7", "Tools");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "VsDevCmd.bat");
        File.WriteAllText(path, "@echo off\r\n" + string.Join("\r\n", lines) + "\r\n");
        return path;
    }

    private static void FakeLibclang(TempDir tmp, string root, string arch)
    {
        string dir = tmp.At(root, "VC", "Tools", "Llvm", arch, "bin");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "libclang.dll"), "");
    }

    // A ruby tree as far as the clang-cl check reads it. Returns its bin.
    private static string FakeRuby(TempDir tmp, string name, string cc)
    {
        string bin = tmp.At(name, "bin");
        string arch = tmp.At(name, "lib", "ruby", "4.1.0", "x64-mswin64_140");
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(arch);
        Directory.CreateDirectory(tmp.At(name, "lib", "ruby", "site_ruby", "4.1.0"));
        File.WriteAllText(Path.Combine(bin, "ruby.exe"), "");
        File.WriteAllText(Path.Combine(bin, "gem.cmd"), "@exit /b 42\r\n");
        File.WriteAllText(Path.Combine(arch, "rbconfig.rb"),
            $"  CONFIG[\"CC_VERSION\"] = \"other\"\n  CONFIG[\"CC\"] = \"{cc}\"\n");
        return bin;
    }

    private static string PathWith(params string[] dirs) =>
        string.Join(';', [.. dirs, Environment.SystemDirectory]);

    // A Windows Kits lib tree as VsDevCmd reports it: both variables carry a
    // trailing backslash.
    private static (string Dir, string Version) FakeSdk(TempDir tmp, bool withLibs)
    {
        string dir = tmp.At("kits", "10");
        const string version = "10.0.26100.0";
        string libDir = Path.Combine(dir, "Lib", version, "um", "x64");
        Directory.CreateDirectory(withLibs ? libDir : dir);
        if (withLibs) File.WriteAllText(Path.Combine(libDir, "kernel32.lib"), "");
        return (dir + "\\", version + "\\");
    }

    [Fact]
    public void ActivatedDelta_ReportsAddedAndChangedOnly()
    {
        using var tmp = new TempDir();
        string bat = Bat(tmp, "set RB_TEST_NEW=hello", @"set PATH=C:\rbstub;%PATH%");

        var delta = Delta(bat);

        Assert.Equal("hello", delta["RB_TEST_NEW"]);
        Assert.True(delta.ContainsKey("PATH"));
        Assert.False(delta.ContainsKey("SystemRoot")); // inherited, unchanged
    }

    [Fact]
    public void ActivatedDelta_DetectsChangedPreexistingVar()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RB_PRE", "old");
        string bat = Bat(tmp, "set RB_PRE=new");

        Assert.Equal("new", Delta(bat)["RB_PRE"]);
    }

    [Fact]
    public void ActivatedDelta_SplitsOnFirstEqualsOnly()
    {
        using var tmp = new TempDir();
        string bat = Bat(tmp, "set RB_EQ=a=b=c");

        Assert.Equal("a=b=c", Delta(bat)["RB_EQ"]);
    }

    [Fact]
    public void ActivatedDelta_NonZeroExit_Throws()
    {
        using var tmp = new TempDir();
        string bat = Bat(tmp, "exit /b 3");

        var ex = Assert.Throws<InvalidOperationException>(
            () => Msvc.ActivatedDelta(bat).ToList());
        Assert.Equal("VsDevCmd activation failed", ex.Message);
    }

    [Fact]
    public void Enable_PowerShell_AssignmentsThenUnset()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", Bat(tmp, "set RB_TEST_NEW=hello"));
        using var cap = new ConsoleCapture();

        int rc = Msvc.Enable("powershell");

        Assert.Equal(0, rc);
        Assert.Contains("$env:RB_TEST_NEW = 'hello'", cap.OutLines);
        Assert.Equal(PwshUnset, cap.OutLines[^1]);
    }

    [Fact]
    public void Enable_Cmd_AssignmentsThenUnset()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", Bat(tmp, "set RB_TEST_NEW=hello"));
        using var cap = new ConsoleCapture();

        int rc = Msvc.Enable("cmd");

        Assert.Equal(0, rc);
        Assert.Contains("set \"RB_TEST_NEW=hello\"", cap.OutLines);
        Assert.Equal(CmdUnset, cap.OutLines[^1]);
    }

    [Fact] // no toolchain -> stderr warning, exit 1, stdout empty
    public void EnableAndExec_NoToolchain_WarnOnStderr()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", null); // force real discovery
        env.Set("RBMANAGER_VSVER", null);
        using var vsw = new VsWhereScope(tmp.At("no-vswhere.exe"));

        using (var cap = new ConsoleCapture())
        {
            int rc = Msvc.Enable("powershell");
            Assert.Equal(1, rc);
            Assert.Equal("", cap.Out);
            Assert.Contains("winget install Microsoft.VisualStudio.2022.BuildTools", cap.Err);
        }

        using (var cap = new ConsoleCapture())
        {
            int rc = Msvc.Exec(["cmd", "/c", "echo", "x"]);
            Assert.Equal(1, rc);
            Assert.Equal("", cap.Out);
            Assert.Contains("no Visual Studio C++ toolchain found", cap.Err);
        }
    }

    [Theory] // clang-cl is suggested only to a ruby that builds with it
    [InlineData("clang-cl -nologo", null, "2022", true)]
    [InlineData("cl -nologo", null, "2022", false)]
    [InlineData("cl -nologo", "2019", "2019", false)]
    [InlineData("clang-cl -nologo", "2017", "2017", false)] // has no such component
    public void EnableAndExec_NoToolchain_SuggestWhatTheRubyNeeds(
        string cc, string? vsver, string year, bool clang)
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", null);
        env.Set("RBMANAGER_VSVER", null);
        env.Set("PATH", PathWith(FakeRuby(tmp, "ruby", cc)));
        using var vsw = new VsWhereScope(tmp.At("no-vswhere.exe"));

        foreach (Func<int> run in new Func<int>[]
            { () => Msvc.Enable("powershell", vsver), () => Msvc.Exec(["gem"], vsver) })
        {
            using var cap = new ConsoleCapture();
            Assert.Equal(1, run());
            Assert.Contains($"winget install Microsoft.VisualStudio.{year}.BuildTools", cap.Err);
            Assert.Contains($"Install Visual Studio {vsver ?? "2022 or later"} with", cap.Err);
            Assert.Equal(clang, cap.Err.Contains("C++ Clang Compiler for Windows"));
            Assert.Equal(clang, cap.Err.Contains(
                "--add Microsoft.VisualStudio.Component.VC.Llvm.Clang"));
        }
    }

    [Fact]
    public void LocateVsDevCmd_VsWhereMissing_Null()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", null);
        using var vsw = new VsWhereScope(tmp.At("no-vswhere.exe"));

        Assert.Null(Msvc.LocateVsDevCmd());
    }

    [Fact] // Exec applies the delta and drops NoDefault... in the child
    public void Exec_ChildSeesDelta_AndNoDefaultRemoved()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", Bat(tmp, "set RB_TEST_NEW=hello"));
        env.Set(NoDefault, "1");
        string dump = Bat(tmp, "set > \"%~1\"");
        string outFile = tmp.At("env.txt");

        int rc = Msvc.Exec([dump, outFile]);

        Assert.Equal(0, rc);
        string dumped = File.ReadAllText(outFile);
        Assert.Contains("RB_TEST_NEW=hello", dumped);
        Assert.DoesNotContain($"{NoDefault}=", dumped);
    }

    [Fact]
    public void Exec_PropagatesChildExitCode()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", Bat(tmp)); // no-op stub, exits 0

        int rc = Msvc.Exec(["cmd", "/c", "exit", "7"]);

        Assert.Equal(7, rc);
    }

    [Fact] // Exec resolves a .cmd shim off the activated PATH
    public void Exec_ResolvesCmdShimOnActivatedPath()
    {
        using var tmp = new TempDir();
        string shimDir = tmp.At("shim");
        Directory.CreateDirectory(shimDir);
        File.WriteAllText(Path.Combine(shimDir, "hello.cmd"), "@echo off\r\nexit /b 42\r\n");
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", Bat(tmp, $"set PATH={shimDir};%PATH%"));

        int rc = Msvc.Exec(["hello"]);

        Assert.Equal(42, rc);
    }

    [Fact] // --vsver flag > RBMANAGER_VSVER > latest (null)
    public void EffectiveVsVer_FlagBeatsEnvBeatsLatest()
    {
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSVER", null);
        Assert.Null(Msvc.EffectiveVsVer(null));
        Assert.Equal("2022", Msvc.EffectiveVsVer("2022"));

        env.Set("RBMANAGER_VSVER", "2019");
        Assert.Equal("2019", Msvc.EffectiveVsVer(null));
        Assert.Equal("2022", Msvc.EffectiveVsVer("2022"));
        // explicit latest overrides the env var back to newest
        Assert.Null(Msvc.EffectiveVsVer("latest"));
    }

    [Fact]
    public void EffectiveVsVer_UnknownYear_Throws()
    {
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSVER", null);
        var ex = Assert.Throws<InvalidOperationException>(() => Msvc.EffectiveVsVer("2020"));
        Assert.Equal(
            "unknown Visual Studio version '2020' (expected 2017, 2019, 2022, 2026, or latest)",
            ex.Message);
        // a bad env var fails the same way
        env.Set("RBMANAGER_VSVER", "vs2022");
        Assert.Throws<InvalidOperationException>(() => Msvc.EffectiveVsVer(null));
    }

    [Fact] // RBMANAGER_VSDEVCMD still short-circuits discovery
    public void Enable_WithVsVer_StubStillWins()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", Bat(tmp, "set RB_TEST_NEW=hello"));
        using var cap = new ConsoleCapture();

        int rc = Msvc.Enable("powershell", "2019");

        Assert.Equal(0, rc);
        Assert.Contains("$env:RB_TEST_NEW = 'hello'", cap.OutLines);
    }

    [Fact] // requested year absent -> names the year, exit 1
    public void EnableAndExec_RequestedYearMissing_WarnNamesYear()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", null); // force real discovery
        env.Set("RBMANAGER_VSVER", null);
        using var vsw = new VsWhereScope(tmp.At("no-vswhere.exe"));

        using (var cap = new ConsoleCapture())
        {
            int rc = Msvc.Enable("powershell", "2019");
            Assert.Equal(1, rc);
            Assert.Equal("", cap.Out);
            Assert.Contains("no Visual Studio 2019 C++ toolchain found", cap.Err);
            Assert.Contains("winget install Microsoft.VisualStudio.2019.BuildTools", cap.Err);
        }

        using (var cap = new ConsoleCapture())
        {
            int rc = Msvc.Exec(["cmd", "/c", "echo", "x"], "2017");
            Assert.Equal(1, rc);
            Assert.Contains("no Visual Studio 2017 C++ toolchain found", cap.Err);
        }
    }

    [Fact] // no vswhere -> list warns like enable/exec, exit 1
    public void List_NoToolchain_WarnOnStderr()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSVER", null);
        using var vsw = new VsWhereScope(tmp.At("no-vswhere.exe"));
        using var cap = new ConsoleCapture();

        int rc = Msvc.List();

        Assert.Equal(1, rc);
        Assert.Equal("", cap.Out);
        Assert.Contains("no Visual Studio C++ toolchain found", cap.Err);
    }

    [Fact] // Dispatch routes a parsed request to the right operation
    public void Dispatch_RoutesEnableAndCommand()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", Bat(tmp, "set RB_TEST_NEW=hello"));

        using (var cap = new ConsoleCapture())
        {
            Assert.Equal(0, Msvc.Dispatch(Msvc.Parse(["enable", "cmd"])!.Value));
            Assert.Contains("set \"RB_TEST_NEW=hello\"", cap.OutLines);
        }

        Assert.Equal(7, Msvc.Dispatch(Msvc.Parse(["cmd", "/c", "exit", "7"])!.Value));
    }

    [Fact] // LIBCLANG_PATH points at the x64 copy, never the ARM64 one
    public void LibclangPathToSet_PrefersX64_AndSkipsWhenAbsent()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("LIBCLANG_PATH", null);
        string bat = VsLayoutBat(tmp, "vs");

        Assert.Null(Msvc.LibclangPathToSet(bat)); // no Llvm tree at all

        FakeLibclang(tmp, "vs", "ARM64");
        Assert.Null(Msvc.LibclangPathToSet(bat)); // ARM64 alone is not a match

        FakeLibclang(tmp, "vs", "x64");
        Assert.Equal(tmp.At("vs", "VC", "Tools", "Llvm", "x64", "bin"),
            Msvc.LibclangPathToSet(bat));
    }

    [Fact] // a LIBCLANG_PATH the user already set wins
    public void LibclangPathToSet_UserValue_NotOverridden()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("LIBCLANG_PATH", @"C:\mine");
        string bat = VsLayoutBat(tmp, "vs");
        FakeLibclang(tmp, "vs", "x64");

        Assert.Null(Msvc.LibclangPathToSet(bat));
    }

    [Fact] // both surfaces carry LIBCLANG_PATH into the activation
    public void EnableAndExec_SetLibclangPath()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("LIBCLANG_PATH", null);
        FakeLibclang(tmp, "vs", "x64");
        env.Set("RBMANAGER_VSDEVCMD", VsLayoutBat(tmp, "vs"));
        string expected = tmp.At("vs", "VC", "Tools", "Llvm", "x64", "bin");

        using (var cap = new ConsoleCapture())
        {
            Assert.Equal(0, Msvc.Enable("powershell"));
            Assert.Contains($"$env:LIBCLANG_PATH = '{expected}'", cap.OutLines);
        }

        string dump = Bat(tmp, "set > \"%~1\"");
        string outFile = tmp.At("env.txt");
        Assert.Equal(0, Msvc.Exec([dump, outFile]));
        Assert.Contains($"LIBCLANG_PATH={expected}", File.ReadAllText(outFile));
    }

    [Fact] // an SDK whose libs are on disk activates normally
    public void EnableAndExec_SdkLibsPresent_Activates()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("LIBCLANG_PATH", null);
        (string dir, string version) = FakeSdk(tmp, withLibs: true);
        env.Set("RBMANAGER_VSDEVCMD", VsLayoutBat(tmp, "vs",
            $"set WindowsSdkDir={dir}", $"set WindowsSDKLibVersion={version}"));

        using var cap = new ConsoleCapture();
        Assert.Equal(0, Msvc.Enable("powershell"));
        Assert.Equal(0, Msvc.Exec(["cmd", "/c", "exit", "0"]));
    }

    [Fact] // the component is installed but its libs are not
    public void EnableAndExec_SdkLibsMissing_WarnOnStderr()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("LIBCLANG_PATH", null);
        (string dir, string version) = FakeSdk(tmp, withLibs: false);
        env.Set("RBMANAGER_VSDEVCMD", VsLayoutBat(tmp, "vs",
            $"set WindowsSdkDir={dir}", $"set WindowsSDKVersion={version}"));

        using (var cap = new ConsoleCapture())
        {
            Assert.Equal(1, Msvc.Enable("powershell"));
            Assert.Equal("", cap.Out);
            Assert.Contains("no Windows SDK libraries", cap.Err);
        }

        using (var cap = new ConsoleCapture())
        {
            Assert.Equal(1, Msvc.Exec(["cmd", "/c", "exit", "0"]));
            Assert.Contains("Windows 11 SDK", cap.Err);
        }
    }

    [Fact] // VsDevCmd reporting no SDK change leaves the check inert
    public void WindowsSdkLibsPresent_NoSdkVarsInDelta_True() =>
        Assert.True(Msvc.WindowsSdkLibsPresent(
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["PATH"] = @"C:\x",
            }));

    [Fact] // a clang-cl ruby without clang-cl stops both surfaces
    public void EnableAndExec_ClangClMissing_WarnOnStderr()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", Bat(tmp));
        env.Set("PATH", PathWith(FakeRuby(tmp, "clang", "clang-cl -nologo")));

        using (var cap = new ConsoleCapture())
        {
            Assert.Equal(1, Msvc.Enable("powershell"));
            Assert.Equal("", cap.Out);
            Assert.Contains("Microsoft.VisualStudio.Component.VC.Llvm.Clang", cap.Err);
        }

        using (var cap = new ConsoleCapture())
        {
            Assert.Equal(1, Msvc.Exec(["gem", "install", "x"]));
            Assert.Contains("C++ Clang Compiler for Windows", cap.Err);
        }
    }

    [Theory] // the fix is for the install in use, unless it is too old to help
    [InlineData("17.0", true)]
    [InlineData("18.0", true)]
    [InlineData("16.0", false)]
    [InlineData("15.0", false)]
    public void Exec_ClangClMissing_PrintsCommandForTheInstall(string vs, bool modify)
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        using var vsw = new VsWhereScope(tmp.At("Installer", "vswhere.exe"));
        env.Set("RBMANAGER_VSDEVCMD", VsLayoutBat(tmp, "vs", $"set VisualStudioVersion={vs}"));
        env.Set("PATH", PathWith(FakeRuby(tmp, "clang", "clang-cl -nologo")));
        using var cap = new ConsoleCapture();

        Assert.Equal(1, Msvc.Exec(["gem"]));

        string command = $"& \"{tmp.At("Installer", "setup.exe")}\" modify " +
            $"--installPath \"{tmp.At("vs")}\" " +
            "--add Microsoft.VisualStudio.Component.VC.Llvm.Clang --passive";
        if (modify) Assert.Contains(command, cap.Err);
        else Assert.DoesNotContain("modify", cap.Err);
        Assert.Equal(!modify,
            cap.Err.Contains("winget install Microsoft.VisualStudio.2022.BuildTools"));
    }

    [Theory] // found wherever it is: the activated VS or the user's own PATH
    [InlineData(true)]
    [InlineData(false)]
    public void EnableAndExec_ClangClPresent_Activates(bool fromVs)
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        string llvm = tmp.At("llvm");
        Directory.CreateDirectory(llvm);
        File.WriteAllText(Path.Combine(llvm, "clang-cl.exe"), "");
        string ruby = FakeRuby(tmp, "clang", "clang-cl -nologo");
        env.Set("RBMANAGER_VSDEVCMD",
            fromVs ? Bat(tmp, $"set PATH={llvm};%PATH%") : Bat(tmp));
        env.Set("PATH", fromVs ? PathWith(ruby) : PathWith(ruby, llvm));

        using var cap = new ConsoleCapture();
        Assert.Equal(0, Msvc.Enable("powershell"));
        Assert.Equal(42, Msvc.Exec(["gem", "install", "x"]));
    }

    [Fact] // the ruby that runs the command decides, not the first installed
    public void Exec_ClangClCheck_FollowsTheRubyOfTheCommand()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        string clang = FakeRuby(tmp, "clang", "clang-cl -nologo");
        string cl = FakeRuby(tmp, "cl", "cl -nologo");
        env.Set("RBMANAGER_VSDEVCMD", Bat(tmp));
        using var cap = new ConsoleCapture();

        env.Set("PATH", PathWith(cl, clang));
        Assert.Equal(42, Msvc.Exec(["gem"]));
        Assert.Equal(1, Msvc.Exec([Path.Combine(clang, "gem.cmd")]));

        env.Set("PATH", PathWith(clang, cl));
        Assert.Equal(1, Msvc.Exec(["gem"]));
        Assert.Equal(42, Msvc.Exec([Path.Combine(cl, "gem.cmd")]));
    }

    [Fact] // the recorded CC without flags; null for anything but an mswin ruby
    public void RubyCompiler_ReadsRbconfig()
    {
        using var tmp = new TempDir();
        string ruby = FakeRuby(tmp, "clang", "clang-cl -nologo -source-charset:utf-8");
        string bare = FakeRuby(tmp, "bare", "cl");
        string shim = tmp.At("shims");
        Directory.CreateDirectory(shim);
        File.WriteAllText(Path.Combine(shim, "ruby.exe"), "");

        Assert.Equal("clang-cl", Msvc.RubyCompiler(ruby));
        Assert.Equal("clang-cl", Msvc.RubyCompiler($";\"{ruby}\";"));
        Assert.Equal("cl", Msvc.RubyCompiler(bare));
        Assert.Null(Msvc.RubyCompiler(""));
        Assert.Null(Msvc.RubyCompiler($"{shim};{ruby}"));
    }

    [Fact] // an argument with spaces survives as one argument
    public void Exec_QuotesArgumentWithSpaces()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope();
        env.Set("RBMANAGER_VSDEVCMD", Bat(tmp)); // no-op stub
        string echo = Bat(tmp, ">\"%~2\" echo %~1");
        string outFile = tmp.At("arg.txt");

        int rc = Msvc.Exec([echo, "a b c", outFile]);

        Assert.Equal(0, rc);
        Assert.Equal("a b c", File.ReadAllText(outFile).Trim());
    }
}
