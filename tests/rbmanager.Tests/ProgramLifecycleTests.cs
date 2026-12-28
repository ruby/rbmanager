using System.Reflection;
using RbManager.Tests.Support;

namespace RbManager.Tests;

// Install / list / use / uninstall against a redirected root with
// the PATH write routed to a scratch key. Serial (env vars + console).
[Trait("Category", "Integration")]
[Collection(Serial.Name)]
public class ProgramLifecycleTests
{
    private const string V999 = "ruby-9.9.9-x64-mswin64_140";
    private const string V405 = "ruby-4.0.5-x64-mswin64_140";
    private const string V410 = "ruby-4.1.0-x64-mswin64_140";

    private static string MakeZip(RbSandbox sb, string rootName) =>
        Zips.WriteRuby(Path.Combine(sb.Root, "_src", $"{rootName}.zip"), rootName);

    private static byte[] EmbeddedTrustHook()
    {
        using Stream res = typeof(Program).Assembly
            .GetManifestResourceStream("operating_system.rb")!;
        using var ms = new MemoryStream();
        res.CopyTo(ms);
        return ms.ToArray();
    }

    [Fact]
    public async Task InstallLocalZip_ExtractsSwitchesAndEnsuresPath()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        string zip = MakeZip(sb, V999);

        int rc = await Program.Install(zip);

        Assert.Equal(0, rc);
        Assert.True(Directory.Exists(Path.Combine(sb.Rubies, V999)));
        Assert.Equal(V999, Program.CurrentTarget());
        Assert.Contains(Path.Combine(sb.Current, "bin"), sb.WrittenPath());
        Assert.Contains($"Installed {V999}", cap.Out);
    }

    [Fact]
    public async Task InstallLocalZip_InjectsTrustHookByteIdentical()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        string zip = MakeZip(sb, V999);

        await Program.Install(zip);

        string hook = Path.Combine(sb.Rubies, V999,
            "lib", "ruby", "site_ruby", "rubygems", "defaults", "operating_system.rb");
        Assert.True(File.Exists(hook));
        Assert.Equal(EmbeddedTrustHook(), File.ReadAllBytes(hook));
    }

    [Fact]
    public async Task InstallTwice_ThrowsAlreadyInstalled_LeavesTreeIntact()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        string zip = MakeZip(sb, V999);
        await Program.Install(zip);
        string marker = Path.Combine(sb.Rubies, V999, "bin", "ruby.exe");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Program.Install(zip));

        Assert.Equal($"{V999} is already installed", ex.Message);
        Assert.True(File.Exists(marker)); // untouched
    }

    [Fact] // install always switches current to the new one
    public async Task InstallSecondVersion_SwitchesCurrent()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        await Program.Install(MakeZip(sb, V405));
        Assert.Equal(V405, Program.CurrentTarget());

        await Program.Install(MakeZip(sb, V410));

        Assert.Equal(V410, Program.CurrentTarget());
    }

    [Fact]
    public async Task InstallFromUrl_InstallsAndDeletesTempDownload()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        byte[] zipBytes = File.ReadAllBytes(MakeZip(sb, V999));
        using var server = new LoopbackZipServer(zipBytes, $"/{V999}.zip");
        string tempDownload = Path.Combine(Path.GetTempPath(), $"{V999}.zip");

        int rc = await Program.Install(server.ZipUrl);

        Assert.Equal(0, rc);
        Assert.True(Directory.Exists(Path.Combine(sb.Rubies, V999)));
        Assert.False(File.Exists(tempDownload)); // finally-deleted
    }

    [Fact]
    public async Task InstallFromUrl_404_Throws_NoInstall_NoLeftover()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        using var server = new LoopbackZipServer([1, 2, 3], "/exists.zip");
        string missingUrl = server.BaseUrl + "missing.zip";
        string tempDownload = Path.Combine(Path.GetTempPath(), "missing.zip");

        await Assert.ThrowsAsync<HttpRequestException>(() => Program.Install(missingUrl));

        Assert.False(Directory.Exists(sb.Rubies) &&
            Directory.EnumerateDirectories(sb.Rubies).Any());
        Assert.False(File.Exists(tempDownload));
    }

    [Fact] // a URL ending in '/' yields an empty temp name
    public async Task InstallFromUrl_EmptyFileName_Throws()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        byte[] zipBytes = File.ReadAllBytes(MakeZip(sb, V999));
        using var server = new LoopbackZipServer(zipBytes, "/");

        await Assert.ThrowsAnyAsync<Exception>(() => Program.Install(server.BaseUrl));
    }

    [Fact]
    public async Task InstallBadRoot_Throws_NothingInstalled()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        string zip = Zips.Write(Path.Combine(sb.Root, "_src", "bad.zip"),
            "python-3.12/", "python-3.12/bin/python.exe");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Program.Install(zip));

        Assert.False(Directory.Exists(Path.Combine(sb.Rubies, "python-3.12")));
    }

    [Fact]
    public void List_NoRubiesDir_PrintsNothing()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();

        int rc = Program.List();

        Assert.Equal(0, rc);
        Assert.Equal("", cap.Out);
    }

    [Fact]
    public void List_TwoInstalls_OneActive_SortedAndStarred()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        sb.Seed(V410, V405);
        sb.Activate(V405);

        Program.List();

        Assert.Equal([$"* {V405}", $"  {V410}"], cap.OutLines);
    }

    [Fact]
    public void List_NoCurrent_NoStar()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        sb.Seed(V405, V410);

        Program.List();

        Assert.All(cap.OutLines, line => Assert.False(line.StartsWith('*')));
    }

    [Fact]
    public void Use_UniqueQuery_RetargetsAndEnsuresPath()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        sb.Seed(V405, V410);
        sb.Activate(V405);

        int rc = Program.Use("4.1.0");

        Assert.Equal(0, rc);
        Assert.Equal(V410, Program.CurrentTarget());
        Assert.Contains($"Now using {V410}", cap.Out);
        Assert.Contains(Path.Combine(sb.Current, "bin"), sb.WrittenPath());
    }

    [Fact]
    public void Use_Ambiguous_Throws_JunctionUnchanged()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        sb.Seed(V405, V410);
        sb.Activate(V405);

        Assert.Throws<InvalidOperationException>(() => Program.Use("4."));

        Assert.Equal(V405, Program.CurrentTarget());
    }

    [Theory] // use warns as install does when it lands on x64
    [InlineData("3.3", "ruby-3.3.11-x64-mswin64_140", true)]
    [InlineData("3.4", "ruby-3.4.12-arm64-mswin64_140", false)]
    [InlineData("ruby-3.4.12-x64-mswin64_140", "ruby-3.4.12-x64-mswin64_140", false)]
    public void Use_Arm64Host_WarnsOnlyOnFallback(string query, string expected, bool warns)
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        using var env = new EnvScope();
        env.Set("RBMANAGER_OS_ARCH", "Arm64");
        sb.Seed("ruby-3.4.12-arm64-mswin64_140", "ruby-3.4.12-x64-mswin64_140",
            "ruby-3.3.11-x64-mswin64_140");

        Assert.Equal(0, Program.Use(query));

        Assert.Equal(expected, Program.CurrentTarget());
        Assert.Equal(warns
            ? $"warning: no arm64-mswin64_140 build matches '{query}', " +
              "falling back to x64-mswin64_140 under emulation"
            : "", cap.Err.TrimEnd());
    }

    [Fact]
    public void Uninstall_NonActive_RemovesDir_KeepsCurrent()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        sb.Seed(V405, V410);
        sb.Activate(V405);

        int rc = Program.Uninstall("4.1.0");

        Assert.Equal(0, rc);
        Assert.False(Directory.Exists(Path.Combine(sb.Rubies, V410)));
        Assert.Equal(V405, Program.CurrentTarget());
        Assert.Contains($"Uninstalled {V410}", cap.Out);
    }

    [Fact]
    public void Uninstall_Active_RemovesJunctionAndDir_PrintsHint()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        sb.Seed(V405);
        sb.Activate(V405);

        Program.Uninstall("4.0.5");

        Assert.False(Directory.Exists(sb.Current));
        Assert.False(Directory.Exists(Path.Combine(sb.Rubies, V405)));
        Assert.Contains("run `rb use`", cap.Out);
        Assert.Contains($"Uninstalled {V405}", cap.Out);
    }

    [Fact] // git marks the packs of a git-source gem read-only
    public void Uninstall_ReadOnlyEntries_RemovesDir()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        string root = sb.Seed(V405);
        string objects = Path.Combine(root, "lib", ".git", "objects");
        Directory.CreateDirectory(objects);
        string pack = Path.Combine(objects, "pack-1.idx");
        File.WriteAllText(pack, "");
        File.SetAttributes(pack, FileAttributes.ReadOnly | FileAttributes.Hidden);
        new DirectoryInfo(objects).Attributes |= FileAttributes.ReadOnly;
        new DirectoryInfo(root).Attributes |= FileAttributes.ReadOnly;

        int rc = Program.Uninstall("4.0.5");

        Assert.Equal(0, rc);
        Assert.False(Directory.Exists(Path.Combine(sb.Rubies, V405)));
        Assert.Contains($"Uninstalled {V405}", cap.Out);
    }

    [Theory]
    [InlineData("")] // the ruby itself, such as a linked local build
    [InlineData("link")]
    public void Uninstall_Junction_LeavesTargetUntouched(string link)
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        string outside = Path.Combine(sb.Root, "outside");
        Directory.CreateDirectory(outside);
        string file = Path.Combine(outside, "keep.txt");
        File.WriteAllText(file, "");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        string junction = Path.Combine(sb.Rubies, V405, link);
        Directory.CreateDirectory(Path.GetDirectoryName(junction)!);
        Junction.Create(junction, outside);

        // Directory.Delete reports a nested junction as access denied, so
        // only the target is checked.
        Record.Exception(() => Program.Uninstall("4.0.5"));

        Assert.True(File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly));
        File.SetAttributes(file, FileAttributes.Normal); // for the sandbox cleanup
    }

    [Fact]
    public void Uninstall_Ambiguous_Throws_NothingDeleted()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        sb.Seed(V405, V410);

        Assert.Throws<InvalidOperationException>(() => Program.Uninstall("4."));

        Assert.True(Directory.Exists(Path.Combine(sb.Rubies, V405)));
        Assert.True(Directory.Exists(Path.Combine(sb.Rubies, V410)));
    }
}
