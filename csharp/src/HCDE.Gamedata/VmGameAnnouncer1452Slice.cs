namespace HCDE.Gamedata;

/// <summary>Client-local announcements from bbannouncer.cpp.</summary>
public sealed class VmGameAnnouncer1452Slice(VmGameAnnouncer1452Slice.Host host)
{
    public sealed class Host
    {
        public required Func<int> LevelTime { get; init; }
        public required Func<IEnumerable<string>> ReadAncrInfo { get; init; }
        public required Func<byte> NextAnnouncerRandom { get; init; }
        public required Func<byte> NextMiscRandom { get; init; }
        public required Action<string> PlayVoice { get; init; }
        public required Action<string> Report { get; init; }
        public required Func<string, string?> FindMessage { get; init; }
        public required Action<string, int, string, string?> PrintObituary { get; init; }
    }

    public sealed record Player(string Name, int Gender, int Frags = 0, int Spree = 0, int MultiCount = 0);
    public sealed record Actor(Player? Player, bool LocalView);

    private static readonly string[] Begin = ["VO1.SFX", "VO2.SFX"];
    private static readonly string[] GoodJob = ["VO22.SFX", "VO23.SFX", "VO44.SFX"];
    private static readonly string[] TooBad = ["VO17.SFX", "VO18.SFX", "VO37.SFX"];
    private static readonly string[] Telefrag = ["VO29.SFX", "VO34.SFX", "VO40.SFX", "VO42.SFX", "VO43.SFX", "VO38.SFX", "VO14.SFX"];
    private static readonly (string Message, string Sound)[] WorldKills =
        [("TXT_SELFOBIT1", "VO7.SFX"), ("TXT_SELFOBIT2", "VO8.SFX"), ("TXT_SELFOBIT3", "VO9.SFX")];
    private static readonly (string Message, string Sound)[] Suicides =
        [("TXT_SELFOBIT5", "VO13.SFX"), ("TXT_SELFOBIT5", "VO5.SFX"), ("TXT_SELFOBIT4", "VO12.SFX"), ("TXT_SELFOBIT6", "VO16.SFX")];
    private static readonly (int Message, string Sound)[] PlayerKills =
    [
        (1, "BONED.SFX"), (3, "CREAMED.SFX"), (4, "DECIMAT.SFX"), (5, "DESTRO.SFX"), (6, "DICED.SFX"),
        (7, "DISEMBO.SFX"), (8, "FLATTE.SFX"), (9, "JUSTICE.SFX"), (10, "MADNESS.SFX"), (11, "KILLED.SFX"),
        (12, "MINCMEAT.SFX"), (13, "MASSACR.SFX"), (14, "MUTILA.SFX"), (15, "REAMED.SFX"), (16, "RIPPED.SFX"),
        (17, "SLAUGHT.SFX"), (18, "SMASHED.SFX"), (19, "SODOMIZ.SFX"), (20, "SPLATT.SFX"), (21, "SQUASH.SFX"),
        (22, "THROTTL.SFX"), (23, "WASTED.SFX"), (24, "VO10.SFX"), (28, "VO25.SFX"), (26, "VO27.SFX"),
        (25, "VO28.SFX"), (29, "VO35.SFX"), (30, "VO36.SFX"), (31, "VO39.SFX"), (27, "VO41.SFX"), (2, "CASTRA.SFX")
    ];

    private readonly Dictionary<string, string> events = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fight"] = "", ["preparetofight"] = "", ["firstfrag"] = "", ["domination"] = "",
        ["totaldomination"] = "", ["excellent"] = "", ["impressive"] = "", ["incredible"] = "",
        ["mostimpressive"] = "", ["perfect"] = "", ["youfailit"] = "", ["yourskillisnotenough"] = ""
    };
    private int lastAnnounceTime;
    private bool infoLoaded;

    public bool BloodbathEnabled { get; set; }
    public bool SkulltagEnabled { get; set; }
    public bool Deathmatch { get; set; }
    public bool Multiplayer { get; set; }

    public void DoVoiceAnnounce(string sound)
    {
        var now = host.LevelTime();
        if (lastAnnounceTime == 0 || lastAnnounceTime <= now - 5)
        {
            lastAnnounceTime = now;
            host.PlayVoice(sound);
        }
    }

    private void LoadInfo()
    {
        if (infoLoaded) return;
        infoLoaded = true;
        foreach (var lump in host.ReadAncrInfo())
        {
            if (!SndInfoMapMusicParser.TryTokenize(lump, null, out var tokens, classicScanner: true))
                throw new FormatException("Invalid ANCRINFO token or unterminated comment/string.");
            for (var index = 0; index < tokens.Count; index++)
                if (tokens[index].StartsWith('"'))
                    tokens[index] = tokens[index][1..^1].Replace("\\\"", "\"", StringComparison.Ordinal);
            for (var index = 0; index < tokens.Count;)
            {
                var start = tokens[index++];
                if (start != "{")
                {
                    host.Report($"Bad ANCRINFO format: expected '{{', got '{start}'.");
                    SkipBlock(tokens, ref index);
                    break;
                }
                while (index < tokens.Count)
                {
                    var key = tokens[index++];
                    if (key == "}") break;
                    if (index == tokens.Count || !tokens[index++].StartsWith('='))
                    {
                        host.Report($"Bad ANCRINFO format: expected '=' after '{key}'.");
                        SkipBlock(tokens, ref index);
                        break;
                    }
                    if (index == tokens.Count)
                    {
                        host.Report($"Bad ANCRINFO format: '{key}' has no sound.");
                        break;
                    }
                    var sound = tokens[index++];
                    if (events.ContainsKey(key)) events[key] = sound;
                }
            }
        }
    }

    private static void SkipBlock(IReadOnlyList<string> tokens, ref int cursor)
    {
        var depth = 0;
        while (cursor < tokens.Count)
        {
            var token = tokens[cursor++];
            if (token == "{") depth++;
            if (token == "}" && --depth < 0) return;
        }
        throw new FormatException("Unexpected end of ANCRINFO block.");
    }

    private bool PlayEvent(string name)
    {
        LoadInfo();
        if (!events.TryGetValue(name, out var sound) || sound.Length == 0) return false;
        DoVoiceAnnounce(sound);
        return true;
    }

    private bool PlayEvent(string name, string fallback) => PlayEvent(name) || PlayEvent(fallback);

    public bool AnnounceGameStart()
    {
        lastAnnounceTime = 0;
        if (SkulltagEnabled && Deathmatch) PlayEvent("fight", "preparetofight");
        if (BloodbathEnabled && Deathmatch) DoVoiceAnnounce(Begin[host.NextAnnouncerRandom() & 1]);
        return false;
    }

    public bool AnnounceKill(Actor? killer, Actor victim)
    {
        var random = host.NextAnnouncerRandom();
        if (SkulltagEnabled && Deathmatch && killer is { LocalView: true, Player.Frags: 1 }
            && !ReferenceEquals(killer, victim))
            PlayEvent("firstfrag");
        if (!BloodbathEnabled || !Deathmatch) return false;

        var player = GetPlayer(victim);
        var playSound = victim.LocalView;
        string? killerName = null;
        (string Message, string Sound) choice;
        if (killer is null)
            choice = WorldKills[player.Gender == 0 ? random % 3 : random & 1];
        else
        {
            killerName = GetPlayer(killer).Name;
            if (ReferenceEquals(killer, victim))
                choice = Suicides[random & 3];
            else
            {
                var pick = PlayerKills[random % (PlayerKills.Length - (player.Gender == 0 ? 0 : 1))];
                choice = (FormattableString.Invariant($"TXT_OBITUARY{pick.Message}"), pick.Sound);
                playSound |= killer.LocalView;
            }
        }

        var printed = PrintMessage(choice.Message, player, killerName);
        if (playSound) DoVoiceAnnounce(choice.Sound);
        return printed;
    }

    public bool AnnounceTelefrag(Actor killer, Actor victim)
    {
        var random = host.NextAnnouncerRandom();
        if (!BloodbathEnabled || !Multiplayer) return false;
        var printed = PrintMessage("OB_MPTELEFRAG", GetPlayer(victim), GetPlayer(killer).Name);
        if (victim.LocalView || killer.LocalView) DoVoiceAnnounce(Telefrag[random % Telefrag.Length]);
        return printed;
    }

    public bool AnnounceSpree(Actor? actor)
    {
        if (SkulltagEnabled && actor is { LocalView: true, Player: { } player })
        {
            switch (player.Spree)
            {
                case 5: PlayEvent("domination"); break;
                case 10: PlayEvent("totaldomination", "domination"); break;
                case 15: PlayEvent("incredible", "excellent"); break;
                case 20: PlayEvent("perfect", "mostimpressive"); break;
                case 25: PlayEvent("yourskillisnotenough", "totaldomination"); break;
            }
        }
        return false;
    }

    public bool AnnounceSpreeLoss(Actor? actor)
    {
        if (actor is not { LocalView: true }) return false;
        if (SkulltagEnabled) PlayEvent("youfailit");
        if (BloodbathEnabled) DoVoiceAnnounce(TooBad[host.NextMiscRandom() % TooBad.Length]);
        return false;
    }

    public bool AnnounceMultikill(Actor? actor)
    {
        if (actor is not { LocalView: true }) return false;
        if (SkulltagEnabled && actor.Player is { } player)
        {
            switch (player.MultiCount)
            {
                case 2: PlayEvent("excellent"); break;
                case 3: PlayEvent("impressive", "excellent"); break;
                case 4: PlayEvent("incredible", "impressive"); break;
                default: PlayEvent("perfect", "mostimpressive"); break;
            }
        }
        if (BloodbathEnabled) DoVoiceAnnounce(GoodJob[host.NextMiscRandom() % GoodJob.Length]);
        return false;
    }

    private bool PrintMessage(string key, Player victim, string? killer)
    {
        if (host.FindMessage(key) is not { } message) return false;
        host.PrintObituary(message, victim.Gender, victim.Name, killer);
        return true;
    }

    private static Player GetPlayer(Actor actor) =>
        actor.Player ?? throw new ArgumentException("An obituary actor must have a player.", nameof(actor));
}
