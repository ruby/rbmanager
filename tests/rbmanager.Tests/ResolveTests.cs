using RbManager.Tests.Support;

namespace RbManager.Tests;

// Program.Resolve over a seeded rubies directory. Serial because it
// redirects the install root via RBMANAGER_ROOT. One test pins a known
// limitation: an exact full name has no precedence over a longer one.
[Trait("Category", "Integration")]
[Collection(Serial.Name)]
public class ResolveTests
{
    private const string V405 = "ruby-4.0.5-x64-mswin64_140";
    private const string V410 = "ruby-4.1.0-x64-mswin64_140";

    [Fact]
    public void ExactFullName()
    {
        using var sb = new RbSandbox();
        sb.Seed(V405, V410);
        Assert.Equal(V405, Program.Resolve(V405));
    }

    [Fact]
    public void UniqueSubstring()
    {
        using var sb = new RbSandbox();
        sb.Seed(V405, V410);
        Assert.Equal(V405, Program.Resolve("4.0.5"));
    }

    [Fact]
    public void CaseInsensitiveSubstring()
    {
        using var sb = new RbSandbox();
        sb.Seed(V405, V410);
        Assert.Equal(V405, Program.Resolve("RUBY-4.0"));
    }

    [Fact]
    public void NoMatch_Throws()
    {
        using var sb = new RbSandbox();
        sb.Seed(V405, V410);
        var ex = Assert.Throws<InvalidOperationException>(() => Program.Resolve("9.9"));
        Assert.Equal("no installed ruby matches '9.9'", ex.Message);
    }

    [Fact] // ambiguous match lists both in sorted order
    public void AmbiguousSubstring_ListsSortedMatches()
    {
        using var sb = new RbSandbox();
        sb.Seed(V410, V405); // seeded out of order; enumeration sorts
        var ex = Assert.Throws<InvalidOperationException>(() => Program.Resolve("4."));
        Assert.Equal($"'4.' is ambiguous: {V405}, {V410}", ex.Message);
    }

    [Fact] // exact match still ambiguous vs a superstring
    public void ExactNameThatIsSubstringOfAnother_IsAmbiguous()
    {
        const string a = "ruby-3.4.0-x64-mswin64_140";
        const string b = "ruby-3.4.0-x64-mswin64_140-rc1"; // contains a
        using var sb = new RbSandbox();
        sb.Seed(a, b);
        var ex = Assert.Throws<InvalidOperationException>(() => Program.Resolve(a));
        Assert.Contains("is ambiguous", ex.Message);
        Assert.Contains(a, ex.Message);
        Assert.Contains(b, ex.Message);
    }

    [Fact] // no rubies directory behaves as empty
    public void NoRubiesDirectory_NoMatch()
    {
        using var sb = new RbSandbox(); // nothing seeded, rubies dir absent
        var ex = Assert.Throws<InvalidOperationException>(() => Program.Resolve("anything"));
        Assert.Equal("no installed ruby matches 'anything'", ex.Message);
    }

    // Reissued packages (ruby/actions SIGNING.md): same version and
    // platform differing only in the trailing numeric revision resolve
    // to the newest reissue instead of erroring as ambiguous.

    private const string R345 = "ruby-3.4.5-x64-mswin64_140";
    private const string R345r1 = "ruby-3.4.5-1-x64-mswin64_140";
    private const string R345r2 = "ruby-3.4.5-2-x64-mswin64_140";

    [Fact]
    public void RevisionsOfSameVersion_PickHighest()
    {
        using var sb = new RbSandbox();
        sb.Seed(R345, R345r2, R345r1);
        Assert.Equal(R345r2, Program.Resolve("3.4.5"));
    }

    [Fact] // revisions compare numerically, not lexicographically
    public void RevisionsCompareNumerically()
    {
        using var sb = new RbSandbox();
        sb.Seed(R345r2, "ruby-3.4.5-10-x64-mswin64_140");
        Assert.Equal("ruby-3.4.5-10-x64-mswin64_140", Program.Resolve("3.4.5"));
    }

    [Fact] // the superseded original stays reachable by its full name
    public void SupersededOriginal_FullNameStillResolves()
    {
        using var sb = new RbSandbox();
        sb.Seed(R345, R345r1);
        Assert.Equal(R345, Program.Resolve(R345));
    }

    [Fact] // revision preference never crosses version boundaries
    public void RevisionPreference_DifferentVersionsStayAmbiguous()
    {
        using var sb = new RbSandbox();
        sb.Seed(R345, R345r1, "ruby-3.4.51-x64-mswin64_140"); // also contains "3.4.5"
        var ex = Assert.Throws<InvalidOperationException>(() => Program.Resolve("3.4.5"));
        Assert.Contains("is ambiguous", ex.Message);
    }

    [Fact] // a prerelease is a different ruby, not a revision of the release
    public void RevisionPreference_PrereleaseStaysAmbiguous()
    {
        using var sb = new RbSandbox();
        sb.Seed("ruby-3.4.0-x64-mswin64_140", "ruby-3.4.0-rc1-x64-mswin64_140");
        var ex = Assert.Throws<InvalidOperationException>(() => Program.Resolve("3.4.0"));
        Assert.Contains("is ambiguous", ex.Message);
    }

    // preferNative, which `use` passes, on an ARM64 host.

    private const string A3412 = "ruby-3.4.12-arm64-mswin64_140";
    private const string X3412 = "ruby-3.4.12-x64-mswin64_140";
    private const string X3413 = "ruby-3.4.13-x64-mswin64_140";
    private const string X3311 = "ruby-3.3.11-x64-mswin64_140";

    private static EnvScope Arm64Host()
    {
        var env = new EnvScope();
        env.Set("RBMANAGER_OS_ARCH", "Arm64");
        return env;
    }

    [Fact] // an arm64 match hides the x64 ones, even a newer version
    public void PreferNative_Arm64Host_Arm64HidesX64()
    {
        using var sb = new RbSandbox();
        using var env = Arm64Host();
        sb.Seed(A3412, X3412, X3413);
        Assert.Equal(A3412, Program.Resolve("3.4.12", preferNative: true));
        Assert.Equal(A3412, Program.Resolve("3.4", preferNative: true));
    }

    [Fact] // without an arm64 match the x64 ones resolve as before
    public void PreferNative_Arm64Host_FallsBackToX64()
    {
        using var sb = new RbSandbox();
        using var env = Arm64Host();
        sb.Seed(A3412, X3311);
        Assert.Equal(X3311, Program.Resolve("3.3", preferNative: true));
    }

    [Fact] // a full x64 name is still that build
    public void PreferNative_Arm64Host_FullX64Name()
    {
        using var sb = new RbSandbox();
        using var env = Arm64Host();
        sb.Seed(A3412, X3412);
        Assert.Equal(X3412, Program.Resolve(X3412, preferNative: true));
    }

    [Fact] // the preference never decides between arm64 builds
    public void PreferNative_Arm64Host_Arm64VersionsStayAmbiguous()
    {
        using var sb = new RbSandbox();
        using var env = Arm64Host();
        sb.Seed(A3412, "ruby-3.4.11-arm64-mswin64_140", X3413);
        var ex = Assert.Throws<InvalidOperationException>(
            () => Program.Resolve("3.4.1", preferNative: true));
        Assert.Equal(
            $"'3.4.1' is ambiguous: ruby-3.4.11-arm64-mswin64_140, {A3412}", ex.Message);
    }

    [Fact] // across platforms the exact version beats the platform order
    public void PreferNative_Arm64Host_ExactVersionBeatsPlatform()
    {
        const string x341 = "ruby-3.4.1-x64-mswin64_140";
        using var sb = new RbSandbox();
        using var env = Arm64Host();
        sb.Seed(A3412, x341, X3412);
        Assert.Equal(x341, Program.Resolve("3.4.1", preferNative: true));
        Assert.Equal(A3412, Program.Resolve("3.4.12", preferNative: true));
    }

    [Fact] // an exact version is not ambiguous with a longer patch number
    public void PreferNative_SinglePlatform_ExactVersionBeatsLongerPatch()
    {
        const string x341 = "ruby-3.4.1-x64-mswin64_140";
        using var sb = new RbSandbox();
        sb.Seed(x341, X3412);
        Assert.Equal(x341, Program.Resolve("3.4.1", preferNative: true));

        using var env = Arm64Host();
        Assert.Equal(x341, Program.Resolve("3.4.1", preferNative: true));
    }

    [Theory] // 3.4.12 contains each of these, but does not start with them
    [InlineData("4.1")]
    [InlineData("4")]
    [InlineData("4.")]
    [InlineData("ruby-4.1")]
    public void PreferNative_VersionPrefixBeatsSubstring(string query)
    {
        using var sb = new RbSandbox();
        sb.Seed(X3412, V410);
        Assert.Equal(V410, Program.Resolve(query, preferNative: true));
    }

    [Theory] // a version takes its newest release and names the others
    [InlineData("4")]
    [InlineData("4.")]
    [InlineData("4.1")]
    [InlineData("ruby-4.1")]
    public void PreferNative_Version_PicksNewestReleaseAndWarns(string query)
    {
        const string v419 = "ruby-4.1.9-x64-mswin64_140";
        const string v4110 = "ruby-4.1.10-x64-mswin64_140";
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        sb.Seed(X3412, V410, v419, v4110);
        Assert.Equal(v4110, Program.Resolve(query, preferNative: true));
        Assert.Equal($"warning: '{query}' also matches {V410}, {v419}, " +
            "picking the newest release", cap.Err.Trim());
    }

    [Fact] // a major version crosses series
    public void PreferNative_MajorOnly_PicksNewestSeries()
    {
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        sb.Seed(V405, V410);
        Assert.Equal(V410, Program.Resolve("4", preferNative: true));
        Assert.Contains(V405, cap.Err);
    }

    [Theory] // a release wins over a prerelease and a snapshot
    [InlineData("4.1")]
    [InlineData("4.1.0")]
    public void PreferNative_Version_PicksReleaseOverPrereleaseAndSnapshot(string query)
    {
        const string rc = "ruby-4.1.0-rc1-x64-mswin64_140";
        const string dev = "ruby-4.1.0dev-20261201-abcdef0123-x64-mswin64_140";
        using var sb = new RbSandbox();
        using var cap = new ConsoleCapture();
        sb.Seed(rc, dev);
        Assert.Throws<InvalidOperationException>(
            () => Program.Resolve(query, preferNative: true));

        sb.Seed(V410);
        Assert.Equal(V410, Program.Resolve(query, preferNative: true));
        Assert.Contains(rc, cap.Err);
        Assert.Contains(dev, cap.Err);
    }

    [Fact] // "11" starts neither version, so newest does not apply
    public void PreferNative_MiddleOfVersion_StaysAmbiguous()
    {
        const string x3411 = "ruby-3.4.11-x64-mswin64_140";
        using var sb = new RbSandbox();
        sb.Seed(x3411, X3311);
        var ex = Assert.Throws<InvalidOperationException>(
            () => Program.Resolve("11", preferNative: true));
        Assert.Equal($"'11' is ambiguous: {X3311}, {x3411}", ex.Message);
    }

    [Fact] // newest never decides between platforms
    public void PreferNative_X64Host_TwoPlatformsStayAmbiguous()
    {
        using var sb = new RbSandbox();
        sb.Seed(A3412, X3413);
        Assert.Throws<InvalidOperationException>(
            () => Program.Resolve("3.4", preferNative: true));
    }

    [Fact] // the version is settled before the platform
    public void PreferNative_Arm64Host_VersionPrefixBeatsPlatform()
    {
        using var sb = new RbSandbox();
        using var env = Arm64Host();
        sb.Seed(A3412, V410);
        Assert.Equal(V410, Program.Resolve("4.1", preferNative: true));
    }

    [Theory] // a release beats the platform order, an arm64 one still first
    [InlineData("ruby-4.1.0-rc1-arm64-mswin64_140", V410)]
    [InlineData("ruby-4.1.1dev-20261201-abcdef0123-arm64-mswin64_140", V410)]
    [InlineData("ruby-4.1.0-arm64-mswin64_140", "ruby-4.1.0-arm64-mswin64_140")]
    public void PreferNative_Arm64Host_ReleaseBeatsPlatform(string arm64, string expected)
    {
        using var sb = new RbSandbox();
        using var env = Arm64Host();
        sb.Seed(arm64, V410);
        Assert.Equal(expected, Program.Resolve("4.1", preferNative: true));
    }

    [Fact] // a query that starts no version still matches anywhere in the name
    public void PreferNative_SubstringStillResolves()
    {
        using var sb = new RbSandbox();
        sb.Seed(X3412, V410);
        Assert.Equal(X3412, Program.Resolve("4.12", preferNative: true));
    }

    [Fact] // uninstall's resolution matches anywhere in the name
    public void NotPreferred_VersionPrefixStaysAmbiguous()
    {
        using var sb = new RbSandbox();
        sb.Seed(X3412, V410);
        var ex = Assert.Throws<InvalidOperationException>(() => Program.Resolve("4.1"));
        Assert.Equal($"'4.1' is ambiguous: {X3412}, {V410}", ex.Message);
    }

    [Fact] // x64 hosts, and uninstall's resolution, are unchanged
    public void PreferNative_X64HostOrNotPreferred_StaysAmbiguous()
    {
        using var sb = new RbSandbox();
        sb.Seed(A3412, X3412);
        Assert.Throws<InvalidOperationException>(
            () => Program.Resolve("3.4.12", preferNative: true));

        using var env = Arm64Host();
        var ex = Assert.Throws<InvalidOperationException>(() => Program.Resolve("3.4.12"));
        Assert.Equal($"'3.4.12' is ambiguous: {A3412}, {X3412}", ex.Message);
    }
}
