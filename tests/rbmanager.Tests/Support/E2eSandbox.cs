using Microsoft.Win32;

namespace RbManager.Tests.Support;

// A per-test scratch root and HKCU subkey for E2E runs. Unlike RbSandbox it
// does not touch the test process environment; the redirection is passed to
// each child rb.exe invocation, so E2E tests run in parallel. The VC++
// Redistributable probe is redirected to a scratch subkey seeded as
// "installed" (and the DLL fallback to a nonexistent path), the host is
// pinned to x64, and PATH carries no ruby, so children never consult the
// host machine's real state.
internal sealed class E2eSandbox : IDisposable
{
    private readonly TempDir _tmp = new("e2e");
    private readonly string _vcSub = $@"Software\rbmanager-tests\{Guid.NewGuid():N}";
    private readonly Dictionary<string, string> _extraEnv;

    public string Root => _tmp.Path;
    public string Rubies => Path.Combine(Root, "rubies");
    public string EnvKey { get; } = $@"Software\rbmanager-tests\{Guid.NewGuid():N}";

    public E2eSandbox()
    {
        RbSandbox.SeedVcRedist(_vcSub);
        _extraEnv = new Dictionary<string, string>
        {
            ["RBMANAGER_VC_REDIST_KEY"] = _vcSub,
            ["RBMANAGER_VCRUNTIME"] = Path.Combine(Root, "no-vcruntime140.dll"),
            ["RBMANAGER_OS_ARCH"] = "X64",
            ["PATH"] = Environment.SystemDirectory,
            ["RBMANAGER_HOME"] = Home,
            ["CLAUDE_CONFIG_DIR"] = "",
            ["CODEX_HOME"] = "",
        };
        Directory.CreateDirectory(Home);
    }

    // The user profile `rb skill` and the setup hint look in.
    public string Home => Path.Combine(Root, "home");

    // Blanks the x64 pin, so the child reads the real OSArchitecture.
    // Dropping the key would pass on whatever the test process inherited.
    public void UseHostArchitecture() => _extraEnv["RBMANAGER_OS_ARCH"] = "";

    // Points the child at a binary index file.
    public void UseIndex(string path) => _extraEnv["RBMANAGER_INDEX_URL"] = path;

    public RbResult Run(params string[] args) => RunExe(Rb.Exe, args);
    public RbResult RunExe(string exe, params string[] args) =>
        Rb.RunExe(exe, Root, EnvKey, _extraEnv, args);

    // Flips the sandbox to look like a machine without the VC++ runtime.
    public void RemoveVcRedist() =>
        Registry.CurrentUser.DeleteSubKeyTree(_vcSub, throwOnMissingSubKey: false);

    // A ruby-* fixture zip written under the sandbox (outside rubies).
    public string MakeZip(string rootName) =>
        Zips.WriteRuby(Path.Combine(Root, "_src", $"{rootName}.zip"), rootName);

    public string? WrittenPath()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(EnvKey);
        return key?.GetValue("Path", null, RegistryValueOptions.DoNotExpandEnvironmentNames)
            as string;
    }

    public void Dispose()
    {
        _tmp.Dispose();
        foreach (string sub in new[] { EnvKey, _vcSub })
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(sub, throwOnMissingSubKey: false); }
            catch { /* best effort */ }
        }
    }
}
