#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace YARG.Career
{
    public class CareerSongState
    {
        public CareerSongRef Song = null!;
        public bool IsEncore;
        public bool IsAvailable;
        public bool IsBeaten;
        public CareerSongResult? Result;
    }

    public class CareerTierState
    {
        public CareerTier Tier = null!;
        public int Index;
        public bool IsUnlocked;
        public bool IsComplete;
        public int SongsBeaten;
        public List<CareerSongState> Songs = new();
    }

    public class CareerState
    {
        public List<CareerTierState> Tiers = new();
        public int TotalStars;
        public bool IsComplete => Tiers.Count > 0 && Tiers.All(t => t.IsComplete);
    }

    /// <summary>
    /// Works out which tiers and songs are open, from a career and a player's results.
    /// </summary>
    public static class CareerRules
    {
        public static CareerState Evaluate(CareerDefinition career, Func<CareerSongRef, CareerSongResult?> getResult)
        {
            var state = new CareerState();

            // Count stars first, because Rock Band style careers unlock tiers by stars
            foreach (var song in career.AllSongs())
            {
                state.TotalStars += getResult(song)?.BestStars ?? 0;
            }

            bool previousTierComplete = true;
            for (int i = 0; i < career.Tiers.Count; i++)
            {
                var tier = career.Tiers[i];
                var tierState = new CareerTierState
                {
                    Tier = tier,
                    Index = i,
                    IsUnlocked = career.UnlockStyle switch
                    {
                        CareerUnlockStyle.Stars => state.TotalStars >= tier.StarsToUnlock,
                        _                       => previousTierComplete,
                    },
                };

                foreach (var song in tier.Songs)
                {
                    var songState = CreateSongState(career, song, false, getResult);
                    songState.IsAvailable = tierState.IsUnlocked;
                    if (songState.IsBeaten)
                    {
                        tierState.SongsBeaten++;
                    }

                    tierState.Songs.Add(songState);
                }

                bool enoughSongsBeaten = tierState.SongsBeaten >= tier.RequiredSongs;
                if (tier.Encore is not null)
                {
                    var encoreState = CreateSongState(career, tier.Encore, true, getResult);
                    encoreState.IsAvailable = tierState.IsUnlocked && enoughSongsBeaten;
                    tierState.Songs.Add(encoreState);

                    tierState.IsComplete = tierState.IsUnlocked && encoreState.IsBeaten;
                }
                else
                {
                    tierState.IsComplete = tierState.IsUnlocked && enoughSongsBeaten;
                }

                previousTierComplete = tierState.IsComplete;
                state.Tiers.Add(tierState);
            }

            return state;
        }

        private static CareerSongState CreateSongState(CareerDefinition career, CareerSongRef song, bool isEncore,
            Func<CareerSongRef, CareerSongResult?> getResult)
        {
            var result = getResult(song);
            return new CareerSongState
            {
                Song = song,
                IsEncore = isEncore,
                Result = result,
                IsBeaten = result is not null && result.BestStars >= career.MinimumStarsToBeat,
            };
        }
    }
}
