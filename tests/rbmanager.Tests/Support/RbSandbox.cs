using Microsoft.Win32;

namespace RbManager.Tests.Support;

// A redirected %LOCALAPPDATA%\Ruby for in-process Program tests: a temp root
// wired to RBMANAGER_ROOT, plus a scratch HKCU subkey wired to
// RBMANAGER_ENV_KEY so UserPath.Ensure never touches the real user PATH.
// The VC++ Redistributable probe is redirected to a scratch subkey seeded
// as "installed" for both runtimes, and the host is pinned to x64, so
// tests never depend on the host machine's real state. Only safe inside
// the Serial collection (it mutates process env vars).
internal sealed class RbSandbox : IDisposable
{
    private readonly TempDir _tmp = new("root");
    private readonly EnvScope _env = new();
    private readonly string _regSub;
    private readonly string _vcSub;

    public string Root => _tmp.Path;
    public string Rubies => Path.Combine(Root, "rubies");
    public string Current => Path.Combine(Root, "current");

    public RbSandbox()
    {
        _regSub = $@"Software\rbmanager-tests\{Guid.NewGuid():N}";
        _vcSub = $@"Software\rbmanager-tests\{Guid.NewGuid():N}";
        SeedVcRedist(_vcSub);
        _env.Set("RBMANAGER_ROOT", Root);
        _env.Set("RBMANAGER_ENV_KEY", _regSub);
        _env.Set("RBMANAGER_VC_REDIST_KEY", _vcSub);
        _env.Set("RBMANAGER_VCRUNTIME", Path.Combine(Root, "no-vcruntime140.dll"));
        _env.Set("RBMANAGER_OS_ARCH", "X64");
        Directory.CreateDirectory(Home);
        _env.Set("RBMANAGER_HOME", Home);
        _env.Set("CLAUDE_CONFIG_DIR", null);
        _env.Set("CODEX_HOME", null);
    }

    // The user profile `rb skill` and the setup hint look in.
    public string Home => Path.Combine(Root, "home");

    // The Runtimes key the x64 package leaves on ARM64 Windows.
    internal static void SeedVcRedist(string sub)
    {
        foreach (string runtime in new[] { "x64", "ARM64" })
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"{sub}\{runtime}", writable: true);
            key.SetValue("Installed", 1, RegistryValueKind.DWord);
            key.SetValue("Version", "v14.99.0.0");
        }
    }

    // Creates rubies\<name> (with a bin subdir) without going through install.
    public string Seed(string name)
    {
        string dir = Path.Combine(Rubies, name);
        Directory.CreateDirectory(Path.Combine(dir, "bin"));
        return dir;
    }

    public void Seed(params string[] names)
    {
        foreach (string n in names) Seed(n);
    }

    // Points the current junction at rubies\<name>, as SwitchTo would.
    public void Activate(string name) =>
        Junction.Create(Current, Path.Combine(Rubies, name));

    // The raw PATH value UserPath.Ensure wrote to the scratch key (or null).
    public string? WrittenPath()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_regSub);
        return key?.GetValue("Path", null, RegistryValueOptions.DoNotExpandEnvironmentNames)
            as string;
    }

    public void Dispose()
    {
        _env.Dispose();
        _tmp.Dispose();
        foreach (string sub in new[] { _regSub, _vcSub })
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(sub, throwOnMissingSubKey: false); }
            catch { /* best effort */ }
        }
    }
}
