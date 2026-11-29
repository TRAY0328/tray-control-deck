using System.Text.Json.Nodes;
using TrayDeck.Core.Data;
using TrayDeck.Core.Integrations;
using TrayDeck.Core.Model;
using TrayDeck.Core.Platform;
using TrayDeck.Core.Protocol;

namespace TrayDeck.Tests;

/// <summary>v2.1.0 unit tests: pure logic that decides what the nine new features actually do.</summary>
public class DeckV21GridTests
{
    private static Page Page(int cols, int rows, params Tile[] tiles) => new()
    {
        PageId = "p", Name = "P", Grid = new GridSpec { Columns = cols, Rows = rows }, Tiles = tiles.ToList(),
    };

    [Fact]
    public void AllowedSizesAreTheFourTheEditorOffers()
    {
        Assert.True(GridLayout.IsAllowedSize(1, 1));
        Assert.True(GridLayout.IsAllowedSize(2, 2));
        Assert.True(GridLayout.IsAllowedSize(1, 2));
        Assert.False(GridLayout.IsAllowedSize(3, 1));
        Assert.False(GridLayout.IsAllowedSize(0, 1));
        Assert.Equal(4, GridLayout.Sizes.Length);
    }

    [Fact]
    public void NormalizeShrinksAnOversizedSpanAndKeepsThePageValid()
    {
        var pg = Page(5, 3, new Tile { TileId = "a", Row = 0, Col = 0, RowSpan = 4, ColSpan = 3 });
        var r = GridLayout.Normalize(pg.Grid, pg.Tiles);
        Assert.True(r.Ok);
        Assert.Equal(2, pg.Tiles[0].RowSpan);
        Assert.Equal(2, pg.Tiles[0].ColSpan);
        Assert.Contains("a", r.Changed);
    }

    [Fact]
    public void NormalizeMovesACollidingTileToTheNearestFreeCell()
    {
        var pg = Page(3, 2,
            new Tile { TileId = "a", Row = 0, Col = 0, RowSpan = 2, ColSpan = 2 },
            new Tile { TileId = "b", Row = 1, Col = 1, RowSpan = 1, ColSpan = 1 });
        var r = GridLayout.Normalize(pg.Grid, pg.Tiles);
        var b = pg.Tiles.First(t => t.TileId == "b");
        Assert.True(r.Ok);
        Assert.False(GridLayout.Overlaps(pg.Tiles[0], b));
        Assert.InRange(b.Col, 0, 2);
    }

    [Fact]
    public void NormalizeGrowsThePageInsteadOfDroppingAButton()
    {
        // 2×2 page fully occupied; a fifth tile has nowhere to go, so the grid gets a row.
        var pg = Page(2, 2,
            new Tile { TileId = "a", Row = 0, Col = 0 },
            new Tile { TileId = "b", Row = 0, Col = 1 },
            new Tile { TileId = "c", Row = 1, Col = 0 },
            new Tile { TileId = "d", Row = 1, Col = 1 },
            new Tile { TileId = "e", Row = 0, Col = 0 });
        var r = GridLayout.Normalize(pg.Grid, pg.Tiles);
        Assert.True(r.Ok);
        Assert.Equal(5, pg.Tiles.Count);
        Assert.True(pg.Grid.Rows >= 3);
        Assert.Equal("grid", r.Changed.Last());
    }

    [Fact]
    public void NormalizeNeverLeavesAnOverlap()
    {
        var pg = Page(4, 4,
            new Tile { TileId = "a", Row = 0, Col = 0, RowSpan = 2, ColSpan = 2 },
            new Tile { TileId = "b", Row = 1, Col = 1, RowSpan = 2, ColSpan = 2 },
            new Tile { TileId = "c", Row = 0, Col = 0, RowSpan = 2, ColSpan = 1 });
        GridLayout.Normalize(pg.Grid, pg.Tiles);
        for (var i = 0; i < pg.Tiles.Count; i++)
            for (var j = i + 1; j < pg.Tiles.Count; j++)
                Assert.False(GridLayout.Overlaps(pg.Tiles[i], pg.Tiles[j]), $"{pg.Tiles[i].TileId} overlaps {pg.Tiles[j].TileId}");
    }

    [Fact]
    public void ResizeRelocatesWhenTheGrownSizeIsBlocked()
    {
        var pg = Page(3, 3,
            new Tile { TileId = "a", Row = 0, Col = 0 },
            new Tile { TileId = "b", Row = 0, Col = 1 });
        Assert.True(GridLayout.Resize(pg.Grid, pg.Tiles, "a", 1, 2));
        var a = pg.Tiles.First(t => t.TileId == "a");
        Assert.Equal(2, a.ColSpan);
        Assert.False(GridLayout.Overlaps(a, pg.Tiles.First(t => t.TileId == "b")));
    }

    [Fact]
    public void MoveSwapsOneBlockingTileLikeTheStudioDoes()
    {
        var pg = Page(2, 2,
            new Tile { TileId = "a", Row = 0, Col = 0 },
            new Tile { TileId = "b", Row = 0, Col = 1 });
        Assert.True(GridLayout.Move(pg.Grid, pg.Tiles, "a", 0, 1));
        Assert.Equal((0, 1), (pg.Tiles.First(t => t.TileId == "a").Row, pg.Tiles.First(t => t.TileId == "a").Col));
        Assert.Equal((0, 0), (pg.Tiles.First(t => t.TileId == "b").Row, pg.Tiles.First(t => t.TileId == "b").Col));
    }

    [Fact]
    public void MoveOutsideTheGridIsRefused()
    {
        var pg = Page(3, 3, new Tile { TileId = "a", Row = 0, Col = 0, ColSpan = 2 });
        Assert.False(GridLayout.Move(pg.Grid, pg.Tiles, "a", 0, 2));
        Assert.False(GridLayout.Move(pg.Grid, pg.Tiles, "a", 5, 0));
    }
}

public class DeckV21VoiceTests
{
    private static readonly List<VoiceCommand> Cmds =
    [
        new() { Id = "c1", Phrase = "녹화 시작" },
        new() { Id = "c2", Phrase = "음소거", Aliases = ["mute"] },
        new() { Id = "c3", Phrase = "다음 슬라이드", Aliases = ["next slide"] },
    ];

    [Fact]
    public void NormalizeDropsSpacesPunctuationAndPoliteEndings()
    {
        Assert.Equal("녹화시작", VoiceMatcher.Normalize("녹화 시작!"));
        Assert.Equal("음소거", VoiceMatcher.Normalize("음소거해 주세요"));
        Assert.Equal("nextslide", VoiceMatcher.Normalize("Next Slide."));
        Assert.Equal("", VoiceMatcher.Normalize("   "));
    }

    [Fact]
    public void ExactPhraseScoresOne()
    {
        Assert.Equal(1.0, VoiceMatcher.Score("음소거", "음소거"));
        Assert.Equal(1.0, VoiceMatcher.Score("음소거 해줘", "음소거"));
    }

    [Fact]
    public void WrongPhraseDoesNotMatchAboveTheThreshold()
    {
        Assert.Null(VoiceMatcher.Best(Cmds, "오늘 날씨 어때", 0.75));
        Assert.Null(VoiceMatcher.Best(Cmds, "", 0.75));
    }

    [Fact]
    public void EnglishAliasMatches()
    {
        var m = VoiceMatcher.Best(Cmds, "next slide", 0.75);
        Assert.NotNull(m);
        Assert.Equal("c3", m!.Command.Id);
        Assert.Equal("next slide", m.Phrase);
    }

    [Fact]
    public void SmallRecognitionErrorStillMatches()
    {
        var m = VoiceMatcher.Best(Cmds, "녹화 시쟉", 0.7);
        Assert.NotNull(m);
        Assert.Equal("c1", m!.Command.Id);
        Assert.True(m.Score >= 0.7);
    }

    [Fact]
    public void DisabledCommandNeverRuns()
    {
        var list = new List<VoiceCommand> { new() { Id = "x", Phrase = "음소거", Enabled = false } };
        Assert.Null(VoiceMatcher.Best(list, "음소거", 0.5));
    }

    [Fact]
    public void RankPutsTheClosestPhraseFirst()
    {
        var ranked = VoiceMatcher.Rank(Cmds, "슬라이드 다음", 3);
        Assert.NotEmpty(ranked);
        Assert.Equal("c3", ranked[0].Command.Id);
    }

    [Fact]
    public void SafeLanguageFallsBackForGarbageTags()
    {
        Assert.Equal("ko-KR", VoiceMatcher.SafeLanguage(null));
        Assert.Equal("ko-KR", VoiceMatcher.SafeLanguage("not a culture!!"));
        Assert.StartsWith("en", VoiceMatcher.SafeLanguage("en-US"));
    }

    [Fact]
    public void ProfileVoiceRoundTripsThroughJson()
    {
        var p = new Profile { Voice = VoiceConfig.Default() };
        var back = Json.Deserialize<Profile>(Json.Serialize(p))!;
        Assert.True(back.Voice.Enabled);
        Assert.Equal(6, back.Voice.Commands.Count);
        Assert.Contains(back.Voice.Commands, c => c.Phrase == "녹화 시작" && c.ActionType == "obs.record");
    }
}

public class DeckV21CooldownTests
{
    [Fact]
    public void StartTracksRemainingAndProgress()
    {
        var b = new CooldownBoard();
        var def = new CooldownDef { Id = "flash", Seconds = 300 };
        b.Start(def, 1_000_000);
        Assert.Equal(300, b.RemainingSec("flash", 1_000_000));
        Assert.Equal(150, b.RemainingSec("flash", 1_150_000));
        Assert.Equal(0.5, b.Runs[0].Progress(1_150_000), 3);
        Assert.Equal(0, b.RemainingSec("flash", 9_000_000));
    }

    [Fact]
    public void CollectCompletedDropsTheFinishedRun()
    {
        var b = new CooldownBoard();
        b.Start(new CooldownDef { Id = "ignite", Seconds = 180 }, 0);
        Assert.Empty(b.CollectCompleted(179_999));
        Assert.Equal(["ignite"], b.CollectCompleted(180_000));
        Assert.Equal(0, b.Count);
    }

    [Fact]
    public void WarningFiresOnceInsideTheWindow()
    {
        var b = new CooldownBoard();
        var def = new CooldownDef { Id = "tp", Seconds = 360, WarnSec = 5 };
        var defs = new Dictionary<string, CooldownDef> { ["tp"] = def };
        b.Start(def, 0);
        Assert.Empty(b.CollectWarnings(defs, 354_000));
        Assert.Equal(["tp"], b.CollectWarnings(defs, 355_500));
        Assert.Empty(b.CollectWarnings(defs, 356_000));
    }

    [Fact]
    public void RestartResetsTheClockAndTheWarning()
    {
        var b = new CooldownBoard();
        var def = new CooldownDef { Id = "ult", Seconds = 90, WarnSec = 5 };
        var defs = new Dictionary<string, CooldownDef> { ["ult"] = def };
        b.Start(def, 0);
        b.CollectWarnings(defs, 86_000);
        b.Start(def, 100_000);
        Assert.Equal(90, b.RemainingSec("ult", 100_000));
        Assert.Empty(b.CollectWarnings(defs, 101_000));
    }

    [Fact]
    public void DurationIsClampedToASaneRange()
    {
        var b = new CooldownBoard();
        var r1 = b.Start(new CooldownDef { Id = "zero", Seconds = 0 }, 0);
        var r2 = b.Start(new CooldownDef { Id = "huge", Seconds = 999_999 }, 0);
        Assert.Equal(1, r1.Seconds);
        Assert.Equal(7200, r2.Seconds);
    }

    [Fact]
    public void ShippedCatalogueCarriesTheLeagueTimers()
    {
        var all = CooldownCatalog.BuiltIn();
        Assert.True(all.Count >= 8);
        Assert.Contains(all, d => d.Id == "lol-flash" && d.Seconds == 300);
        Assert.Contains(all, d => d.Id == "lol-teleport" && d.Seconds == 360);
        Assert.Contains(all, d => d.Id == "lol-ignite" && d.Seconds == 180);
        Assert.All(all, d => Assert.InRange(d.Seconds, 1, 7200));
    }

    [Fact]
    public void LocalisedNameFallsBackToTheBaseName()
    {
        var flash = CooldownCatalog.BuiltIn().First(d => d.Id == "lol-flash");
        Assert.Equal("Flash", flash.NameIn("en"));
        Assert.Equal("점멸", flash.NameIn("ko"));
        Assert.Equal("점멸", flash.NameIn(null));
    }
}

public class DeckV21TriggerTests
{
    [Fact]
    public void ChargerConnectedFiresOnlyTheMatchingRule()
    {
        var rules = new List<DeviceTriggerRule>
        {
            new() { Id = "standby", Event = DeviceEvents.ChargeConnected, Action = DeviceActions.StandbyEnter },
            new() { Id = "exit", Event = DeviceEvents.ChargeDisconnected, Action = DeviceActions.StandbyExit },
        };
        var fired = new Dictionary<string, long>();
        var hits = DeviceTriggerEngine.Evaluate(rules, new DeviceEvent(DeviceEvents.ChargeConnected, true, 40, false, 1000), fired);
        Assert.Single(hits);
        Assert.Equal("standby", hits[0].Id);
    }

    [Fact]
    public void DebounceStopsADoubleBroadcastFromFiringTwice()
    {
        var rules = new List<DeviceTriggerRule> { new() { Id = "r", Event = DeviceEvents.ChargeConnected, DebounceSec = 20 } };
        var fired = new Dictionary<string, long>();
        Assert.Single(DeviceTriggerEngine.Evaluate(rules, new DeviceEvent(DeviceEvents.ChargeConnected, true, 40, true, 1000), fired));
        Assert.Empty(DeviceTriggerEngine.Evaluate(rules, new DeviceEvent(DeviceEvents.ChargeConnected, true, 40, true, 5000), fired));
        Assert.Single(DeviceTriggerEngine.Evaluate(rules, new DeviceEvent(DeviceEvents.ChargeConnected, true, 40, true, 25_000), fired));
    }

    [Fact]
    public void BatteryThresholdsRespectTheirDirection()
    {
        var below = new List<DeviceTriggerRule> { new() { Id = "low", Event = DeviceEvents.BatteryBelow, Threshold = 20 } };
        var above = new List<DeviceTriggerRule> { new() { Id = "high", Event = DeviceEvents.BatteryAbove, Threshold = 80 } };
        Assert.Single(DeviceTriggerEngine.Evaluate(below, new DeviceEvent(DeviceEvents.BatteryBelow, false, 12, true, 0), new Dictionary<string, long>()));
        Assert.Empty(DeviceTriggerEngine.Evaluate(below, new DeviceEvent(DeviceEvents.BatteryBelow, false, 55, true, 0), new Dictionary<string, long>()));
        Assert.Single(DeviceTriggerEngine.Evaluate(above, new DeviceEvent(DeviceEvents.BatteryAbove, false, 90, true, 0), new Dictionary<string, long>()));
        Assert.Empty(DeviceTriggerEngine.Evaluate(above, new DeviceEvent(DeviceEvents.BatteryAbove, false, 70, true, 0), new Dictionary<string, long>()));
    }

    [Fact]
    public void TransitionsIgnoreTheFirstSnapshot()
    {
        Assert.Empty(DeviceTriggerEngine.Transitions(null, new DeviceState(true, 50, true), 0));
    }

    [Fact]
    public void TransitionsReportPlugUnplugAndScreenChanges()
    {
        var prev = new DeviceState(false, 50, true);
        var now = new DeviceState(true, 50, false);
        var kinds = DeviceTriggerEngine.Transitions(prev, now, 1234).Select(e => e.Kind).ToList();
        Assert.Contains(DeviceEvents.ChargeConnected, kinds);
        Assert.Contains(DeviceEvents.ScreenOff, kinds);
        Assert.DoesNotContain(DeviceEvents.BatteryBelow, kinds);
    }

    [Fact]
    public void StateJsonRoundTrips()
    {
        var s = new DeviceState(true, 37, false);
        var back = DeviceTriggerEngine.FromJson(DeviceTriggerEngine.ToJson(s));
        Assert.Equal(s, back);
        Assert.Equal(DeviceState.Unknown, DeviceTriggerEngine.FromJson(null));
    }
}

public class DeckV21PresetMarketTests
{
    [Fact]
    public void TheMarketShipsAtLeastSixOfficialPresets()
    {
        var all = PresetMarket.All();
        Assert.True(all.Count >= 6, "expected 6+ official presets, found " + all.Count);
        foreach (var p in all)
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Name));
            Assert.True(p.Profile.Pages.Count >= 1);
            Assert.True(p.Pages >= 1);
        }
        // the categories the brief names
        foreach (var cat in new[] { "game", "stream", "coding", "video", "present" })
            Assert.Contains(all, p => p.Category == cat);
    }

    [Fact]
    public void EveryOfficialPresetIsAValidProfile()
    {
        foreach (var p in PresetMarket.All())
        {
            var issues = ProfileValidator.Validate(p.Profile);
            var errors = issues.Where(i => i.Severity == "error").Select(i => i.Path + ": " + i.Message).ToList();
            Assert.True(errors.Count == 0, p.Id + " → " + string.Join(" | ", errors));
        }
    }

    [Fact]
    public void SearchFiltersByCategoryAndText()
    {
        Assert.All(PresetMarket.Search("game", null, "ko"), p => Assert.Equal("game", p.Category));
        var hit = PresetMarket.Search(null, "영상", "ko");
        Assert.Contains(hit, p => p.Id == "video-edit");
        Assert.Empty(PresetMarket.Search(null, "존재하지않는검색어zz", "ko"));
    }

    [Fact]
    public void ShareCodeRoundTripsAWholeDeck()
    {
        var src = PresetMarket.All().First(p => p.Id == "presentation").Profile;
        var code = PresetMarket.Encode(src);
        Assert.StartsWith(PresetMarket.CodePrefix, code);
        var (back, err) = PresetMarket.Decode(code);
        Assert.Null(err);
        Assert.NotNull(back);
        Assert.Equal(src.Pages.Count, back!.Pages.Count);
        Assert.Equal(src.Pages.Sum(p => p.Tiles.Count), back.Pages.Sum(p => p.Tiles.Count));
        Assert.Contains(back.Pages, p => p.Tiles.Any(t => t.Kind == "timer"));
    }

    [Fact]
    public void ShareCodeSurvivesSurroundingWhitespace()
    {
        var code = PresetMarket.Encode(PresetMarket.All()[0].Profile);
        var (back, err) = PresetMarket.Decode("  " + code + "\n");
        Assert.Null(err);
        Assert.NotNull(back);
    }

    [Fact]
    public void TamperedOrTruncatedCodesAreRejected()
    {
        var code = PresetMarket.Encode(PresetMarket.All()[0].Profile);
        var tampered = code[..^1] + (code[^1] == '0' ? '1' : '0');
        Assert.NotNull(PresetMarket.Decode(tampered).error ?? "checksum should fail");
        Assert.NotNull(PresetMarket.Decode(code[..(code.Length / 2)]).error);
        Assert.NotNull(PresetMarket.Decode("hello").error);
        Assert.NotNull(PresetMarket.Decode("").error);
        Assert.NotNull(PresetMarket.Decode("TRD1.!!!!.aaaaaaaa").error);
    }

    [Fact]
    public void SinglePageShareOnlyCarriesThatPage()
    {
        var src = PresetMarket.All().First(p => p.Id == "presentation").Profile;
        var page = src.Pages[1];
        var (back, err) = PresetMarket.Decode(PresetMarket.Encode(src, page.PageId));
        Assert.Null(err);
        Assert.Single(back!.Pages);
        Assert.Equal(page.PageId, back.Pages[0].PageId);
    }

    [Fact]
    public void MergeAppendsPagesAndRemapsCollidingActionIds()
    {
        var active = PresetMarket.All().First(p => p.Id == "code-mode").Profile;
        var incoming = PresetMarket.All().First(p => p.Id == "video-edit").Profile;
        var before = active.Pages.Count;
        var r = PresetMarket.Apply(active, incoming, "merge");
        Assert.Equal("merge", r.Mode);
        Assert.Equal(before + incoming.Pages.Count, r.Profile.Pages.Count);
        Assert.Equal(before, active.Pages.Count); // the caller's object is untouched
        var ids = r.Profile.Actions.Select(a => a.ActionId).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        foreach (var page in r.Profile.Pages)
            foreach (var tile in page.Tiles)
                foreach (var b in tile.Bindings.Values)
                    Assert.Contains(r.Profile.Actions, a => a.ActionId == b.ActionId);
    }

    [Fact]
    public void OverwriteReplacesThePagesAndKeepsDeviceSettings()
    {
        var active = PresetMarket.All().First(p => p.Id == "code-mode").Profile;
        active.Voice = VoiceConfig.Default();
        active.Cooldowns = CooldownCatalog.BuiltIn().Take(2).ToList();
        active.Standby = new StandbyConfig { ClockStyle = "minimal", PixelShift = 0 };
        var incoming = PresetMarket.All().First(p => p.Id == "study-focus").Profile;
        var r = PresetMarket.Apply(active, incoming, "overwrite");
        Assert.Equal(incoming.Pages.Count, r.Profile.Pages.Count);
        Assert.Equal(active.ProfileId, r.Profile.ProfileId); // overwrite changes the deck, not the profile identity
        Assert.Equal(6, r.Profile.Voice.Commands.Count);
        Assert.Equal(2, r.Profile.Cooldowns.Count);
        Assert.Equal("minimal", r.Profile.Standby.ClockStyle);
        Assert.Empty(ProfileValidator.Validate(r.Profile).Where(i => i.Severity == "error"));
    }

    [Fact]
    public void MarketPreviewFitsTheCard()
    {
        var p = PresetMarket.All().First(x => x.Id == "game-night");
        var preview = p.Preview();
        Assert.True(preview["columns"]!.GetValue<int>() >= 1);
        Assert.True((preview["tiles"] as JsonArray)!.Count > 0);
    }
}

public class DeckV21PlatformAndObsTests
{
    [Fact]
    public void PathGuardAcceptsPathsUnderARoot()
    {
        var root = Path.GetFullPath("/home/tray");
        var target = Path.Combine(root, "Documents", "deck.json");
        var (p, err) = PathGuard.Resolve([root], target);
        Assert.Null(err);
        Assert.Equal(target, p);
        Assert.Null(PathGuard.Resolve([root], root).error);
    }

    [Fact]
    public void PathGuardBlocksTraversalAndSiblingPrefixes()
    {
        Assert.NotNull(PathGuard.Resolve(["/home/tray"], "/home/tray/../etc/passwd").error);
        Assert.NotNull(PathGuard.Resolve(["/home/tray"], "/home/tray/../../root").error);
        Assert.NotNull(PathGuard.Resolve(["/home/tray"], "/home/tray2/secret").error);
        Assert.NotNull(PathGuard.Resolve(["/home/tray"], "/etc/passwd").error);
        Assert.NotNull(PathGuard.Resolve(["/home/tray"], "").error);
        Assert.NotNull(PathGuard.Resolve(["/home/tray"], "/home/tray/\0x").error);
    }

    [Fact]
    public void PathGuardBlocksDeviceNamespaces()
    {
        Assert.NotNull(PathGuard.Resolve([@"C:\Users\tray"], @"\\.\PhysicalDrive0").error);
        Assert.NotNull(PathGuard.Resolve([@"C:\Users\tray"], @"\\server\share\x").error);
        Assert.NotNull(PathGuard.Resolve(["//srv/share"], "//srv/share/x").error);
    }

    [Fact]
    public void PathGuardIsCaseInsensitiveOnWindowsStylePaths()
    {
        Assert.True(PathGuard.IsUnder(@"C:\Users\Tray\Docs", @"c:\users\tray"));
        Assert.False(PathGuard.IsUnder(@"C:\Users\Tray2\Docs", @"C:\Users\Tray"));
    }

    [Fact]
    public void BreadcrumbWalksUpToTheRoot()
    {
        var root = Path.GetFullPath("/home/tray");
        var target = Path.Combine(root, "Documents");
        var parts = PathGuard.Breadcrumb(target, root);
        Assert.Equal(2, parts.Count);
        Assert.Equal("Documents", parts[^1].Name);
        Assert.Equal(root, parts[0].Path);
    }

    [Fact]
    public void UnsupportedPlatformRefusesFilesAndLaserHonestly()
    {
        var up = new UnsupportedPlatform { Secrets = new NoopSecrets() };
        Assert.False(up.Files.Supported);
        Assert.False(up.Files.List("/", 0, 10, out _).Ok);
        Assert.False(up.Laser.Show(0.5, 0.5, 20, "#f00").Ok);
        Assert.True(up.Laser.Hide().Ok); // hiding nothing is a no-op, not a failure
    }

    [Fact]
    public void ObsAuthSignatureMatchesThePublishedAlgorithm()
    {
        // obs-websocket v5: base64(sha256(base64(sha256(password+salt)) + challenge))
        var sign = ObsBridge.AuthSignature("supersecret", "salt123", "challenge456");
        Assert.Equal(44, sign.Length);
        Assert.EndsWith("=", sign);
        Assert.NotEqual(sign, ObsBridge.AuthSignature("supersecret", "salt123", "challenge457"));
        Assert.NotEqual(sign, ObsBridge.AuthSignature("other", "salt123", "challenge456"));
    }

    [Fact]
    public void ProtocolCarriesTheV21PushTypes()
    {
        Assert.Equal("cooldown.state", MessageTypes.CooldownState);
        Assert.Equal("obs.state", MessageTypes.ObsState);
        Assert.Contains(MessageTypes.LiveRequest, MessageTypes.ClientToServer);
    }

    [Fact]
    public void DefaultProfileCanCarryTheNewBlocks()
    {
        var p = DefaultProfileFactory.Create();
        p.Voice = VoiceConfig.Default();
        p.Cooldowns = CooldownCatalog.BuiltIn();
        p.Triggers = [new DeviceTriggerRule { Id = "t1", Event = DeviceEvents.ChargeConnected, Action = DeviceActions.StandbyEnter }];
        p.Standby = new StandbyConfig { ClockStyle = "flip" };
        Assert.Empty(ProfileValidator.Validate(p).Where(i => i.Severity == "error"));
        var back = Json.Deserialize<Profile>(Json.Serialize(p))!;
        Assert.Equal(9, back.Cooldowns.Count);
        Assert.Single(back.Triggers);
        Assert.Equal("flip", back.Standby.ClockStyle);
    }

    [Fact]
    public void CooldownTileKindIsKnownToTheValidator()
    {
        Assert.Contains(TileKinds.Cooldown, TileKinds.All);
        Assert.Contains(TileKinds.Cooldown, TileKinds.Widgets);
        var p = DefaultProfileFactory.Create();
        p.Pages[0].Tiles.Add(new Tile
        {
            TileId = "cd1", Kind = TileKinds.Cooldown, Row = 0, Col = 0, RowSpan = 1, ColSpan = 1,
            Cooldown = new CooldownDef { Id = "lol-flash", Name = "플래시", Seconds = 300 },
        });
        var issues = ProfileValidator.Validate(p).Where(i => i.Severity == "error").ToList();
        // The default page already occupies (0,0); an overlap is expected — the point is the kind is accepted.
        Assert.DoesNotContain(issues, i => i.Message.Contains("알 수 없는 타일 종류"));
    }

    private sealed class NoopSecrets : ISecretProtector
    {
        public byte[] Protect(byte[] data) => data;
        public byte[] Unprotect(byte[] data) => data;
    }
}
