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
    }

    /// <summary>
    /// All saved career progress. Progress is kept separately for each career,
    /// profile and difficulty, like the classic games did.
    /// </summary>
    public class CareerProgress
    {
        [JsonProperty("results")]
        public Dictionary<string, CareerSongResult> Results = new();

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
            string key = MakeKey(careerId, profileId, difficulty, song.Key);
            if (!Results.TryGetValue(key, out var result))
            {
                Results[key] = new CareerSongResult { BestStars = stars, BestScore = score };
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
            return progress;
        }
    }
}
