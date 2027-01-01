using System.IO.Compression;
using System.Reflection;
using System.Text.RegularExpressions;

namespace RbManager;

internal static class Program
{
    // %LOCALAPPDATA%\Ruby, named after the language like pymanager's
    // %LocalAppData%\Python, not after the tool. Computed per access (not
    // cached in a static initializer) so RBMANAGER_ROOT can redirect the
    // whole layout for tests; the Known Folder API ignores %LOCALAPPDATA%.
    private static string Root =>
        Environment.GetEnvironmentVariable("RBMANAGER_ROOT") is { Length: > 0 } root
            ? root
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ruby");
    private static string Rubies => Path.Combine(Root, "rubies");
    private static string Current => Path.Combine(Root, "current");
    internal static string BinDir => Path.Combine(Root, "bin");

    internal const string ReleasesUrl = "https://github.com/ruby/rbmanager/releases";

    private static async Task<int> Main(string[] args)
    {
        try
        {
            return args switch
            {
                ["setup"] => await Setup(assumeYes: false),
                ["setup", "--yes" or "-y"] => await Setup(assumeYes: true),
                ["install", "--update" or "-u"] => await Update(series: null),
                ["install", "--update" or "-u", var series] => await Update(series),
                ["install", var source] => await Install(source),
                ["list"] => List(),
                ["list", "--remote"] => await ListRemote(),
                ["use", var name] => Use(name),
                ["uninstall", var name] => Uninstall(name),
                // Probing a tool with --version is how a caller identifies
                // the build it got, so answering with usage reads as a
                // broken binary rather than as an old one.
                ["version" or "--version" or "-V"] => Version(),
                // Everything after `msvc` belongs to Msvc's own parser: it
                // owns one reserved word (`enable`) and passes the rest
                // through as the user's command line.
                ["msvc", .. var rest] =>
                    Msvc.Parse(rest) is { } msvc ? Msvc.Dispatch(msvc) : Usage(),
                ["skill", .. var rest] => Skill.Dispatch(rest) ?? Usage(),
                _ => Usage(),
            };
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"rb: {e.Message}");
            return 1;
        }
    }

    private static int Usage()
    {
        Console.WriteLine("""
            usage: rb <command>

              setup [--yes]          copy rb onto PATH and set up the VC++ runtime
              install <version|zip>  install a ruby binary package resolved from the
                                     binary index, or from a zip file or URL
              install --update [<series>]
                                     install the newest build of each installed
                                     series (4.0, 4.1-dev) next to the old one
                                     (also -u)
              list                   list installed rubies
              list --remote          list the builds the binary index offers
              use <version>          switch the active ruby
              uninstall <version>    remove an installed ruby
              msvc <command...>      run a command with the MSVC build env applied
              msvc enable [shell]    print the MSVC build env to eval (cmd|powershell)
              msvc --list            list installed Visual Studio C++ toolchains
                                     (msvc and msvc enable accept --vsver <year>)
              skill setup            install the rbmanager skill for the coding agents
                                     found here (claude, codex, agy)
              skill status           show where the skill is installed and if it is current
              skill remove           remove the skill rb installed
                                     (setup and remove accept --agent <name>, --dry-run)
              skill show             print the guide the skill points agents at
              version               print the rbmanager version
                                     (also --version, -V)
            """);
        return 2;
    }

    // Self-installation: rbmanager is distributed as a bare exe, so `setup`
    // is what makes it durably available instead of an installer. It also
    // checks (and offers to install) the VC++ runtime the official mswin
    // packages depend on; --yes skips the consent prompt for unattended runs.
    private static async Task<int> Setup(bool assumeYes)
    {
        string self = Environment.ProcessPath
            ?? throw new InvalidOperationException("cannot determine own path");
        string binDir = BinDir;
        string dest = Path.Combine(binDir, "rb.exe");
        if (!string.Equals(self, dest, StringComparison.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(binDir);
            File.Copy(self, dest, overwrite: true);
        }
        UserPath.Ensure(binDir);
        Console.WriteLine($"Installed rb to {dest}");
        Console.WriteLine("Open a new terminal to pick up PATH changes.");
        // Writing into another tool's configuration is left to an explicit
        // `rb skill setup`; setup only points at it.
        if (Skill.Pending() is { Length: > 0 } agents)
            Console.WriteLine(
                $"Run `rb skill setup` to teach {string.Join(", ", agents)} how to use rb.");
        return await VcRedist.Ensure(assumeYes);
    }

    internal static async Task<int> Install(string source)
    {
        // Anything that is not a URL or a zip path is a version or tag to
        // resolve through the binary index (BinaryIndex.cs). sha256
        // verification is only possible on this path; a direct URL
        // carries no expected checksum.
        if (IsUrl(source) || LooksLikeZipPath(source))
            return await InstallPackage(source, sha256: null, activate: true, tag: null);
        Build build = await BinaryIndex.Resolve(source);
        Console.WriteLine($"Resolved {source} to {build.Name}");
        WarnIfEmulated(source, build.Name);
        return await Install(build, activate: true, tag: source);
    }

    private static Task<int> Install(Build build, bool activate, string? tag)
    {
        if (!build.Signed)
            Console.Error.WriteLine($"warning: {build.Name} is not code-signed");
        return InstallPackage(build.Url, build.Sha256, activate, tag);
    }

    // Kept inside each ruby installed from the index, holding the tag it
    // was installed by. A name only tells its own series, while a tag such
    // as ruby-dev or 4 moves on to the next one.
    internal const string TagFile = ".rbmanager-tag";

    private static async Task<int> InstallPackage(string source, string? sha256, bool activate,
        string? tag)
    {
        string zip = source;
        string? downloaded = null;
        if (IsUrl(source))
        {
            downloaded = Path.Combine(Path.GetTempPath(), Path.GetFileName(new Uri(source).LocalPath));
            Console.WriteLine($"Downloading {source} ...");
            using var http = new HttpClient();
            await using (var body = await http.GetStreamAsync(source))
            await using (var file = File.Create(downloaded))
            {
                await body.CopyToAsync(file);
            }
            zip = downloaded;
        }

        try
        {
            if (sha256 is not null) await VerifySha256(zip, sha256);
            string name = SingleRootDirectory(zip);
            string dest = Path.Combine(Rubies, name);
            if (Directory.Exists(dest))
                throw new InvalidOperationException($"{name} is already installed");

            Console.WriteLine($"Extracting {name} ...");
            Directory.CreateDirectory(Rubies);
            ZipFile.ExtractToDirectory(zip, Rubies);

            InjectTrustHook(dest);
            if (tag is not null) File.WriteAllText(Path.Combine(dest, TagFile), tag);
            if (activate) SwitchTo(name);

            Console.WriteLine($"Installed {name}");
            if (activate) Console.WriteLine("Open a new terminal to pick up PATH changes.");
            VcRedist.WarnIfMissing(name);
            return 0;
        }
        finally
        {
            if (downloaded is not null) File.Delete(downloaded);
        }
    }

    // pymanager's `py install --update`, except that the newer build goes
    // next to the old one instead of replacing it. Gems live inside each
    // ruby's own tree, so replacing it would take them along. Each
    // installed ruby moves to the newest build its series or its recorded
    // tag resolves to on its own platform, so an x64 ruby on ARM64 stays
    // x64. A named series is followed alone, which keeps `--update 4.0`
    // within 4.0 even for a ruby installed as `4`.
    internal static async Task<int> Update(string? series)
    {
        Followed[] all = InstalledRubies()
            .Select(dir => Follow(Path.GetFileName(dir)) is { } f ? f with { Tag = ReadTag(dir) } : null)
            .OfType<Followed>()
            .ToArray();
        Followed[] installed = series is null ? all : all.Where(f => f.Follows(series)).ToArray();
        if (installed.Length == 0)
        {
            if (series is null)
            {
                Console.WriteLine("Nothing to update");
                return 0;
            }
            string follows = string.Join(", ", all.Select(f => f.Series).Distinct().Order());
            throw new InvalidOperationException(follows.Length == 0
                ? $"no installed ruby follows '{series}'"
                : $"no installed ruby follows '{series}' (installed rubies follow {follows})");
        }

        List<Build> index = await BinaryIndex.FetchAll();
        Build? Pick(string? tag, string platform) =>
            tag is null ? null : BinaryIndex.Pick(index, tag, [platform]);
        var targets = installed
            .Select(f => (Ruby: f, Build: series is not null ? Pick(series, f.Platform)
                : Newer(Pick(f.Series, f.Platform), Pick(f.Tag, f.Platform))))
            .ToArray();
        foreach (var (s, platform) in targets.Where(t => t.Build is null)
                     .Select(t => (series ?? t.Ruby.Series, t.Ruby.Platform)).Distinct())
            Console.Error.WriteLine($"warning: the binary index has no {platform} build of {s}");

        string? current = CurrentTarget();
        foreach (var group in targets.Where(t => t.Build is not null).GroupBy(t => t.Build!.Name))
        {
            Build build = group.First().Build!;
            Followed newest = group.Select(t => t.Ruby).MaxBy(f => f.Rank)!;
            // Comparing ranks rather than names keeps a hand-installed
            // build newer than the index from being downgraded.
            if (Follow(build.Name) is not { } next || next.Rank.CompareTo(newest.Rank) <= 0)
            {
                Console.WriteLine($"{newest.Name} is up to date");
                continue;
            }
            // A tag carries over only while it still resolves to the new
            // build, so ruby-dev stays recorded and 4.0.8 does not.
            string? tag = group.Select(t => t.Ruby.Tag)
                .FirstOrDefault(t => Pick(t, build.Platform)?.Name == build.Name);
            Console.WriteLine($"Updating {newest.Name} to {build.Name}");
            // `current` on an older ruby of the series was put there by
            // `rb use`, so it stays.
            await Install(build, activate: newest.Name == current, tag);
            Console.WriteLine($"Kept {newest.Name} (run `rb uninstall {newest.Name}` to remove it)");
        }
        return 0;
    }

    private static string? ReadTag(string rubyDir) =>
        File.Exists(Path.Combine(rubyDir, TagFile))
            ? File.ReadAllText(Path.Combine(rubyDir, TagFile)).Trim() is { Length: > 0 } tag ? tag : null
            : null;

    private static Build? Newer(Build? a, Build? b) =>
        a is null ? b
        : b is null ? a
        : Follow(b.Name) is { } rb && Follow(a.Name) is { } ra && rb.Rank.CompareTo(ra.Rank) >= 0 ? b
        : a;

    private static bool IsUrl(string source) =>
        source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        source.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    // Tags in the index never contain a path separator or a .zip suffix,
    // so those mark the argument as a zip path even when the file does
    // not exist (a typo'd path must fail as a missing file, not as an
    // unknown version).
    private static bool LooksLikeZipPath(string source) =>
        File.Exists(source) || source.Contains('\\') || source.Contains('/') ||
        source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    internal static async Task VerifySha256(string file, string expected)
    {
        await using var stream = File.OpenRead(file);
        string actual = Convert.ToHexString(
            await System.Security.Cryptography.SHA256.HashDataAsync(stream));
        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"sha256 mismatch for {Path.GetFileName(file)}: expected {expected}, got {actual.ToLowerInvariant()}");
    }

    internal static int List()
    {
        string? current = CurrentTarget();
        foreach (string dir in InstalledRubies())
        {
            string name = Path.GetFileName(dir);
            Console.WriteLine($"{(name == current ? "*" : " ")} {name}");
        }
        return 0;
    }

    // The index side of `list`, so that finding a build never requires
    // fetching and interpreting the feed. The tags are the arguments
    // `install` takes, which is why they carry the line.
    internal static async Task<int> ListRemote()
    {
        Build[] builds = await BinaryIndex.Available();
        if (builds.Length == 0)
        {
            Console.Error.WriteLine("rb: the binary index offers no " +
                $"{string.Join(" or ", BinaryIndex.Platforms)} builds");
            return 0;
        }
        int name = builds.Max(b => b.Name.Length);
        int channel = builds.Max(b => b.Channel.Length);
        int platform = builds.Max(b => b.Platform.Length);
        foreach (Build b in builds)
            Console.WriteLine($"{b.Name.PadRight(name)}  {b.Channel.PadRight(channel)}  " +
                $"{b.Platform.PadRight(platform)}  " + string.Join(", ", b.Tags));
        return 0;
    }

    internal static int Use(string query)
    {
        string name = Resolve(query, preferNative: true);
        SwitchTo(name);
        Console.WriteLine($"Now using {CurrentTarget()}");
        WarnIfEmulated(query, name);
        VcRedist.WarnIfMissing(name);
        return 0;
    }

    // For a query that had nothing on this machine's own platform. A full
    // package name asked for that very build, so it is not a fallback.
    private static void WarnIfEmulated(string query, string name)
    {
        string[] platforms = BinaryIndex.Platforms;
        if (string.Equals(name, query, StringComparison.OrdinalIgnoreCase)) return;
        if (platforms.Skip(1).FirstOrDefault(p => BinaryIndex.IsOn(name, p)) is { } fallback)
            Console.Error.WriteLine(
                $"warning: no {platforms[0]} build matches '{query}', " +
                $"falling back to {fallback} under emulation");
    }

    internal static int Uninstall(string query)
    {
        string name = Resolve(query);
        if (name == CurrentTarget())
        {
            Directory.Delete(Current);
            Console.WriteLine("Removed the active selection; run `rb use` to pick another.");
        }
        DeleteTree(new DirectoryInfo(Path.Combine(Rubies, name)));
        Console.WriteLine($"Uninstalled {name}");
        return 0;
    }

    // A recursive Directory.Delete fails on a nested junction and on read-only
    // entries, which git makes of the packs of every git-source gem. Links are
    // removed without touching what they point at.
    private static void DeleteTree(FileSystemInfo entry)
    {
        if (entry.Attributes.HasFlag(FileAttributes.ReadOnly))
            entry.Attributes &= ~FileAttributes.ReadOnly;
        if (entry is not DirectoryInfo dir)
        {
            entry.Delete();
            return;
        }
        if (!dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
            foreach (FileSystemInfo child in dir.GetFileSystemInfos())
                DeleteTree(child);
        // Recursive for a reparse point that is not a link, such as a OneDrive folder.
        dir.Delete(recursive: true);
    }

    // Which build is this? An upgraded rb.exe is otherwise only
    // distinguishable by its file timestamp.
    private static int Version()
    {
        Console.WriteLine(SelfVersion());
        return 0;
    }

    // Read back from the assembly rather than kept as a literal here. The
    // release workflow stamps the version from the tag (-p:Version=<tag>)
    // and rbmanager.csproj stamps the commit, so constants in this file
    // would drift from the shipped exe.
    internal static string SelfVersion()
    {
        Assembly self = Assembly.GetExecutingAssembly();
        return FormatVersion(
            self.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            self.GetName().Version?.ToString(),
            self.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "CommitDate")?.Value);
    }

    // cargo's shape, `cargo 1.75.0 (1d8b05cdd 2023-11-20)`. The commit
    // rides along as SourceRevisionId's "+<commit>" suffix on the
    // informational version. A build with no git checkout to ask has
    // neither commit nor date, and then only the version is printed.
    internal static string FormatVersion(string? informational, string? assembly, string? date)
    {
        string[] parts = (informational is { Length: > 0 } ? informational
            : assembly ?? "unknown").Split('+', 2);
        string stamp = string.Join(' ', new[] { parts.Length > 1 ? parts[1] : null, date }
            .Where(s => !string.IsNullOrEmpty(s)));
        return stamp.Length == 0 ? $"rbmanager {parts[0]}" : $"rbmanager {parts[0]} ({stamp})";
    }

    private static IEnumerable<string> InstalledRubies() =>
        Directory.Exists(Rubies) ? Directory.EnumerateDirectories(Rubies).Order() : [];

    internal static string Resolve(string query, bool preferNative = false)
    {
        string[] matches = InstalledRubies()
            .Select(Path.GetFileName)
            .Where(n => n == query || n!.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToArray()!;
        if (preferNative) matches = FirstPlatformOnly(query, VersionPrefixOnly(query, matches));
        return matches switch
        {
            [var single] => single!,
            [] => throw new InvalidOperationException($"no installed ruby matches '{query}'"),
            _ => HighestRevision(matches!)
                ?? (preferNative ? NewestRelease(query, matches) : null)
                ?? throw new InvalidOperationException(
                    $"'{query}' is ambiguous: {string.Join(", ", matches)}"),
        };
    }

    // "4.1" means the 4.1 series, not the "4.1" inside 3.4.12. Names whose
    // version starts with the query, without cutting a number short, hide
    // the rest. With no such name the query matches anywhere as before.
    private static string[] VersionPrefixOnly(string query, string[] matches)
    {
        string[] prefixed = matches.Where(n => VersionPrefix(query).IsMatch(n)).ToArray();
        return prefixed.Length > 0 ? prefixed : matches;
    }

    private static Regex VersionPrefix(string query) =>
        new($@"^(?:ruby-)?{Regex.Escape(query)}(?!(?<=\d)\d)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // A version such as "4" or "4.1" takes its newest release, as the index
    // does for `install`. Releases on more than one platform stay ambiguous.
    private static string? NewestRelease(string query, string[] matches)
    {
        Followed[] releases = Releases(query, matches);
        if (releases.DistinctBy(f => f.Platform, StringComparer.OrdinalIgnoreCase).Count() != 1)
            return null;
        string newest = releases.MaxBy(f => f.Rank)!.Name;
        Console.Error.WriteLine($"warning: '{query}' also matches " +
            $"{string.Join(", ", matches.Where(n => n != newest))}, picking the newest release");
        return newest;
    }

    // The stable releases among the matches whose version starts with the
    // query, none when the query is not a version.
    private static Followed[] Releases(string query, string[] matches) =>
        Regex.IsMatch(query, @"^(?:ruby-)?\d+(?:\.\d+)*\.?$", RegexOptions.IgnoreCase)
            ? matches.Where(n => VersionPrefix(query).IsMatch(n))
                .Select(Follow).OfType<Followed>()
                .Where(f => !f.Series.EndsWith("-dev")).ToArray()
            : [];

    // The installed counterpart of BinaryIndex.Pick's platform order: the
    // first of BinaryIndex.Platforms with a match hides the matches on the
    // others. Names on none of them stay, so they remain as ambiguous as
    // before. Across platforms a release comes first, or "4.1" would land
    // on an arm64 4.1.0-rc1 instead of an x64 4.1.0.
    private static string[] FirstPlatformOnly(string query, string[] matches)
    {
        string[] platforms = BinaryIndex.Platforms;
        string[] releases = Releases(query, matches).Select(f => f.Name).ToArray();
        if (releases.Length > 0 && platforms.Count(p => matches.Any(n => BinaryIndex.IsOn(n, p))) > 1)
            matches = releases;
        string? first = platforms.FirstOrDefault(p => matches.Any(n => BinaryIndex.IsOn(n, p)));
        return matches
            .Where(n => !platforms.Any(p => p != first && BinaryIndex.IsOn(n, p)))
            .ToArray();
    }

    // ruby-<version>[-<n>]-<platform>: a reissued release package
    // (SIGNING.md in ruby/actions) differs from the original only by the
    // numeric revision after the version. The revision never collides
    // with a prerelease segment, which starts with a letter (rc1,
    // preview1), and dev snapshot names never parse here because their
    // date/commit segments sit between the version and the platform.
    private static readonly Regex PackageName = new(
        @"^ruby-(?<ver>\d+\.\d+\.\d+(?:-[a-z][a-z0-9]*)?)(?:-(?<rev>\d+))?-(?<plat>(?:x64|x86|arm64)-.+)$",
        RegexOptions.IgnoreCase);

    // ruby-<version>dev-<yyyymmdd>-<commit>-<platform>, a dev snapshot.
    private static readonly Regex DevPackageName = new(
        @"^ruby-(?<ver>\d+\.\d+\.\d+)dev-(?<date>\d{8})-(?<commit>[0-9a-f]+)-(?<plat>(?:x64|x86|arm64)-.+)$",
        RegexOptions.IgnoreCase);

    internal sealed record Followed(
        string Name, string Series, string Platform, (Version, int, string, string) Rank,
        string? Tag = null)
    {
        public bool Follows(string query) =>
            Series.Equals(query, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Tag, query, StringComparison.OrdinalIgnoreCase);
    }

    // The series `install --update` keeps a package on, spelled as the
    // index tags it (tool/update_binaries_index.rb in ruby/actions): "4.0"
    // for a release, "4.1-dev" for a dev snapshot. A prerelease follows
    // nothing, since the index resolves it by its exact tag only. The rank
    // orders packages within a series as BinaryIndex ranks builds.
    internal static Followed? Follow(string name)
    {
        if (PackageName.Match(name) is { Success: true } r && !r.Groups["ver"].Value.Contains('-'))
        {
            var v = System.Version.Parse(r.Groups["ver"].Value);
            int rev = r.Groups["rev"].Success ? int.Parse(r.Groups["rev"].Value) : 0;
            return new(name, $"{v.Major}.{v.Minor}", r.Groups["plat"].Value, (v, rev, "", ""));
        }
        if (DevPackageName.Match(name) is { Success: true } d)
        {
            var v = System.Version.Parse(d.Groups["ver"].Value);
            return new(name, $"{v.Major}.{v.Minor}-dev", d.Groups["plat"].Value,
                (v, 0, d.Groups["date"].Value, d.Groups["commit"].Value));
        }
        return null;
    }

    // When every match is the same ruby version on the same platform and
    // they differ only in revision, the newest reissue wins; the
    // superseded packages stay reachable by their full names. Anything
    // else (different versions, dev snapshots, foreign names) has no
    // highest revision.
    private static string? HighestRevision(string[] matches)
    {
        Match[] parsed = matches.Select(n => PackageName.Match(n)).ToArray();
        if (parsed.Any(m => !m.Success)) return null;
        bool sameRuby = parsed
            .DistinctBy(m => $"{m.Groups["ver"].Value}|{m.Groups["plat"].Value}",
                StringComparer.OrdinalIgnoreCase)
            .Count() == 1;
        if (!sameRuby) return null;
        return parsed
            .MaxBy(m => m.Groups["rev"].Success ? int.Parse(m.Groups["rev"].Value) : 0)!
            .Value;
    }

    internal static string? CurrentTarget()
    {
        var info = new DirectoryInfo(Current);
        if (!info.Exists || info.LinkTarget is null) return null;
        return Path.GetFileName(info.LinkTarget.TrimEnd('\\'));
    }

    private static void SwitchTo(string name)
    {
        if (Directory.Exists(Current)) Directory.Delete(Current);
        Junction.Create(Current, Path.Combine(Rubies, name));
        UserPath.Ensure(Path.Combine(Current, "bin"));
    }

    // The binary-package zip carries exactly one root directory named after
    // the runtime (ruby-X.Y.Z-<arch>-mswinNN_MMM); that name becomes the
    // installation directory name.
    internal static string SingleRootDirectory(string zip)
    {
        using var archive = ZipFile.OpenRead(zip);
        var roots = archive.Entries
            .Select(e => e.FullName.Split('/', 2)[0])
            .Distinct()
            .ToArray();
        return roots switch
        {
            [var single] when single.StartsWith("ruby-", StringComparison.Ordinal) => single,
            [var single] => throw new InvalidOperationException(
                $"unexpected root directory '{single}' (want ruby-*)"),
            _ => throw new InvalidOperationException(
                "the zip must contain a single root directory"),
        };
    }

    private static void InjectTrustHook(string rubyRoot)
    {
        string dest = Path.Combine(rubyRoot, "lib", "ruby", "site_ruby",
            "rubygems", "defaults", "operating_system.rb");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        using var hook = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("operating_system.rb")!;
        using var file = File.Create(dest);
        hook.CopyTo(file);
    }
}
