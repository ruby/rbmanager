namespace RbManager;

// `rb skill` installs skill/SKILL.md for coding agents, in the shape of
// rex's `rex skill`. The installed file only tells the agent to run
// `rb skill show`, so upgrading rb updates what agents read without
// running setup again.
internal static class Skill
{
    internal const string Name = "rbmanager";

    // Marks a skill directory as written by rb. status, setup and remove
    // never touch an `rbmanager` skill that lacks it, and a tool that syncs
    // agent configuration between machines can skip directories that carry it.
    internal const string Marker = ".rbmanager-skill";

    internal enum State { Current, Outdated, Missing, Foreign }

    // One directory the skill is written to and the agents that read it.
    internal sealed record Target(string Label, string[] Agents, string SkillsDir, bool Detected)
    {
        public string Dir => Path.Combine(SkillsDir, Name);
    }

    private static readonly string[] AgentNames = ["claude", "codex", "agy"];

    // RBMANAGER_HOME stands in for the user profile in tests; the Known
    // Folder API ignores %USERPROFILE%.
    private static string Home =>
        Environment.GetEnvironmentVariable("RBMANAGER_HOME") is { Length: > 0 } home
            ? home
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // An agent counts as present when its configuration directory exists,
    // which each of them creates on first run.
    internal static Target[] Targets()
    {
        string home = Home;
        string claude = Env("CLAUDE_CONFIG_DIR") ?? Path.Combine(home, ".claude");
        string codex = Env("CODEX_HOME") ?? Path.Combine(home, ".codex");
        string agy = Path.Combine(home, ".gemini", "antigravity-cli");
        return
        [
            new("claude", ["claude"], Path.Combine(claude, "skills"), Directory.Exists(claude)),
            // Codex and Antigravity both read the shared ~/.agents/skills
            // (codex-cli 0.172.0 and agy 1.5.25), so one copy serves both.
            new("codex, agy", ["codex", "agy"], Path.Combine(home, ".agents", "skills"),
                Directory.Exists(codex) || Directory.Exists(agy)),
        ];
    }

    private static string? Env(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;

    // null means usage.
    internal static int? Dispatch(string[] args)
    {
        switch (args)
        {
            case ["show"]:
                Console.Write(Resource("skill/guide.md"));
                return 0;
            case ["status"]:
                return Status();
            case ["setup", .. var rest] when ParseOptions(rest) is { } o:
                return Setup(o.Agents, o.DryRun);
            case ["remove", .. var rest] when ParseOptions(rest) is { } o:
                return Remove(o.Agents, o.DryRun);
            default:
                return null;
        }
    }

    // --agent <name> (repeatable, also --agent=<name>) and --dry-run.
    internal static (string[] Agents, bool DryRun)? ParseOptions(string[] args)
    {
        var agents = new List<string>();
        bool dryRun = false;
        for (int i = 0; i < args.Length; i++)
        {
            string? agent = null;
            if (args[i] == "--dry-run") dryRun = true;
            else if (args[i] == "--agent" && i + 1 < args.Length) agent = args[++i];
            else if (args[i].StartsWith("--agent=", StringComparison.Ordinal)) agent = args[i][8..];
            else return null;
            if (agent is null) continue;
            if (!AgentNames.Contains(agent))
                throw new ArgumentException(
                    $"unknown agent '{agent}' (expected {string.Join(", ", AgentNames)})");
            agents.Add(agent);
        }
        return (agents.ToArray(), dryRun);
    }

    internal static State StateOf(Target t)
    {
        if (!Directory.Exists(t.Dir)) return State.Missing;
        if (!File.Exists(Path.Combine(t.Dir, Marker))) return State.Foreign;
        string skill = Path.Combine(t.Dir, "SKILL.md");
        return File.Exists(skill) && File.ReadAllBytes(skill).AsSpan().SequenceEqual(SkillBytes())
            ? State.Current
            : State.Outdated;
    }

    private static Target[] Select(string[] agents, Func<Target, bool> byDefault) =>
        Targets().Where(t => agents.Length == 0 ? byDefault(t) : t.Agents.Intersect(agents).Any())
            .ToArray();

    private static int Setup(string[] agents, bool dryRun)
    {
        Target[] targets = Select(agents, t => t.Detected);
        if (targets.Length == 0)
        {
            Console.WriteLine("No coding agent found. Use --agent <claude|codex|agy> to set one up anyway.");
            return 0;
        }
        if (!RbReachable())
            Console.Error.WriteLine(
                "warning: rb is not on PATH, so agents cannot run `rb skill show`. Run `rb setup` first.");
        int status = 0;
        foreach (Target t in targets)
        {
            State state = StateOf(t);
            if (state == State.Foreign)
            {
                Console.Error.WriteLine(
                    $"rb: {t.Dir} was not installed by rb. Remove it to install the rbmanager skill.");
                status = 1;
                continue;
            }
            if (state != State.Current && !dryRun) Write(t);
            Print(t, state switch
            {
                State.Missing => "created",
                State.Outdated => "updated",
                _ => "unchanged",
            });
        }
        if (dryRun) Console.WriteLine("Dry run, nothing was written.");
        return status;
    }

    // The skill only tells agents to run `rb`. `rb setup` puts rb on PATH for
    // new terminals only, so its install location counts as well.
    private static bool RbReachable() =>
        File.Exists(Path.Combine(Program.BinDir, "rb.exe"))
        || (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(d => File.Exists(Path.Combine(d.Trim('"'), "rb.exe")));

    // The marker goes first, so a write cut short reads as Outdated and the
    // next setup repairs it, rather than as Foreign, which rb never touches.
    private static void Write(Target t)
    {
        Directory.CreateDirectory(t.Dir);
        File.WriteAllText(Path.Combine(t.Dir, Marker), Program.SelfVersion() + "\n");
        File.WriteAllBytes(Path.Combine(t.Dir, "SKILL.md"), SkillBytes());
    }

    // Removes from every known location, not only where an agent is still
    // present, so the skill does not outlive an uninstalled agent.
    private static int Remove(string[] agents, bool dryRun)
    {
        foreach (Target t in Select(agents, _ => true))
        {
            switch (StateOf(t))
            {
                case State.Missing:
                    Print(t, "not installed");
                    break;
                case State.Foreign:
                    Print(t, "kept (not installed by rb)");
                    break;
                default:
                    if (!dryRun) Directory.Delete(t.Dir, recursive: true);
                    Print(t, "removed");
                    break;
            }
        }
        if (dryRun) Console.WriteLine("Dry run, nothing was removed.");
        return 0;
    }

    private static int Status()
    {
        bool stale = false;
        foreach (Target t in Targets())
        {
            State state = StateOf(t);
            if (state == State.Missing && !t.Detected)
            {
                Print(t, "no agent");
                continue;
            }
            stale |= state is State.Missing or State.Outdated;
            Print(t, state.ToString().ToLowerInvariant());
        }
        if (stale) Console.WriteLine("Run `rb skill setup` to install the current skill.");
        return 0;
    }

    // The labels of the present agents whose skill is missing or stale,
    // for `rb setup` to point at `rb skill setup`.
    internal static string[] Pending() =>
        Targets().Where(t => t.Detected && IsStale(t)).Select(t => t.Label).ToArray();

    // A hint must never fail `rb setup`, so a skill that cannot be read is
    // left for `rb skill status` to report.
    private static bool IsStale(Target t)
    {
        try { return StateOf(t) is State.Missing or State.Outdated; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void Print(Target t, string what) =>
        Console.WriteLine($"{t.Label,-11} {what,-10} {t.Dir}");

    private static byte[] SkillBytes()
    {
        using Stream s = Stream("skill/SKILL.md");
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    internal static string Resource(string name)
    {
        using var r = new StreamReader(Stream(name));
        return r.ReadToEnd();
    }

    private static Stream Stream(string name) =>
        typeof(Skill).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"missing resource {name}");
}
