#nullable enable

using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using YARG.Core;

namespace YARG.Career
{
    /// <summary>
    /// A player's best result on one career song.
    /// </summary>
    public class CareerSongResult
    {
        [JsonProperty("stars")]
        public int BestStars;

        [JsonProperty("score")]
        public int BestScore;

        /// <summary>Gigs only: best spades.</summary>
        [JsonProperty("spades", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int BestSpades;
    }

    /// <summary>
    /// All saved career progress. Progress is kept separately for each career,
    /// profile and difficulty, like the classic games did.
    /// </summary>
    public class CareerProgress
    {
        [JsonProperty("results")]
        public Dictionary<string, CareerSongResult> Results = new();

        /// <summary>
        /// Store items bought, per career and profile. Shared between difficulties.
        /// </summary>
        [JsonProperty("purchases")]
        public Dictionary<string, List<string>> Purchases = new();

        /// <summary>
        /// Best result of each finished gig. Stars are the gig's total stars.
        /// </summary>
        [JsonProperty("gigs")]
        public Dictionary<string, CareerSongResult> Gigs = new();

        public CareerSongResult? GetGigResult(string careerId, Guid profileId, Difficulty difficulty, string gigKey)
        {
            return Gigs.TryGetValue(MakeKey(careerId, profileId, difficulty, gigKey), out var result) ? result : null;
        }

        /// <summary>
        /// Records a finished gig, keeping the best total stars and score.
        /// </summary>
        public bool RecordGig(string careerId, Guid profileId, Difficulty difficulty, string gigKey, int stars, int score,
            int spades = 0)
        {
            string key = MakeKey(careerId, profileId, difficulty, gigKey);
            bool improved = RecordInto(Gigs, key, stars, score);
            if (spades > Gigs[key].BestSpades)
            {
                Gigs[key].BestSpades = spades;
                improved = true;
            }

            return improved;
        }

        public static string MakeProfileKey(string careerId, Guid profileId) => $"{careerId}|{profileId:N}";

        public bool IsBought(string careerId, Guid profileId, CareerStoreItem item)
        {
            return Purchases.TryGetValue(MakeProfileKey(careerId, profileId), out var bought) && bought.Contains(item.Key);
        }

        public void MarkBought(string careerId, Guid profileId, CareerStoreItem item)
        {
            string key = MakeProfileKey(careerId, profileId);
            if (!Purchases.TryGetValue(key, out var bought))
            {
                Purchases[key] = bought = new List<string>();
            }

            if (!bought.Contains(item.Key))
            {
                bought.Add(item.Key);
            }
        }

        public static string MakeKey(string careerId, Guid profileId, Difficulty difficulty, string songKey)
        {
            return $"{careerId}|{profileId:N}|{difficulty}|{songKey}";
        }

        public CareerSongResult? GetResult(string careerId, Guid profileId, Difficulty difficulty, CareerSongRef song)
        {
            return Results.TryGetValue(MakeKey(careerId, profileId, difficulty, song.Key), out var result)
                ? result
                : null;
        }

        /// <summary>
        /// Records a finished song, keeping the best stars and best score.
        /// </summary>
        /// <returns>True if anything improved.</returns>
        public bool Record(string careerId, Guid profileId, Difficulty difficulty, CareerSongRef song, int stars,
            int score)
        {
            return RecordInto(Results, MakeKey(careerId, profileId, difficulty, song.Key), stars, score);
        }

        private static bool RecordInto(Dictionary<string, CareerSongResult> results, string key, int stars, int score)
        {
            if (!results.TryGetValue(key, out var result))
            {
                results[key] = new CareerSongResult { BestStars = stars, BestScore = score };
                return true;
            }

            bool improved = false;
            if (stars > result.BestStars)
            {
                result.BestStars = stars;
                improved = true;
            }

            if (score > result.BestScore)
            {
                result.BestScore = score;
                improved = true;
            }

            return improved;
        }

        public string ToJson() => JsonConvert.SerializeObject(this, Formatting.Indented);

        public static CareerProgress FromJson(string json)
        {
            var progress = JsonConvert.DeserializeObject<CareerProgress>(json) ?? new CareerProgress();
            progress.Results ??= new Dictionary<string, CareerSongResult>();
            progress.Purchases ??= new Dictionary<string, List<string>>();
            progress.Gigs ??= new Dictionary<string, CareerSongResult>();
            return progress;
        }
    }
}
