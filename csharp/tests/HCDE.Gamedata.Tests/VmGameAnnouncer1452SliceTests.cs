namespace HCDE.Gamedata.Tests;

public class VmGameAnnouncer1452SliceTests
{
    private sealed class Fixture
    {
        public int Time = 10;
        public int Reads;
        public int RandomReads;
        public byte Random;
        public string[] Lumps = [];
        public readonly List<string> Sounds = [];
        public readonly List<string> Reports = [];
        public readonly List<string> Messages = [];
        public readonly List<(string, int, string, string?)> Obituaries = [];

        public VmGameAnnouncer1452Slice Create() => new(new()
        {
            LevelTime = () => Time,
            ReadAncrInfo = () => { Reads++; return Lumps; },
            NextAnnouncerRandom = () => { RandomReads++; return Random; },
            NextMiscRandom = () => Random,
            PlayVoice = Sounds.Add,
            Report = Reports.Add,
            FindMessage = key => { Messages.Add(key); return key == "OB_MPTELEFRAG" ? null : key; },
            PrintObituary = (text, gender, victim, killer) => Obituaries.Add((text, gender, victim, killer))
        });
    }

    [Fact]
    public void OrderedLumpsLoadOnceAndUseFallbacksWithTheNativeCooldown()
    {
        var fixture = new Fixture
        {
            Lumps = ["{ name = Base preparetofight = old unknown = ignored }",
                "{ PrepareToFight = \"voice/ready\" domination = voice/dom excellent = voice/excellent }"]
        };
        var announcer = fixture.Create();
        announcer.SkulltagEnabled = announcer.BloodbathEnabled = announcer.Deathmatch = true;
        var player = new VmGameAnnouncer1452Slice.Actor(new("local", 0, Spree: 10, MultiCount: 3), true);

        Assert.False(announcer.AnnounceGameStart());
        Assert.Equal(new[] { "voice/ready" }, fixture.Sounds);
        Assert.Equal(1, fixture.RandomReads);
        fixture.Time = 14;
        Assert.False(announcer.AnnounceSpree(player));
        Assert.Single(fixture.Sounds);
        fixture.Time = 15;
        Assert.False(announcer.AnnounceSpree(player));
        fixture.Time = 20;
        Assert.False(announcer.AnnounceMultikill(player));
        Assert.Equal(new[] { "voice/ready", "voice/dom", "voice/excellent" }, fixture.Sounds);
        Assert.Equal(1, fixture.Reads);

        Assert.False(announcer.AnnounceGameStart());
        Assert.Equal("voice/ready", fixture.Sounds[^1]);
    }

    [Fact]
    public void RecoverableParseErrorsSkipBlocksAndSpreeLossUsesTheLocalView()
    {
        var fixture = new Fixture { Random = 1, Lumps = ["{ name broken { nested } } { youfailit = oops }"] };
        var announcer = fixture.Create();
        announcer.SkulltagEnabled = announcer.BloodbathEnabled = true;

        Assert.False(announcer.AnnounceSpreeLoss(new(null, false)));
        Assert.Empty(fixture.Sounds);
        Assert.False(announcer.AnnounceSpreeLoss(new(null, true)));
        Assert.Equal("oops", Assert.Single(fixture.Sounds));
        Assert.Contains("expected '=' after 'name'", Assert.Single(fixture.Reports));
        fixture.Time += 5;
        announcer.SkulltagEnabled = false;
        announcer.AnnounceSpreeLoss(new(null, true));
        Assert.Equal("VO18.SFX", fixture.Sounds[^1]);
    }

    [Fact]
    public void ClassicScannerAcceptsSemicolonCommentsAndEscapedQuotes()
    {
        var fixture = new Fixture
        {
            Lumps = ["""
                ; legacy comment
                {
                    name = "Announcer \"Classic\""
                    fight = "voice/ready;now" ; trailing comment
                }
                """]
        };
        var announcer = fixture.Create();
        announcer.SkulltagEnabled = announcer.Deathmatch = true;

        announcer.AnnounceGameStart();

        Assert.Equal("voice/ready;now", Assert.Single(fixture.Sounds));
        Assert.Empty(fixture.Reports);
    }

    [Fact]
    public void KillAndTelefragKeepSelectionAudienceAndObituaryIndependent()
    {
        var fixture = new Fixture { Random = 2, Lumps = ["{ firstfrag = first }"] };
        var announcer = fixture.Create();
        var killer = new VmGameAnnouncer1452Slice.Actor(new("killer", 0, Frags: 1), true);
        var victim = new VmGameAnnouncer1452Slice.Actor(new("victim", 1), false);
        Assert.False(announcer.AnnounceKill(killer, victim));
        Assert.Equal(1, fixture.RandomReads);

        announcer.SkulltagEnabled = announcer.BloodbathEnabled = announcer.Deathmatch = announcer.Multiplayer = true;
        Assert.True(announcer.AnnounceKill(killer, victim));
        Assert.Equal("first", Assert.Single(fixture.Sounds));
        Assert.Equal(("TXT_OBITUARY4", 1, "victim", "killer"), Assert.Single(fixture.Obituaries));

        fixture.Time += 5;
        Assert.True(announcer.AnnounceKill(null, victim));
        Assert.Equal(("TXT_SELFOBIT1", 1, "victim", null), fixture.Obituaries[^1]);
        Assert.Single(fixture.Sounds);
        Assert.False(announcer.AnnounceTelefrag(killer, victim));
        Assert.Equal("OB_MPTELEFRAG", fixture.Messages[^1]);
        Assert.Equal("VO40.SFX", fixture.Sounds[^1]);
    }

    [Fact]
    public void SuicideAndRemoteKillsChooseDifferentObituariesAndVoiceAudiences()
    {
        var fixture = new Fixture { Random = 3 };
        var announcer = fixture.Create();
        announcer.BloodbathEnabled = announcer.Deathmatch = true;
        var local = new VmGameAnnouncer1452Slice.Actor(new("local", 0), true);
        Assert.True(announcer.AnnounceKill(local, local));
        Assert.Equal(("TXT_SELFOBIT6", 0, "local", "local"), Assert.Single(fixture.Obituaries));
        Assert.Equal("VO16.SFX", Assert.Single(fixture.Sounds));

        fixture.Time += 5;
        fixture.Random = 30;
        var remote = new VmGameAnnouncer1452Slice.Actor(new("remote", 1), false);
        var killer = new VmGameAnnouncer1452Slice.Actor(new("other", 0), false);
        Assert.True(announcer.AnnounceKill(killer, remote));
        Assert.Equal(("TXT_OBITUARY1", 1, "remote", "other"), fixture.Obituaries[^1]);
        Assert.Single(fixture.Sounds);
    }
}
