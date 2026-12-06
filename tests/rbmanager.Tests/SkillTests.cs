using RbManager.Tests.Support;

namespace RbManager.Tests;

// Plan 4.17: rb skill setup|status|remove|show. The user profile is the
// sandbox's RBMANAGER_HOME, and an agent is present when its configuration
// directory exists there. Serial (env vars + console).
[Trait("Category", "Integration")]
[Collection(Serial.Name)]
public class SkillTests
{
    private static string ClaudeSkill(string home) =>
        Path.Combine(home, ".claude", "skills", "rbmanager");
    private static string AgentsSkill(string home) =>
        Path.Combine(home, ".agents", "skills", "rbmanager");

    private static (int Code, ConsoleCapture Cap) Run(params string[] args)
    {
        var cap = new ConsoleCapture();
        try
        {
            return (Skill.Dispatch(args) ?? 2, cap);
        }
        catch
        {
            // The caller never gets the capture to dispose.
            cap.Dispose();
            throw;
        }
    }

    [Fact] // case 166
    public void Setup_NoAgent_WritesNothing()
    {
        using var sb = new RbSandbox();
        var (code, cap) = Run("setup");
        using (cap)
        {
            Assert.Equal(0, code);
            Assert.Contains("No coding agent found", cap.Out);
        }
        Assert.False(Directory.Exists(ClaudeSkill(sb.Home)));
        Assert.False(Directory.Exists(AgentsSkill(sb.Home)));
    }

    [Fact] // case 167
    public void Setup_DetectedAgents_CreatedThenUnchanged()
    {
        using var sb = new RbSandbox();
        Directory.CreateDirectory(Path.Combine(sb.Home, ".claude"));
        Directory.CreateDirectory(Path.Combine(sb.Home, ".codex"));

        var (code, cap) = Run("setup");
        using (cap)
        {
            Assert.Equal(0, code);
            Assert.Equal(2, cap.OutLines.Count(l => l.Contains(" created ")));
        }
        foreach (string dir in new[] { ClaudeSkill(sb.Home), AgentsSkill(sb.Home) })
        {
            Assert.Contains("rb skill show", File.ReadAllText(Path.Combine(dir, "SKILL.md")));
            Assert.StartsWith("rbmanager ", File.ReadAllText(Path.Combine(dir, Skill.Marker)));
        }

        (code, cap) = Run("setup");
        using (cap)
        {
            Assert.Equal(0, code);
            Assert.Equal(2, cap.OutLines.Count(l => l.Contains(" unchanged ")));
        }
    }

    [Fact] // case 168: Antigravity alone also uses ~/.agents/skills
    public void Setup_Antigravity_UsesTheSharedAgentsDirectory()
    {
        using var sb = new RbSandbox();
        Directory.CreateDirectory(Path.Combine(sb.Home, ".gemini", "antigravity-cli"));

        using (Run("setup").Cap) { }

        Assert.True(File.Exists(Path.Combine(AgentsSkill(sb.Home), "SKILL.md")));
        Assert.False(Directory.Exists(ClaudeSkill(sb.Home)));
    }

    [Fact] // case 169
    public void Setup_HonorsClaudeConfigDir()
    {
        using var sb = new RbSandbox();
        using var env = new EnvScope();
        string config = Path.Combine(sb.Home, "claude-config");
        Directory.CreateDirectory(config);
        env.Set("CLAUDE_CONFIG_DIR", config);

        using (Run("setup").Cap) { }

        Assert.True(File.Exists(Path.Combine(config, "skills", "rbmanager", "SKILL.md")));
        Assert.False(Directory.Exists(ClaudeSkill(sb.Home)));
    }

    [Fact] // case 170: --agent sets up an agent that is not present
    public void Setup_AgentOption_ForcesTheTarget()
    {
        using var sb = new RbSandbox();

        var (code, cap) = Run("setup", "--agent", "agy");
        using (cap) Assert.Equal(0, code);

        Assert.True(File.Exists(Path.Combine(AgentsSkill(sb.Home), "SKILL.md")));
        Assert.False(Directory.Exists(ClaudeSkill(sb.Home)));
        Assert.Throws<ArgumentException>(() => Skill.ParseOptions(["--agent", "cursor"]));
    }

    [Fact] // case 171: an edited (or older) skill is outdated and setup restores it
    public void EditedSkill_Outdated_SetupUpdates()
    {
        using var sb = new RbSandbox();
        using (Run("setup", "--agent", "claude").Cap) { }
        string skill = Path.Combine(ClaudeSkill(sb.Home), "SKILL.md");
        string original = File.ReadAllText(skill);
        File.WriteAllText(skill, "edited");

        var (_, cap) = Run("status");
        using (cap)
        {
            Assert.Contains(cap.OutLines, l => l.StartsWith("claude") && l.Contains(" outdated "));
            Assert.Contains("rb skill setup", cap.Out);
        }

        (_, cap) = Run("setup", "--agent", "claude");
        using (cap) Assert.Contains(cap.OutLines, l => l.Contains(" updated "));
        Assert.Equal(original, File.ReadAllText(skill));
    }

    [Fact] // case 172: a skill rb did not write is never touched
    public void ForeignSkill_LeftAlone()
    {
        using var sb = new RbSandbox();
        string dir = ClaudeSkill(sb.Home);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "SKILL.md"), "mine");

        var (code, cap) = Run("setup", "--agent", "claude");
        using (cap)
        {
            Assert.Equal(1, code);
            Assert.Contains("was not installed by rb", cap.Err);
        }
        (code, cap) = Run("remove");
        using (cap)
        {
            Assert.Equal(0, code);
            Assert.Contains(cap.OutLines, l => l.Contains("kept"));
        }
        Assert.Equal("mine", File.ReadAllText(Path.Combine(dir, "SKILL.md")));
    }

    [Fact] // case 173: remove reaches agents no longer present, --dry-run writes nothing
    public void Remove_DeletesOwnSkills()
    {
        using var sb = new RbSandbox();
        using (Run("setup", "--agent", "claude", "--agent", "codex").Cap) { }

        var (_, cap) = Run("remove", "--dry-run");
        using (cap) Assert.Contains("Dry run", cap.Out);
        Assert.True(Directory.Exists(ClaudeSkill(sb.Home)));

        (_, cap) = Run("remove");
        using (cap) Assert.Equal(2, cap.OutLines.Count(l => l.Contains(" removed ")));
        Assert.False(Directory.Exists(ClaudeSkill(sb.Home)));
        Assert.False(Directory.Exists(AgentsSkill(sb.Home)));

        (_, cap) = Run("setup", "--dry-run", "--agent", "claude");
        using (cap) Assert.Contains(cap.OutLines, l => l.Contains(" created "));
        Assert.False(Directory.Exists(ClaudeSkill(sb.Home)));
    }

    [Fact] // case 174
    public void Status_ReportsEachLocation()
    {
        using var sb = new RbSandbox();
        Directory.CreateDirectory(Path.Combine(sb.Home, ".claude"));

        var (_, cap) = Run("status");
        using (cap)
        {
            Assert.Contains(cap.OutLines, l => l.StartsWith("claude") && l.Contains(" missing "));
            Assert.Contains(cap.OutLines, l => l.StartsWith("codex, agy") && l.Contains(" no agent "));
        }
        Assert.Equal(["claude"], Skill.Pending());
    }

    [Fact] // case 178: an unreadable skill never fails the `rb setup` hint
    public void Pending_UnreadableSkill_IsNotPending()
    {
        using var sb = new RbSandbox();
        using (Run("setup", "--agent", "claude").Cap) { }
        File.WriteAllText(Path.Combine(ClaudeSkill(sb.Home), "SKILL.md"), "edited");

        using (new FileStream(Path.Combine(ClaudeSkill(sb.Home), "SKILL.md"),
            FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Empty(Skill.Pending());
        }
        Assert.Equal(["claude"], Skill.Pending());
    }

    [Fact] // case 179: what a write cut short after the marker leaves behind
    public void MarkerWithoutSkill_Outdated_SetupRepairs()
    {
        using var sb = new RbSandbox();
        string dir = ClaudeSkill(sb.Home);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, Skill.Marker), "rbmanager 0.3.0\n");

        var (code, cap) = Run("setup", "--agent", "claude");
        using (cap)
        {
            Assert.Equal(0, code);
            Assert.Contains(cap.OutLines, l => l.Contains(" updated "));
        }
        Assert.Contains("rb skill show", File.ReadAllText(Path.Combine(dir, "SKILL.md")));
    }

    [Fact] // case 180: the skill is no use to an agent that cannot find rb
    public void Setup_RbOffPath_Warns()
    {
        using var sb = new RbSandbox();
        using var env = new EnvScope();
        env.Set("PATH", sb.Home);

        var (code, cap) = Run("setup", "--agent", "claude");
        using (cap)
        {
            Assert.Equal(0, code);
            Assert.Contains("rb is not on PATH", cap.Err);
        }
        Assert.True(File.Exists(Path.Combine(ClaudeSkill(sb.Home), "SKILL.md")));

        // `rb setup` has run, but this terminal predates its PATH change.
        Directory.CreateDirectory(Path.Combine(sb.Root, "bin"));
        File.WriteAllText(Path.Combine(sb.Root, "bin", "rb.exe"), "");
        (code, cap) = Run("setup", "--agent", "claude");
        using (cap) Assert.DoesNotContain("not on PATH", cap.Err);
    }

    [Fact] // case 181: builds from CRLF and LF checkouts embed the same skill
    public void EmbeddedSkill_HasLfLineEndings()
    {
        Assert.DoesNotContain('\r', Skill.Resource("skill/SKILL.md"));
        Assert.DoesNotContain('\r', Skill.Resource("skill/guide.md"));
    }

    [Fact] // case 175
    public void Show_PrintsTheGuide()
    {
        using var sb = new RbSandbox();
        var (code, cap) = Run("show");
        using (cap)
        {
            Assert.Equal(0, code);
            Assert.StartsWith("# Ruby on Windows with rbmanager", cap.Out);
            Assert.Contains("rb msvc", cap.Out);
        }
    }
}
