using System;
using System.Collections.Generic;
using NUnit.Framework;
using YARG.Career;
using YARG.Core;
using YARG.Core.Song;

namespace CareerTests
{

public class CareerTests
{
    private const string GH_STYLE = @"{
        ""name"": ""Test Career"",
        ""enginePreset"": ""GH2"",
        ""tiers"": [
            { ""name"": ""Tier 1"", ""songsToBeat"": 2,
              ""songs"": [ {""name"": ""Song A"", ""artist"": ""Band A""}, {""name"": ""Song B"", ""artist"": ""Band B""}, {""name"": ""Song C"", ""artist"": ""Band C""} ],
              ""encore"": {""name"": ""Encore 1"", ""artist"": ""Band E""} },
            { ""name"": ""Tier 2"",
              ""songs"": [ {""name"": ""Song D"", ""artist"": ""Band D""} ] }
        ]
    }";

    private static Func<CareerSongRef, Difficulty, CareerSongResult?> Results(Dictionary<string, int> starsBySong) =>
        (song, difficulty) => difficulty == Difficulty.Expert && starsBySong.TryGetValue(song.Name, out int stars)
            ? new CareerSongResult { BestStars = stars }
            : null;

    private static CareerState Eval(CareerDefinition career, Func<CareerSongRef, Difficulty, CareerSongResult?> results,
        Func<CareerStoreItem, bool>? bought = null, Difficulty difficulty = Difficulty.Expert) =>
        CareerRules.Evaluate(career, difficulty, results, bought);

    [Test]
    public void ParsesCareerFile()
    {
        var career = CareerDefinition.FromJson("test", GH_STYLE);
        Assert.Multiple(() =>
        {
            Assert.That(career.Name, Is.EqualTo("Test Career"));
            Assert.That(career.EnginePreset, Is.EqualTo("GH2"));
            Assert.That(career.UnlockStyle, Is.EqualTo(CareerUnlockStyle.Tiers));
            Assert.That(career.Tiers, Has.Count.EqualTo(2));
            Assert.That(career.Tiers[0].RequiredSongs(Difficulty.Expert), Is.EqualTo(2));
            Assert.That(career.Tiers[1].RequiredSongs(Difficulty.Expert), Is.EqualTo(1));
        });
    }

    [Test]
    public void NewCareer_OnlyFirstTierOpen_EncoreLocked()
    {
        var state = Eval(CareerDefinition.FromJson("t", GH_STYLE), Results(new Dictionary<string,int>()));
        Assert.Multiple(() =>
        {
            Assert.That(state.Tiers[0].IsUnlocked, Is.True);
            Assert.That(state.Tiers[0].Songs[0].IsAvailable, Is.True);
            Assert.That(state.Tiers[0].Songs[3].IsEncore, Is.True);
            Assert.That(state.Tiers[0].Songs[3].IsAvailable, Is.False);
            Assert.That(state.Tiers[1].IsUnlocked, Is.False);
            Assert.That(state.Tiers[1].Songs[0].IsAvailable, Is.False);
        });
    }

    [Test]
    public void BeatingEnoughSongs_OpensEncore_ButNotNextTier()
    {
        var state = Eval(CareerDefinition.FromJson("t", GH_STYLE),
            Results(new Dictionary<string,int>() { ["Song A"] = 3, ["Song C"] = 4 }));
        Assert.Multiple(() =>
        {
            Assert.That(state.Tiers[0].SongsBeaten, Is.EqualTo(2));
            Assert.That(state.Tiers[0].Songs[3].IsAvailable, Is.True);
            Assert.That(state.Tiers[0].IsComplete, Is.False);
            Assert.That(state.Tiers[1].IsUnlocked, Is.False);
            Assert.That(state.TotalStars, Is.EqualTo(7));
        });
    }

    [Test]
    public void BeatingEncore_CompletesTier_AndOpensNext()
    {
        var state = Eval(CareerDefinition.FromJson("t", GH_STYLE),
            Results(new Dictionary<string,int>() { ["Song A"] = 3, ["Song C"] = 4, ["Encore 1"] = 5 }));
        Assert.Multiple(() =>
        {
            Assert.That(state.Tiers[0].IsComplete, Is.True);
            Assert.That(state.Tiers[1].IsUnlocked, Is.True);
            Assert.That(state.IsComplete, Is.False);
        });
    }

    [Test]
    public void TierWithoutEncore_CompletesWhenAllSongsBeaten()
    {
        var state = Eval(CareerDefinition.FromJson("t", GH_STYLE),
            Results(new Dictionary<string,int>() { ["Song A"] = 3, ["Song C"] = 4, ["Encore 1"] = 5, ["Song D"] = 3 }));
        Assert.That(state.IsComplete, Is.True);
    }

    [Test]
    public void MinimumStars_LowResultsDoNotCount()
    {
        var career = CareerDefinition.FromJson("t", GH_STYLE);
        career.MinimumStarsToBeat = 3;
        var state = Eval(career, Results(new Dictionary<string,int>() { ["Song A"] = 2, ["Song B"] = 3 }));
        Assert.That(state.Tiers[0].SongsBeaten, Is.EqualTo(1));
    }

    [Test]
    public void StarsStyle_OpensTiersByTotalStars()
    {
        var career = CareerDefinition.FromJson("t", @"{
            ""unlockStyle"": ""stars"",
            ""tiers"": [
                { ""name"": ""Gig 1"", ""songs"": [ {""name"": ""Song A"", ""artist"": ""X""} ] },
                { ""name"": ""Gig 2"", ""starsToUnlock"": 5, ""songs"": [ {""name"": ""Song B"", ""artist"": ""X""} ] }
            ]}");

        var before = Eval(career, Results(new Dictionary<string,int>() { ["Song A"] = 4 }));
        var after = Eval(career, Results(new Dictionary<string,int>() { ["Song A"] = 5 }));
        Assert.Multiple(() =>
        {
            Assert.That(career.Name, Is.EqualTo("t"));
            Assert.That(before.Tiers[1].IsUnlocked, Is.False);
            Assert.That(after.Tiers[1].IsUnlocked, Is.True);
        });
    }

    [Test]
    public void SongRef_MatchesIgnoringCase()
    {
        var song = new CareerSongRef { Name = "Song A", Artist = "Band A" };
        Assert.Multiple(() =>
        {
            Assert.That(song.Matches(new SortString("song a"), new SortString("BAND A")), Is.True);
            Assert.That(song.Matches(new SortString("Song B"), new SortString("Band A")), Is.False);
            Assert.That(song.Matches(new SortString("Song A!"), new SortString("The Band A")), Is.True);
            Assert.That(song.MatchesName(new SortString("song-a")), Is.True);
        });
    }

    [Test]
    public void Progress_KeepsBestResultPerDifficulty_AndRoundTrips()
    {
        var progress = new CareerProgress();
        var song = new CareerSongRef { Name = "Song A", Artist = "Band A" };
        var profile = Guid.NewGuid();

        Assert.That(progress.Record("c", profile, Difficulty.Expert, song, 4, 1000), Is.True);
        Assert.That(progress.Record("c", profile, Difficulty.Expert, song, 3, 900), Is.False);
        Assert.That(progress.Record("c", profile, Difficulty.Expert, song, 3, 1200), Is.True);

        var loaded = CareerProgress.FromJson(progress.ToJson());
        var expert = loaded.GetResult("c", profile, Difficulty.Expert, song);
        Assert.Multiple(() =>
        {
            Assert.That(expert?.BestStars, Is.EqualTo(4));
            Assert.That(expert?.BestScore, Is.EqualTo(1200));
            Assert.That(loaded.GetResult("c", profile, Difficulty.Hard, song), Is.Null);
        });
    }
}
}
namespace CareerTests
{
    public class ExampleFileTests
    {
        [NUnit.Framework.Test]
        public void ExampleCareerFileParses()
        {
            var career = YARG.Career.CareerDefinition.FromJson("example",
                System.IO.File.ReadAllText(System.IO.Path.Combine(NUnit.Framework.TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "Docs", "Careers", "example-career.json")));
            NUnit.Framework.Assert.That(career.Tiers.Count, NUnit.Framework.Is.EqualTo(2));
            NUnit.Framework.Assert.That(career.Tiers[0].Encore, NUnit.Framework.Is.Not.Null);
        }
    }
}
namespace CareerTests
{
    public class ClassicPresetTests
    {
        [NUnit.Framework.Test]
        public void DrumRulesFollowEachGame()
        {
            NUnit.Framework.Assert.Multiple(() =>
            {
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.GuitarHeroWorldTour.Drums.CymbalActivation, NUnit.Framework.Is.True);
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.RockBand1.Drums.NoProCymbals, NUnit.Framework.Is.True);
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.RockBand2.Drums.NoProCymbals, NUnit.Framework.Is.True);
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.RockBand3.Drums.NoProCymbals, NUnit.Framework.Is.False);
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.RockBand4.Drums.NoProCymbals, NUnit.Framework.Is.False);
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.RockBand3.Drums.CymbalActivation, NUnit.Framework.Is.False);
            });
        }

        [NUnit.Framework.Test]
        public void ClassicPresetsHaveExpectedRules()
        {
            var gh1 = YARG.Settings.Customization.ClassicEnginePresets.GuitarHero1.FiveFretGuitar;
            var gh3 = YARG.Settings.Customization.ClassicEnginePresets.GuitarHero3.FiveFretGuitar;
            var gh2 = YARG.Core.Game.EnginePreset.GuitarHero2.FiveFretGuitar;
            NUnit.Framework.Assert.Multiple(() =>
            {
                NUnit.Framework.Assert.That(gh1.StarMultiplierThresholds![4], NUnit.Framework.Is.EqualTo(3.0f));
                NUnit.Framework.Assert.That(gh3.StarMultiplierThresholds![4], NUnit.Framework.Is.EqualTo(2.8f));
                NUnit.Framework.Assert.That(gh1.BassMaxMultiplier, NUnit.Framework.Is.EqualTo(4));
                NUnit.Framework.Assert.That(gh3.NoStarPowerOverlap, NUnit.Framework.Is.True);
                NUnit.Framework.Assert.That(gh3.HitWindow.MaxWindow, NUnit.Framework.Is.EqualTo(0.2));
                // Changing GH1 must not change GH2's thresholds
                NUnit.Framework.Assert.That(gh2.StarMultiplierThresholds![4], NUnit.Framework.Is.EqualTo(2.8f));
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.AllDefaults.Count,
                    NUnit.Framework.Is.EqualTo(YARG.Core.Game.EnginePreset.Defaults.Count + 7));
            });
        }

        [NUnit.Framework.Test]
        public void PerGamePresetsBuildEngineParameters()
        {
            var solo = new float[6];
            var yargDefaults = new[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f };
            var rb3 = YARG.Settings.Customization.ClassicEnginePresets.RockBand3;
            var wt = YARG.Settings.Customization.ClassicEnginePresets.GuitarHeroWorldTour;
            var fourLane = YARG.Core.Engine.Drums.DrumsEngineParameters.DrumMode.NonProFourLane;
            var unmultiplied = YARG.Core.Engine.StarThresholdBasis.UnmultipliedScore;

            NUnit.Framework.Assert.Multiple(() =>
            {
                // Rock Band: 6x bass with its own cutoffs, 4x guitar, drums gold at 4.29x, vocals gold at 4.18x
                var rbBass = rb3.FiveFretGuitar.Create(yargDefaults, solo, true);
                var rbGuitar = rb3.FiveFretGuitar.Create(yargDefaults, solo, false);
                NUnit.Framework.Assert.That(rbBass.MaxMultiplier, NUnit.Framework.Is.EqualTo(6));
                NUnit.Framework.Assert.That(rbBass.StarMultiplierThresholds[5], NUnit.Framework.Is.EqualTo(6.78f));
                NUnit.Framework.Assert.That(rbGuitar.MaxMultiplier, NUnit.Framework.Is.EqualTo(4));
                NUnit.Framework.Assert.That(rbGuitar.StarMultiplierThresholds[5], NUnit.Framework.Is.EqualTo(4.52f));
                NUnit.Framework.Assert.That(rbGuitar.StarThresholdBasis, NUnit.Framework.Is.EqualTo(unmultiplied));
                NUnit.Framework.Assert.That(rbGuitar.NoStarPowerOverlap, NUnit.Framework.Is.False);
                var rbDrums = rb3.Drums.Create(yargDefaults, solo, fourLane);
                NUnit.Framework.Assert.That(rbDrums.StarMultiplierThresholds[5], NUnit.Framework.Is.EqualTo(4.29f));
                NUnit.Framework.Assert.That(rbDrums.StarThresholdBasis, NUnit.Framework.Is.EqualTo(unmultiplied));
                var rbVox = rb3.Vocals.Create(yargDefaults, solo, YARG.Core.Difficulty.Expert, 60f, false);
                NUnit.Framework.Assert.That(rbVox.StarMultiplierThresholds[5], NUnit.Framework.Is.EqualTo(4.18f));

                // World Tour: 4x everywhere, GH cutoffs, star power can be earned while active
                var wtBass = wt.FiveFretGuitar.Create(yargDefaults, solo, true);
                NUnit.Framework.Assert.That(wtBass.MaxMultiplier, NUnit.Framework.Is.EqualTo(4));
                NUnit.Framework.Assert.That(wtBass.NoStarPowerOverlap, NUnit.Framework.Is.False);
                var wtDrums = wt.Drums.Create(yargDefaults, solo, YARG.Core.Engine.Drums.DrumsEngineParameters.DrumMode.FiveLane);
                NUnit.Framework.Assert.That(wtDrums.MaxMultiplier, NUnit.Framework.Is.EqualTo(4));
                NUnit.Framework.Assert.That(wtDrums.StarMultiplierThresholds[4], NUnit.Framework.Is.EqualTo(2.8f));
                NUnit.Framework.Assert.That(wtDrums.StarThresholdBasis, NUnit.Framework.Is.EqualTo(unmultiplied));
                // Making World Tour must not change GH2 or GH3
                NUnit.Framework.Assert.That(YARG.Core.Game.EnginePreset.GuitarHero2.FiveFretGuitar.NoStarPowerOverlap, NUnit.Framework.Is.True);
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.GuitarHero3.FiveFretGuitar.NoStarPowerOverlap, NUnit.Framework.Is.True);
                // Default preset is unchanged
                NUnit.Framework.Assert.That(YARG.Core.Game.EnginePreset.Default.Drums.Create(yargDefaults, solo, fourLane).StarMultiplierThresholds,
                    NUnit.Framework.Is.EqualTo(yargDefaults));
            });
        }

        [NUnit.Framework.Test]
        public void PerGamePresetsOnlyCoverTheirGamesInstruments()
        {
            NUnit.Framework.Assert.Multiple(() =>
            {
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.SupportsMode(
                    YARG.Core.Game.EnginePreset.GuitarHero2, YARG.Core.GameMode.FourLaneDrums), NUnit.Framework.Is.False);
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.SupportsMode(
                    YARG.Settings.Customization.ClassicEnginePresets.GuitarHeroWorldTour, YARG.Core.GameMode.FiveLaneDrums), NUnit.Framework.Is.True);
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.SupportsMode(
                    YARG.Settings.Customization.ClassicEnginePresets.RockBand1, YARG.Core.GameMode.ProKeys), NUnit.Framework.Is.False);
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.SupportsMode(
                    YARG.Settings.Customization.ClassicEnginePresets.RockBand3, YARG.Core.GameMode.ProKeys), NUnit.Framework.Is.True);
                NUnit.Framework.Assert.That(YARG.Settings.Customization.ClassicEnginePresets.SupportsMode(
                    YARG.Core.Game.EnginePreset.Default, YARG.Core.GameMode.Vocals), NUnit.Framework.Is.True);
            });
        }
    }
}

namespace CareerTests
{
    using System;
    using System.Collections.Generic;
    using NUnit.Framework;
    using YARG.Career;
    using YARG.Core;

    public class CareerMechanicsTests
    {
        private const string CAREER = @"{
            ""name"": ""Mechanics"",
            ""noEncoresOn"": [""easy""],
            ""cashPerStar"": { ""easy"": 10, ""default"": 100 },
            ""fansPerStar"": 50,
            ""store"": [ { ""name"": ""Bonus"", ""artist"": ""X"", ""price"": 500 } ],
            ""tiers"": [
                { ""name"": ""Tier 1"", ""songsToBeat"": { ""easy"": 1, ""default"": 2 },
                  ""songs"": [ {""name"": ""A"", ""artist"": ""X""}, {""name"": ""B"", ""artist"": ""X""} ],
                  ""encore"": {""name"": ""E"", ""artist"": ""X""} },
                { ""name"": ""Tier 2"", ""songs"": [ {""name"": ""C"", ""artist"": ""X""} ] }
            ]}";

        private static Func<CareerSongRef, Difficulty, CareerSongResult?> Results(
            Dictionary<(string, Difficulty), int> stars) =>
            (song, difficulty) => stars.TryGetValue((song.Name, difficulty), out int s)
                ? new CareerSongResult { BestStars = s }
                : null;

        [Test]
        public void SongsToBeat_AndEncores_DependOnDifficulty()
        {
            var career = CareerDefinition.FromJson("m", CAREER);
            var results = Results(new() { [("A", Difficulty.Easy)] = 3 });

            var easy = CareerRules.Evaluate(career, Difficulty.Easy, results);
            var expert = CareerRules.Evaluate(career, Difficulty.Expert, results);
            Assert.Multiple(() =>
            {
                Assert.That(easy.Tiers[0].RequiredSongs, Is.EqualTo(1));
                Assert.That(easy.Tiers[0].Songs, Has.Count.EqualTo(2), "no encore on easy");
                Assert.That(easy.Tiers[0].IsComplete, Is.True);
                Assert.That(easy.Tiers[1].IsUnlocked, Is.True);
                Assert.That(expert.Tiers[0].RequiredSongs, Is.EqualTo(2));
                Assert.That(expert.Tiers[0].Songs, Has.Count.EqualTo(3));
                Assert.That(expert.Tiers[1].IsUnlocked, Is.False);
            });
        }

        [Test]
        public void Cash_IsSharedAcrossDifficulties_AndStoreSpendsIt()
        {
            var career = CareerDefinition.FromJson("m", CAREER);
            var results = Results(new() { [("A", Difficulty.Easy)] = 5, [("A", Difficulty.Expert)] = 4 });

            var notBought = CareerRules.Evaluate(career, Difficulty.Expert, results);
            var bought = CareerRules.Evaluate(career, Difficulty.Expert, results, _ => true);
            Assert.Multiple(() =>
            {
                Assert.That(notBought.Cash, Is.EqualTo(5 * 10 + 4 * 100));
                Assert.That(notBought.Store[0].CanAfford, Is.False, "450 < 500");
                Assert.That(bought.Cash, Is.EqualTo(450 - 500));
                Assert.That(notBought.Fans, Is.EqualTo(4 * 50), "fans count this difficulty only");
            });
        }

        [Test]
        public void Purchases_RoundTrip()
        {
            var progress = new CareerProgress();
            var item = new CareerStoreItem { Name = "Bonus", Artist = "X", Price = 1 };
            var profile = Guid.NewGuid();
            progress.MarkBought("m", profile, item);
            var loaded = CareerProgress.FromJson(progress.ToJson());
            Assert.That(loaded.IsBought("m", profile, item), Is.True);
            Assert.That(loaded.IsBought("m", Guid.NewGuid(), item), Is.False);
        }
    }
}

namespace CareerTests
{
    using System;
    using System.Collections.Generic;
    using NUnit.Framework;
    using YARG.Career;
    using YARG.Core;

    public class CareerGigTests
    {
        private const string RB_TOUR = @"{
            ""name"": ""Tour"",
            ""unlockStyle"": ""stars"",
            ""fansPerStar"": { ""default"": 10 },
            ""tiers"": [
                { ""name"": ""City 1"",
                  ""gigs"": [
                    { ""name"": ""Opening Gig"", ""songs"": [ {""name"": ""A"", ""artist"": ""X""}, {""name"": ""B"", ""artist"": ""X""} ] },
                    { ""name"": ""Mystery Gig"", ""mystery"": true, ""starsToUnlock"": 5,
                      ""songs"": [ {""name"": ""C"", ""artist"": ""X""} ] },
                    { ""name"": ""Your Pick"", ""choose"": 2 }
                  ] },
                { ""name"": ""City 2"", ""starsToUnlock"": 8, ""fansToUnlock"": 80,
                  ""gigs"": [ { ""name"": ""Big Show"", ""songs"": [ {""name"": ""D"", ""artist"": ""X""} ] } ] }
            ]
        }";

        [Test]
        public void ExampleTourParses()
        {
            string path = System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..",
                "Docs", "Careers", "example-rb-tour.json");
            var career = CareerDefinition.FromJson("example-rb-tour", System.IO.File.ReadAllText(path));
            Assert.That(career.Tiers[0].Gigs, Has.Count.EqualTo(3));
            Assert.That(career.Tiers[0].Gigs![2].Choose, Is.EqualTo(3));
        }

        private static CareerState Eval(CareerDefinition career, Dictionary<string, int> gigStars) =>
            CareerRules.Evaluate(career, Difficulty.Expert, (_, _) => null, null,
                (key, difficulty) => difficulty == Difficulty.Expert && gigStars.TryGetValue(key, out int stars)
                    ? new CareerSongResult { BestStars = stars }
                    : null);

        private static string Key(CareerDefinition career, int tier, int gig) =>
            CareerGig.MakeKey(career.Tiers[tier], career.Tiers[tier].Gigs![gig]);

        [Test]
        public void GigStarsUnlockGigsAndTiers()
        {
            var career = CareerDefinition.FromJson("tour", RB_TOUR);

            var fresh = Eval(career, new Dictionary<string, int>());
            Assert.Multiple(() =>
            {
                Assert.That(fresh.Tiers[0].Gigs[0].IsUnlocked, Is.True);
                Assert.That(fresh.Tiers[0].Gigs[1].IsUnlocked, Is.False);
                Assert.That(fresh.Tiers[0].Gigs[1].IsRevealed, Is.False);
                Assert.That(fresh.Tiers[1].IsUnlocked, Is.False);
                Assert.That(fresh.Tiers[0].RequiredGigs, Is.EqualTo(3));
            });

            var afterOpening = Eval(career, new Dictionary<string, int> { [Key(career, 0, 0)] = 8 });
            Assert.Multiple(() =>
            {
                Assert.That(afterOpening.TotalStars, Is.EqualTo(8));
                Assert.That(afterOpening.Fans, Is.EqualTo(80));
                Assert.That(afterOpening.Tiers[0].Gigs[0].IsComplete, Is.True);
                Assert.That(afterOpening.Tiers[0].Gigs[1].IsUnlocked, Is.True);
                Assert.That(afterOpening.Tiers[0].GigsBeaten, Is.EqualTo(1));
                Assert.That(afterOpening.Tiers[0].IsComplete, Is.False);
                Assert.That(afterOpening.Tiers[1].IsUnlocked, Is.True);
            });
        }

        [Test]
        public void MysteryRevealsAfterPlayingAndChoosePoolHasUnlockedSongs()
        {
            var career = CareerDefinition.FromJson("tour", RB_TOUR);
            var state = Eval(career, new Dictionary<string, int>
            {
                [Key(career, 0, 0)] = 5,
                [Key(career, 0, 1)] = 3,
                [Key(career, 0, 2)] = 6,
            });

            Assert.Multiple(() =>
            {
                Assert.That(state.Tiers[0].Gigs[1].IsRevealed, Is.True);
                // Pool = songs from unlocked gigs so far: A, B (opening) and C (mystery)
                Assert.That(state.Tiers[0].Gigs[2].Pool.ConvertAll(s => s.Name), Is.EqualTo(new[] { "A", "B", "C" }));
                Assert.That(state.Tiers[0].IsComplete, Is.True);
                Assert.That(state.TotalStars, Is.EqualTo(14));
            });
        }

        [Test]
        public void GigResultsRoundTrip()
        {
            var progress = new CareerProgress();
            var profile = Guid.NewGuid();
            Assert.That(progress.RecordGig("t", profile, Difficulty.Hard, "gig:a/b", 9, 1000), Is.True);
            Assert.That(progress.RecordGig("t", profile, Difficulty.Hard, "gig:a/b", 7, 900), Is.False);

            var loaded = CareerProgress.FromJson(progress.ToJson());
            Assert.Multiple(() =>
            {
                Assert.That(loaded.GetGigResult("t", profile, Difficulty.Hard, "gig:a/b")!.BestStars, Is.EqualTo(9));
                Assert.That(loaded.GetGigResult("t", profile, Difficulty.Expert, "gig:a/b"), Is.Null);
            });
        }
    }
}

namespace CareerTests
{
    using System.Collections.Generic;
    using System.IO;
    using NUnit.Framework;
    using YARG.Career;

    public class CareerGeneratorTests
    {
        private static string P(params string[] parts) => Path.Combine(parts);

        private static GeneratorSong Song(string location, string name, string source = "", int track = 0, string tier = "") =>
            new() { Location = location, Name = name, Artist = "Artist " + name, Source = source, PlaylistTrack = track, SubPlaylist = tier };

        [Test]
        public void BuildsCareerFromGameAndTierFolders()
        {
            string root = P("songs");
            string game = P(root, "Guitar Hero II");
            var songs = new List<GeneratorSong>
            {
                Song(P(game, "10. Last Tier", "x"), "X"),
                Song(P(game, "2. Second", "c"), "C"),
                Song(P(game, "2. Second", "d"), "D"),
                Song(P(game, "1. Opening Licks", "b song"), "B"),
                Song(P(game, "1. Opening Licks", "a song"), "A"),
                Song(P(game, "1. Opening Licks", "z encore"), "Z"),
                // Loose song folder directly in the songs folder: ignored
                Song(P(root, "loose"), "Loose"),
            };

            var careers = CareerGenerator.Generate(new[] { root }, songs);
            Assert.That(careers, Has.Count.EqualTo(1));
            var career = careers[0];
            Assert.Multiple(() =>
            {
                Assert.That(career.Name, Is.EqualTo("Guitar Hero II"));
                Assert.That(career.EnginePreset, Is.EqualTo("GH2"));
                Assert.That(career.Tiers.ConvertAll(t => t.Name), Is.EqualTo(new[] { "Opening Licks", "Second", "Last Tier" }));
                Assert.That(career.Tiers[0].Songs.ConvertAll(s => s.Name), Is.EqualTo(new[] { "A", "B" }));
                Assert.That(career.Tiers[0].Encore!.Name, Is.EqualTo("Z"));
                // One song: no encore
                Assert.That(career.Tiers[2].Encore, Is.Null);
            });

            // The written file loads back as the same career
            var reloaded = CareerDefinition.FromJson("x", CareerGenerator.ToJson(career));
            Assert.Multiple(() =>
            {
                Assert.That(reloaded.Tiers, Has.Count.EqualTo(3));
                Assert.That(reloaded.Tiers[0].Encore!.Name, Is.EqualTo("Z"));
                Assert.That(reloaded.NoEncoresOn, Is.EqualTo(new[] { YARG.Core.Difficulty.Easy }));
                Assert.That(CareerGenerator.ToJson(career), Does.Not.Contain("\"Key\""));
            });
        }

        [Test]
        public void PlaylistTrackOrdersSongs()
        {
            string game = P("songs", "My Game");
            var songs = new List<GeneratorSong>
            {
                Song(P(game, "Tier A", "1"), "First by name", track: 2),
                Song(P(game, "Tier A", "2"), "Second by name", track: 1),
                Song(P(game, "Tier B", "3"), "Other"),
            };

            var career = CareerGenerator.Generate(new[] { "songs" }, songs)[0];
            Assert.That(career.Tiers[0].Songs.ConvertAll(s => s.Name), Is.EqualTo(new[] { "Second by name", "First by name" }));
            Assert.That(career.EnginePreset, Is.Null);
        }

        [Test]
        public void LooseSongFoldersBecomeTheirOwnCareers()
        {
            // Songs\Rock Band 2\Song and Songs\Guitar Hero II\Guitar Hero II\Song (+ Tutorials)
            string root = P("songs");
            var songs = new List<GeneratorSong>
            {
                Song(P(root, "Rock Band 2", "Band B - Two"), "Two"),
                Song(P(root, "Rock Band 2", "Band A - One"), "One"),
                Song(P(root, "Guitar Hero II", "Guitar Hero II", "s1"), "Shout", tier: "1. Opening Licks", track: 2),
                Song(P(root, "Guitar Hero II", "Guitar Hero II", "s2"), "Mother", tier: "1. Opening Licks", track: 1),
                Song(P(root, "Guitar Hero II", "Guitar Hero II", "s3"), "Encore1", tier: "1. Opening Licks", track: 3),
                Song(P(root, "Guitar Hero II", "Guitar Hero II", "s4"), "Later", tier: "2. Amp Warmers", track: 4),
                Song(P(root, "Guitar Hero II", "Guitar Hero II", "s5"), "Later2", tier: "2. Amp Warmers", track: 5),
                Song(P(root, "Guitar Hero II", "Guitar Hero II Tutorials", "t"), "Tutorial"),
            };

            var careers = CareerGenerator.Generate(new[] { root }, songs);
            Assert.That(careers.ConvertAll(c => c.Name), Is.EqualTo(new[] { "Guitar Hero II", "Rock Band 2" }));

            var gh2 = careers[0];
            var rb2 = careers[1];
            Assert.Multiple(() =>
            {
                Assert.That(gh2.EnginePreset, Is.EqualTo("GH2"));
                Assert.That(gh2.Tiers.ConvertAll(t => t.Name), Is.EqualTo(new[] { "Opening Licks", "Amp Warmers" }));
                Assert.That(gh2.Tiers[0].Songs.ConvertAll(s => s.Name), Is.EqualTo(new[] { "Mother", "Shout" }));
                Assert.That(gh2.Tiers[0].Encore!.Name, Is.EqualTo("Encore1"));

                Assert.That(rb2.EnginePreset, Is.EqualTo("RB2"));
                Assert.That(rb2.Tiers, Has.Count.EqualTo(1));
                Assert.That(rb2.Tiers[0].Songs.ConvertAll(s => s.Name), Is.EqualTo(new[] { "One", "Two" }));
                Assert.That(rb2.Tiers[0].Encore, Is.Null);
            });
        }

        [TestCase("Guitar Hero", "", ExpectedResult = "GH1")]
        [TestCase("Guitar Hero III - Legends of Rock", "", ExpectedResult = "GH3")]
        [TestCase("Guitar Hero World Tour", "", ExpectedResult = "GHWT")]
        [TestCase("Rock Band 2", "", ExpectedResult = "RB2")]
        [TestCase("Rock Band", "", ExpectedResult = "RB1")]
        [TestCase("Whatever", "rb3", ExpectedResult = "RB3")]
        [TestCase("Whatever", "", ExpectedResult = null)]
        public string? GuessesPreset(string folder, string source) =>
            CareerGenerator.GuessEnginePreset(folder, new[] { Song("x", "x", source) });
    }
}

namespace CareerTests
{
    using System.Linq;
    using NUnit.Framework;
    using YARG.Career;

    public class CareerTextImporterTests
    {
        [Test]
        public void ReadsPastedTableInTierOrder()
        {
            // Same shape as a table copied from a web page: tabs between columns, rows sorted by title
            string text = string.Join("\n",
                "Year\tSong title\tArtist\tOriginal Master Recording\tPlayStation 2 Tier\tXbox 360 Tier",
                "1976\t\"Alpha\"\tBand A\tNo\t2. Second Tier\t2. Second Tier",
                "1980\t\"Bravo\"[a]\tBand B\tYes\t1. First Tier\t1. First Tier",
                "1990\t\"Charlie\"\tBand C\tYes\t—\t3. Xbox Only",
                "1991\t\"Delta\"^a\tBand D\tYes\t1. First Tier\t1. First Tier",
                "1992\t\"Echo\"\tBand E\tYes\t10. Last Tier\t10. Last Tier");

            var career = CareerTextImporter.Parse("Guitar Hero II", text);
            Assert.Multiple(() =>
            {
                Assert.That(career.EnginePreset, Is.EqualTo("GH2"));
                Assert.That(career.Tiers.Select(t => t.Name), Is.EqualTo(new[] { "First Tier", "Second Tier", "Last Tier" }));
                Assert.That(career.Tiers[0].Songs.Select(s => s.Name), Is.EqualTo(new[] { "Bravo", "Delta" }));
                Assert.That(career.Tiers[0].Songs[0].Artist, Is.EqualTo("Band B"));
                Assert.That(career.Store!.Select(s => s.Name), Is.EqualTo(new[] { "Charlie" }));
            });

            // Picking the other platform's column
            var xbox = CareerTextImporter.Parse("Guitar Hero II", "column: Xbox 360\n" + text);
            Assert.That(xbox.Tiers.Select(t => t.Name), Is.EqualTo(new[] { "First Tier", "Second Tier", "Xbox Only", "Last Tier" }));
            Assert.That(xbox.Store, Is.Empty);
        }

        [Test]
        public void ReadsSimpleList()
        {
            string text = string.Join("\n",
                "// my GH3 career",
                "preset: GH3",
                "songsToBeat: 3",
                "1. Starting Out Small",
                "Venue: The Small Club",
                "Song One - Artist One",
                "2. Song - Two - Artist Two",
                "Encore: Big Finish - Artist Three",
                "",
                "2. Your First Real Gig",
                "Another Song - Artist Four");

            var career = CareerTextImporter.Parse("whatever", text);
            Assert.Multiple(() =>
            {
                Assert.That(career.EnginePreset, Is.EqualTo("GH3"));
                Assert.That(career.Tiers, Has.Count.EqualTo(2));
                Assert.That(career.Tiers[0].Name, Is.EqualTo("Starting Out Small"));
                Assert.That(career.Tiers[0].Venue, Is.EqualTo("The Small Club"));
                Assert.That(career.Tiers[0].Songs.Select(s => s.Name), Is.EqualTo(new[] { "Song One", "Song - Two" }));
                Assert.That(career.Tiers[0].Encore!.Artist, Is.EqualTo("Artist Three"));
                Assert.That(career.Tiers[0].RequiredSongs(YARG.Core.Difficulty.Expert), Is.EqualTo(2));
                Assert.That(career.Tiers[1].Songs[0].Name, Is.EqualTo("Another Song"));
            });
        }

        [Test]
        public void ReadsSeveralSongsByOneArtistAndDuels()
        {
            string text = string.Join("\n",
                "* Venue One (Place): “Song A” — Band A; encore: “Song B” — Band B; guitar duel: “Duel” — Boss.",
                "* Venue Two (Place): “X,” “Y,” and “Z” — Band C.",
                "gigs contain 3–6 songs, and some have an encore");

            var career = CareerTextImporter.Parse("Guitar Hero World Tour", text);
            Assert.Multiple(() =>
            {
                Assert.That(career.EnginePreset, Is.EqualTo("GHWT"));
                Assert.That(career.Tiers, Has.Count.EqualTo(2));
                Assert.That(career.Tiers[0].Songs.Select(s => s.Name), Is.EqualTo(new[] { "Song A", "Duel" }));
                Assert.That(career.Tiers[0].Encore!.Name, Is.EqualTo("Song B"));
                Assert.That(career.Tiers[1].Songs.Select(s => s.Name), Is.EqualTo(new[] { "X", "Y", "Z" }));
                Assert.That(career.Tiers[1].Songs.Select(s => s.Artist).Distinct(), Is.EqualTo(new[] { "Band C" }));
            });
        }

        [Test]
        public void ReadsByArtistYearLinesAndLabels()
        {
            string text = string.Join("\n",
                "Tier One: Starting Out Small",
                "",
                "Song A - by Band A - 1975",
                "Song B - by Band B -",
                "Guitar Battle - Rival - 2007",
                "Encore: Song C - by Band C -- 1975",
                "Co-op Encore: Song D - by Band D -- 1994",
                "Tier Two: Next",
                "Final Battle Vs Boss: Last Song - by Band E - 2007",
                "Bonus Songs",
                "Extra Song- Band F - 2006",
                "Other: Song G — Band G; Song H — Band H. Encore: Song I — Band I.");

            var career = CareerTextImporter.Parse("Guitar Hero III", text);
            Assert.Multiple(() =>
            {
                Assert.That(career.Tiers.Select(t => t.Name), Is.EqualTo(new[] { "Tier One: Starting Out Small", "Tier Two: Next", "Other" }));
                Assert.That(career.Tiers[0].Songs.Select(s => s.Name + "/" + s.Artist),
                    Is.EqualTo(new[] { "Song A/Band A", "Song B/Band B", "Guitar Battle/Rival" }));
                Assert.That(career.Tiers[0].Encore!.Artist, Is.EqualTo("Band C"));
                Assert.That(career.Tiers[1].Songs.Select(s => s.Name), Is.EqualTo(new[] { "Last Song" }));
                Assert.That(career.Store!.Select(s => s.Name + "/" + s.Artist), Is.EqualTo(new[] { "Extra Song/Band F" }));
                Assert.That(career.Tiers[2].Songs.Select(s => s.Name), Is.EqualTo(new[] { "Song G", "Song H" }));
                Assert.That(career.Tiers[2].Encore!.Name, Is.EqualTo("Song I"));
            });
        }

        [Test]
        public void ReadsCareerTableThenBonusTable()
        {
            string text = string.Join("\n",
                "Song title\tArtist\tYear\tTier",
                "\"Beta\"\tBand B\t1980\t2. Second",
                "\"Alpha\"\tBand A\t1970\t1. First",
                "Bonus songs",
                "Song title\tArtist\tYear",
                "\"Extra\"\tBand X\t2005");

            var career = CareerTextImporter.Parse("Guitar Hero", text);
            Assert.Multiple(() =>
            {
                Assert.That(career.Tiers.Select(t => t.Name), Is.EqualTo(new[] { "First", "Second" }));
                Assert.That(career.Store!.Select(s => s.Name), Is.EqualTo(new[] { "Extra" }));
            });
        }

        [Test]
        public void ReadsOneLinePerTierProse()
        {
            string text = string.Join("\n",
                "my game",
                "",
                "First Tier: “Song A” — Band A; “Rock ’n’ Roll” — Band B & the Bs; encore: “Song C” — Band C.",
                "",
                "Axe-Men: “Song D” — Band D; encore: “Comin’” — Band E.",
                "",
                "The 2 bonus tracks in the game are:",
                "",
                "    “Bonus One” — Band F",
                "    “Bonus Two” — Band G");

            var career = CareerTextImporter.Parse("Guitar Hero", text);
            Assert.Multiple(() =>
            {
                Assert.That(career.EnginePreset, Is.EqualTo("GH1"));
                Assert.That(career.Tiers.Select(t => t.Name), Is.EqualTo(new[] { "First Tier", "Axe-Men" }));
                Assert.That(career.Tiers[0].Songs.Select(s => s.Name), Is.EqualTo(new[] { "Song A", "Rock ’n’ Roll" }));
                Assert.That(career.Tiers[0].Songs[1].Artist, Is.EqualTo("Band B & the Bs"));
                Assert.That(career.Tiers[0].Encore!.Name, Is.EqualTo("Song C"));
                Assert.That(career.Tiers[0].Encore!.Artist, Is.EqualTo("Band C"));
                Assert.That(career.Tiers[1].Encore!.Artist, Is.EqualTo("Band E"));
                Assert.That(career.Store!.Select(s => s.Name), Is.EqualTo(new[] { "Bonus One", "Bonus Two" }));
            });
        }

        [Test]
        public void TableWithoutTierColumnExplainsTheProblem()
        {
            var e = Assert.Throws<System.FormatException>(() =>
                CareerTextImporter.Parse("x", "Song title\tArtist\nA\tB"));
            Assert.That(e!.Message, Does.Contain("tier column"));
        }
    }
}

namespace CareerTests
{
    using System.Collections.Generic;
    using System.Linq;
    using NUnit.Framework;
    using YARG.Career;
    using YARG.Core;

    public class RoadChallengeTests
    {
        private static CareerPlayStats Player(int stars, int hit = 100, int total = 100, int combo = 50, int od = 0, double odSeconds = 0) =>
            new() { Stars = stars, NotesHit = hit, TotalNotes = total, MaxCombo = combo, OverdriveActivations = od, SecondsInOverdrive = odSeconds };

        [Test]
        public void SongSpadesAreBandStarsPlusChallengeBonus()
        {
            var band = new List<CareerPlayStats> { Player(5, od: 2), Player(4, od: 2) };
            Assert.Multiple(() =>
            {
                // Average of 5 and 4 stars, rounded down
                Assert.That(CareerSpades.BandStars(band), Is.EqualTo(4));
                // 4 deployments in total reaches the 4th default goal
                Assert.That(CareerSpades.BonusSpades(RoadChallenge.OverdriveOverdose, null, band), Is.EqualTo(4));
                Assert.That(CareerSpades.SongSpades(RoadChallenge.OverdriveOverdose, null, band), Is.EqualTo(8));
                Assert.That(CareerSpades.SongSpades(RoadChallenge.None, null, band), Is.EqualTo(4));
                // All for One is scored on the weakest player
                var uneven = new List<CareerPlayStats> { Player(5, hit: 100), Player(5, hit: 84) };
                Assert.That(CareerSpades.BonusSpades(RoadChallenge.AllForOne, null, uneven), Is.EqualTo(1));
                // Custom goals
                Assert.That(CareerSpades.BonusSpades(RoadChallenge.OverdriveOverdose, new double[] { 10 }, band), Is.EqualTo(0));
                // Gold stars count as 5
                Assert.That(CareerSpades.BandStars(new List<CareerPlayStats> { Player(6) }), Is.EqualTo(5));
            });
        }

        [Test]
        public void MedalsDefaultToSpadesPerSong()
        {
            var thresholds = CareerSpades.GetMedalThresholds(null, 3);
            Assert.Multiple(() =>
            {
                Assert.That((thresholds.Bronze, thresholds.Silver, thresholds.Gold), Is.EqualTo((12, 18, 24)));
                Assert.That(CareerSpades.Medal(17, thresholds), Is.EqualTo(CareerMedal.Bronze));
                Assert.That(CareerSpades.Medal(24, thresholds), Is.EqualTo(CareerMedal.Gold));
                Assert.That(CareerSpades.Medal(3, thresholds), Is.EqualTo(CareerMedal.None));
            });
        }

        [Test]
        public void TextFileWithGigsAndChallenges()
        {
            string text = string.Join("\n",
                "preset: RB3",
                "gigsToBeat: 1",
                "1. First Stop",
                "Venue: Some Club",
                "Gig: Fixed Set",
                "Challenge: Overdrive Overdose",
                "Song A - Band A",
                "Song B - Band B",
                "Gig: Pick Three",
                "Choose: 3",
                "Gig: Surprise",
                "Random: 2",
                "Challenge: streakmania",
                "Medals: 5/10/15",
                "2. Second Stop",
                "Gig: Only Gig",
                "Mystery: yes",
                "Song C - Band C");

            var career = CareerTextImporter.Parse("Rock Band 3", text);
            var first = career.Tiers[0];
            Assert.Multiple(() =>
            {
                Assert.That(career.UsesSpades, Is.True);
                Assert.That(first.Venue, Is.EqualTo("Some Club"));
                Assert.That(first.Gigs!.Select(g => g.Name), Is.EqualTo(new[] { "Fixed Set", "Pick Three", "Surprise" }));
                Assert.That(first.Gigs![0].Challenge, Is.EqualTo(RoadChallenge.OverdriveOverdose));
                Assert.That(first.Gigs![0].Songs.Select(s => s.Name), Is.EqualTo(new[] { "Song A", "Song B" }));
                Assert.That(first.Gigs![1].Choose, Is.EqualTo(3));
                Assert.That(first.Gigs![2].Random, Is.EqualTo(2));
                Assert.That(first.Gigs![2].Challenge, Is.EqualTo(RoadChallenge.Streakmania));
                Assert.That(first.Gigs![2].Medals!.Gold, Is.EqualTo(15));
                Assert.That(first.RequiredGigs(Difficulty.Expert), Is.EqualTo(1));
                Assert.That(career.Tiers[1].Gigs![0].Mystery, Is.True);
                Assert.That(first.Songs, Is.Empty);
            });

            // Finishing any one gig at the first stop opens the second stop, and spades add up
            string fixedKey = CareerGig.MakeKey(first, first.Gigs![0]);
            var state = CareerRules.Evaluate(career, Difficulty.Expert, (_, _) => null, null,
                (key, _) => key == fixedKey ? new CareerSongResult { BestStars = 10, BestSpades = 17 } : null);
            Assert.Multiple(() =>
            {
                Assert.That(state.Tiers[0].IsComplete, Is.True);
                Assert.That(state.Tiers[1].IsUnlocked, Is.True);
                Assert.That(state.TotalSpades, Is.EqualTo(17));
                // 2 songs: silver at 12, gold at 16
                Assert.That(state.Tiers[0].Gigs[0].Medal, Is.EqualTo(CareerMedal.Gold));
            });
        }

        [Test]
        public void BonusSongsCostCashByDefault()
        {
            string text = string.Join("\n",
                "Opening: Song A - Band A; Song B - Band B",
                "Bonus songs:",
                "Extra - Band X");
            var career = CareerTextImporter.Parse("Guitar Hero II", text);
            Assert.Multiple(() =>
            {
                Assert.That(career.Store!.Single().Price, Is.EqualTo(1000));
                // Guitar Hero pays by star rating
                Assert.That(career.CashPerStar, Is.Null);
                Assert.That(career.CashForSong(2, Difficulty.Expert), Is.EqualTo(0));
                Assert.That(career.CashForSong(3, Difficulty.Expert), Is.EqualTo(100));
                Assert.That(career.CashForSong(4, Difficulty.Easy), Is.EqualTo(350));
                Assert.That(career.CashForSong(5, Difficulty.Expert), Is.EqualTo(750));
            });

            var custom = CareerTextImporter.Parse("Guitar Hero II", "cash: $75\nprice: $2,500\n" + text);
            Assert.That(custom.Store!.Single().Price, Is.EqualTo(2500));
            Assert.That(custom.CashPerStar!.Get(Difficulty.Hard), Is.EqualTo(75));
        }

        [Test]
        public void RockBandWikiTableWithBonusSectionAndInstrumentTiers()
        {
            string text = string.Join("\n",
                "preset: RB1",
                "column: Drums",
                "Song title\tArtist\tBand\tGuitar\tDrums",
                "Late Song (Cover) \tBand A \tTier 1 \tTier 1 \tTier 2 ",
                "Early Song \tBand B \tTier 2 \tTier 2 \tTier 1 ",
                "The Bonus Setlist",
                "These are the bonus songs.",
                "Song title\tArtist\tBand\tGuitar\tDrums",
                "Extra \tBand X \tTier 2 \tTier 3 \tTier 1 ");
            var career = CareerTextImporter.Parse("Rock Band 1 (Drums)", text);
            Assert.Multiple(() =>
            {
                Assert.That(career.Tiers.Select(t => t.Name), Is.EqualTo(new[] { "Tier 1", "Tier 2" }));
                Assert.That(career.Tiers[0].Songs.Single().Name, Is.EqualTo("Early Song"));
                Assert.That(career.Tiers[1].Songs.Single().Name, Is.EqualTo("Late Song"));
                Assert.That(career.Store!.Single().Name, Is.EqualTo("Extra"));
            });
        }

        [Test]
        public void StarRatingCashTierBonusAndListedPrices()
        {
            string text = string.Join("\n",
                "cash: 3 stars $200, 4 stars $400, 5 stars $1,000",
                "tierBonus: $500",
                "Opening: Song A - Band A; Song B - Band B",
                "Bonus songs:",
                "Extra - Band X - $2,000",
                "Other (Live) - Band Y ($3000)",
                "Cheap - Band Z");
            var career = CareerTextImporter.Parse("Guitar Hero II", text);
            Assert.Multiple(() =>
            {
                Assert.That(career.CashForSong(4, Difficulty.Hard), Is.EqualTo(400));
                Assert.That(career.CashForSong(5, Difficulty.Hard), Is.EqualTo(1000));
                Assert.That(career.Store!.Select(i => i.Name), Is.EqualTo(new[] { "Extra", "Other (Live)", "Cheap" }));
                Assert.That(career.Store!.Select(i => i.Price), Is.EqualTo(new[] { 2000, 3000, 1000 }));
            });

            var slashes = CareerTextImporter.Parse("Guitar Hero", "cash: 100/350/750\n" + text.Substring(text.IndexOf('\n') + 1));
            Assert.That(slashes.CashForSong(3, Difficulty.Expert), Is.EqualTo(100));

            // One tier finished on Expert (both songs at 4 stars, no encore) and one song at 5 stars on Hard
            var results = new Dictionary<(string, Difficulty), CareerSongResult>
            {
                [(career.Tiers[0].Songs[0].Key, Difficulty.Expert)] = new CareerSongResult { BestStars = 4 },
                [(career.Tiers[0].Songs[1].Key, Difficulty.Expert)] = new CareerSongResult { BestStars = 4 },
                [(career.Tiers[0].Songs[0].Key, Difficulty.Hard)] = new CareerSongResult { BestStars = 5 },
            };
            var state = CareerRules.Evaluate(career, Difficulty.Expert,
                (song, difficulty) => results.TryGetValue((song.Key, difficulty), out var r) ? r : null);
            Assert.That(state.Cash, Is.EqualTo(400 + 400 + 500 + 1000));
        }
    }
}
