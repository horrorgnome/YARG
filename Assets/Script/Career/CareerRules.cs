#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using YARG.Core;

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
        public int RequiredSongs;
        public List<CareerSongState> Songs = new();
    }

    public class CareerStoreItemState
    {
        public CareerStoreItem Item = null!;
        public bool IsBought;
        public bool CanAfford;
        public CareerSongResult? Result;
    }

    public class CareerState
    {
        public Difficulty Difficulty;
        public List<CareerTierState> Tiers = new();
        public List<CareerStoreItemState> Store = new();

        /// <summary>Stars earned on this difficulty.</summary>
        public int TotalStars;

        /// <summary>Fans earned on this difficulty.</summary>
        public int Fans;

        /// <summary>Cash earned on every difficulty, minus what was spent in the store.</summary>
        public int Cash;

        public bool IsComplete => Tiers.Count > 0 && Tiers.All(t => t.IsComplete);
    }

    /// <summary>
    /// Works out which tiers and songs are open, from a career and a player's results.
    /// </summary>
    public static class CareerRules
    {
        private static readonly Difficulty[] AllDifficulties = (Difficulty[]) Enum.GetValues(typeof(Difficulty));

        /// <param name="getResult">The player's best result on a song, on a difficulty.</param>
        /// <param name="isBought">Whether a store item has been bought.</param>
        public static CareerState Evaluate(CareerDefinition career, Difficulty difficulty,
            Func<CareerSongRef, Difficulty, CareerSongResult?> getResult, Func<CareerStoreItem, bool>? isBought = null)
        {
            isBought ??= _ => false;
            var state = new CareerState { Difficulty = difficulty };

            // Count stars, fans and cash first, because they can unlock tiers and store items
            int cashEarned = 0;
            foreach (var song in career.AllSongs())
            {
                int stars = getResult(song, difficulty)?.BestStars ?? 0;
                state.TotalStars += stars;
                state.Fans += stars * (career.FansPerStar?.Get(difficulty) ?? 0);

                // Cash is shared between difficulties, like the classic games' stores
                if (career.CashPerStar is not null)
                {
                    foreach (var cashDifficulty in AllDifficulties)
                    {
                        int cashStars = getResult(song, cashDifficulty)?.BestStars ?? 0;
                        cashEarned += cashStars * (career.CashPerStar.Get(cashDifficulty) ?? 0);
                    }
                }
            }

            int cashSpent = 0;
            foreach (var item in career.Store ?? new List<CareerStoreItem>())
            {
                if (isBought(item))
                {
                    cashSpent += item.Price;
                }
            }

            state.Cash = cashEarned - cashSpent;

            foreach (var item in career.Store ?? new List<CareerStoreItem>())
            {
                bool bought = isBought(item);
                state.Store.Add(new CareerStoreItemState
                {
                    Item = item,
                    IsBought = bought,
                    CanAfford = !bought && state.Cash >= item.Price,
                    Result = bought ? getResult(item, difficulty) : null,
                });
            }

            bool hasEncores = career.HasEncores(difficulty);
            bool previousTierComplete = true;
            for (int i = 0; i < career.Tiers.Count; i++)
            {
                var tier = career.Tiers[i];
                var tierState = new CareerTierState
                {
                    Tier = tier,
                    Index = i,
                    RequiredSongs = tier.RequiredSongs(difficulty),
                    IsUnlocked = career.UnlockStyle switch
                    {
                        CareerUnlockStyle.Stars => state.TotalStars >= tier.StarsToUnlock && state.Fans >= tier.FansToUnlock,
                        _                       => previousTierComplete,
                    },
                };

                foreach (var song in tier.Songs)
                {
                    var songState = CreateSongState(career, song, false, getResult(song, difficulty));
                    songState.IsAvailable = tierState.IsUnlocked;
                    if (songState.IsBeaten)
                    {
                        tierState.SongsBeaten++;
                    }

                    tierState.Songs.Add(songState);
                }

                bool enoughSongsBeaten = tierState.SongsBeaten >= tierState.RequiredSongs;
                if (tier.Encore is not null && hasEncores)
                {
                    var encoreState = CreateSongState(career, tier.Encore, true, getResult(tier.Encore, difficulty));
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
            CareerSongResult? result)
        {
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
