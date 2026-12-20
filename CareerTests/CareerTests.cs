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

    private static Func<CareerSongRef, CareerSongResult?> Results(Dictionary<string, int> starsBySong) =>
        song => starsBySong.TryGetValue(song.Name, out int stars) ? new CareerSongResult { BestStars = stars } : null;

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
            Assert.That(career.Tiers[0].RequiredSongs, Is.EqualTo(2));
            Assert.That(career.Tiers[1].RequiredSongs, Is.EqualTo(1));
        });
    }

    [Test]
    public void NewCareer_OnlyFirstTierOpen_EncoreLocked()
    {
        var state = CareerRules.Evaluate(CareerDefinition.FromJson("t", GH_STYLE), Results(new Dictionary<string,int>()));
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
        var state = CareerRules.Evaluate(CareerDefinition.FromJson("t", GH_STYLE),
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
        var state = CareerRules.Evaluate(CareerDefinition.FromJson("t", GH_STYLE),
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
        var state = CareerRules.Evaluate(CareerDefinition.FromJson("t", GH_STYLE),
            Results(new Dictionary<string,int>() { ["Song A"] = 3, ["Song C"] = 4, ["Encore 1"] = 5, ["Song D"] = 3 }));
        Assert.That(state.IsComplete, Is.True);
    }

    [Test]
    public void MinimumStars_LowResultsDoNotCount()
    {
        var career = CareerDefinition.FromJson("t", GH_STYLE);
        career.MinimumStarsToBeat = 3;
        var state = CareerRules.Evaluate(career, Results(new Dictionary<string,int>() { ["Song A"] = 2, ["Song B"] = 3 }));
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

        var before = CareerRules.Evaluate(career, Results(new Dictionary<string,int>() { ["Song A"] = 4 }));
        var after = CareerRules.Evaluate(career, Results(new Dictionary<string,int>() { ["Song A"] = 5 }));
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
                    NUnit.Framework.Is.EqualTo(YARG.Core.Game.EnginePreset.Defaults.Count + 2));
            });
        }
    }
}
