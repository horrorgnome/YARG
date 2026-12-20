#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace YARG.Career
{
    /// <summary>
    /// Rock Band 3 style road challenge goals. Each one turns how the band played a song into
    /// 0 to 5 bonus spades, on top of one spade per star.
    /// </summary>
    public enum RoadChallenge
    {
        /// <summary>Only stars earn spades.</summary>
        None,

        /// <summary>Deploy overdrive as many times as you can.</summary>
        OverdriveOverdose,

        /// <summary>Build long note streaks.</summary>
        Streakmania,

        /// <summary>Everyone plays accurately. Scored on the least accurate player.</summary>
        AllForOne,

        /// <summary>Stay in overdrive and keep streaks going in it. Scored on total time in overdrive.</summary>
        OverdriveStreak,

        /// <summary>Keep someone in overdrive at all times. Scored on total time in overdrive.</summary>
        OverdriveChain,

        /// <summary>Everyone takes a turn in the spotlight. Scored on how many players built a long streak.</summary>
        ShareTheSpotlight,
    }

    public enum CareerMedal
    {
        None,
        Bronze,
        Silver,
        Gold,
    }

    /// <summary>
    /// How one player did on one song, as road challenges need it.
    /// </summary>
    public class CareerPlayStats
    {
        public int Stars;
        public int NotesHit;
        public int TotalNotes;
        public int MaxCombo;
        public int OverdriveActivations;
        public double SecondsInOverdrive;

        public double Accuracy => TotalNotes <= 0 ? 1 : (double) NotesHit / TotalNotes;
        public double StreakFraction => TotalNotes <= 0 ? 1 : (double) MaxCombo / TotalNotes;
    }

    /// <summary>
    /// Spade totals needed for each medal on a gig.
    /// </summary>
    public class CareerMedalThresholds
    {
        [JsonProperty("bronze")]
        public int Bronze;

        [JsonProperty("silver")]
        public int Silver;

        [JsonProperty("gold")]
        public int Gold;
    }

    public static class CareerSpades
    {
        public const int MAX_BONUS_SPADES_PER_SONG = 5;
        private const int MAX_STAR_SPADES_PER_SONG = 5;

        // Default goals for 1 to 5 bonus spades. These are best guesses: Rock Band 3's exact
        // numbers aren't documented. A gig can set its own with "bonusSpades".
        private static readonly Dictionary<RoadChallenge, double[]> DefaultThresholds = new()
        {
            [RoadChallenge.OverdriveOverdose] = new double[] { 1, 2, 3, 4, 6 },          // deployments, whole band
            [RoadChallenge.Streakmania]       = new[] { 0.25, 0.4, 0.55, 0.7, 0.9 },     // longest streak / notes, band average
            [RoadChallenge.AllForOne]         = new[] { 0.8, 0.85, 0.9, 0.95, 0.98 },    // lowest accuracy in the band
            [RoadChallenge.OverdriveStreak]   = new double[] { 10, 20, 30, 45, 60 },     // seconds in overdrive, whole band
            [RoadChallenge.OverdriveChain]    = new double[] { 10, 20, 30, 45, 60 },     // seconds in overdrive, whole band
            [RoadChallenge.ShareTheSpotlight] = new[] { 0.2, 0.4, 0.6, 0.8, 1.0 },       // share of players with a long streak
        };

        // Default medal cut-offs, in spades per song played (best guesses).
        private const int BRONZE_PER_SONG = 4;
        private const int SILVER_PER_SONG = 6;
        private const int GOLD_PER_SONG = 8;

        public static double[]? GetThresholds(RoadChallenge challenge, double[]? custom)
        {
            if (challenge == RoadChallenge.None)
            {
                return null;
            }

            return custom is { Length: > 0 } ? custom : DefaultThresholds[challenge];
        }

        /// <summary>
        /// The number a challenge is scored on, for the whole band on one song.
        /// </summary>
        public static double Measure(RoadChallenge challenge, IReadOnlyList<CareerPlayStats> band)
        {
            if (band.Count == 0)
            {
                return 0;
            }

            return challenge switch
            {
                RoadChallenge.OverdriveOverdose => band.Sum(p => p.OverdriveActivations),
                RoadChallenge.Streakmania       => band.Average(p => p.StreakFraction),
                RoadChallenge.AllForOne         => band.Min(p => p.Accuracy),
                RoadChallenge.OverdriveStreak   => band.Sum(p => p.SecondsInOverdrive),
                RoadChallenge.OverdriveChain    => band.Sum(p => p.SecondsInOverdrive),
                RoadChallenge.ShareTheSpotlight => (double) band.Count(p => p.StreakFraction >= 0.25) / band.Count,
                _                               => 0,
            };
        }

        /// <summary>
        /// The band's stars on a song: the average of the players' stars, rounded down, at most 5.
        /// </summary>
        public static int BandStars(IReadOnlyList<CareerPlayStats> band) =>
            band.Count == 0 ? 0 : Math.Min(MAX_STAR_SPADES_PER_SONG, (int) Math.Floor(band.Average(p => p.Stars)));

        public static int BonusSpades(RoadChallenge challenge, double[]? customThresholds, IReadOnlyList<CareerPlayStats> band)
        {
            var thresholds = GetThresholds(challenge, customThresholds);
            if (thresholds is null)
            {
                return 0;
            }

            double value = Measure(challenge, band);
            int spades = thresholds.Count(t => value >= t - 1e-9);
            return Math.Min(MAX_BONUS_SPADES_PER_SONG, spades);
        }

        /// <summary>
        /// Spades for one song: one per band star, plus bonus spades from the gig's challenge.
        /// </summary>
        public static int SongSpades(RoadChallenge challenge, double[]? customThresholds, IReadOnlyList<CareerPlayStats> band) =>
            BandStars(band) + BonusSpades(challenge, customThresholds, band);

        public static CareerMedalThresholds GetMedalThresholds(CareerMedalThresholds? custom, int songCount)
        {
            return custom ?? new CareerMedalThresholds
            {
                Bronze = BRONZE_PER_SONG * songCount,
                Silver = SILVER_PER_SONG * songCount,
                Gold = GOLD_PER_SONG * songCount,
            };
        }

        public static CareerMedal Medal(int spades, CareerMedalThresholds thresholds)
        {
            if (spades >= thresholds.Gold) return CareerMedal.Gold;
            if (spades >= thresholds.Silver) return CareerMedal.Silver;
            if (spades >= thresholds.Bronze) return CareerMedal.Bronze;
            return CareerMedal.None;
        }

        public static string DisplayName(RoadChallenge challenge) => challenge switch
        {
            RoadChallenge.OverdriveOverdose => "Overdrive Overdose",
            RoadChallenge.Streakmania       => "Streakmania",
            RoadChallenge.AllForOne         => "All for One",
            RoadChallenge.OverdriveStreak   => "Overdrive Streak",
            RoadChallenge.OverdriveChain    => "Overdrive Chain",
            RoadChallenge.ShareTheSpotlight => "Share the Spotlight",
            _                               => "Stars only",
        };

        /// <summary>
        /// Reads a challenge name the way people write it: "Overdrive Overdose", "overdriveOverdose", "all for one".
        /// </summary>
        public static RoadChallenge? Parse(string text)
        {
            string key = new string(text.Where(char.IsLetter).ToArray());
            foreach (RoadChallenge challenge in Enum.GetValues(typeof(RoadChallenge)))
            {
                if (string.Equals(challenge.ToString(), key, StringComparison.OrdinalIgnoreCase))
                {
                    return challenge;
                }
            }

            return null;
        }
    }
}
