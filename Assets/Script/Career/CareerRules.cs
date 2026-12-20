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

    public class CareerGigState
    {
        public CareerGig Gig = null!;
        public string Key = string.Empty;
        public bool IsUnlocked;
        public bool IsComplete => Result is not null;
        public CareerSongResult? Result;

        /// <summary>False for a mystery setlist that hasn't been played yet.</summary>
        public bool IsRevealed;

        /// <summary>For a make-your-own or random setlist: the songs to pick from.</summary>
        public List<CareerSongRef> Pool = new();

        public int BestSpades => Result?.BestSpades ?? 0;
        public CareerMedalThresholds MedalThresholds = new();
        public CareerMedal Medal;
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
        public int GigsBeaten;
        public int RequiredGigs;
        public List<CareerGigState> Gigs = new();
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

        /// <summary>Best spades from every gig, on this difficulty.</summary>
        public int TotalSpades;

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
        /// <param name="getGigResult">The player's best result on a gig (by its key), on a difficulty.</param>
        public static CareerState Evaluate(CareerDefinition career, Difficulty difficulty,
            Func<CareerSongRef, Difficulty, CareerSongResult?> getResult, Func<CareerStoreItem, bool>? isBought = null,
            Func<string, Difficulty, CareerSongResult?>? getGigResult = null)
        {
            isBought ??= _ => false;
            getGigResult ??= (_, _) => null;
            var state = EvaluateTiers(career, difficulty, getResult, getGigResult);

            // Cash is shared between difficulties, like the classic games' stores
            int cashEarned = 0;
            if (career.EarnsCash)
            {
                foreach (var cashDifficulty in AllDifficulties)
                {
                    cashEarned += CashEarnedOn(career, cashDifficulty, getResult, getGigResult,
                        cashDifficulty == difficulty ? state : null);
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

            return state;
        }

        /// <summary>
        /// Cash earned on one difficulty: each song's star payout, each gig's stars, and tier bonuses.
        /// Bought store songs pay nothing.
        /// </summary>
        private static int CashEarnedOn(CareerDefinition career, Difficulty difficulty,
            Func<CareerSongRef, Difficulty, CareerSongResult?> getResult,
            Func<string, Difficulty, CareerSongResult?> getGigResult, CareerState? tiers)
        {
            int cash = 0;
            foreach (var song in career.AllSongs())
            {
                cash += career.CashForSong(getResult(song, difficulty)?.BestStars ?? 0, difficulty);
            }

            int perGigStar = career.CashPerStar?.Get(difficulty) ?? 0;
            foreach (var tier in career.Tiers)
            {
                foreach (var gig in tier.Gigs ?? new List<CareerGig>())
                {
                    cash += (getGigResult(CareerGig.MakeKey(tier, gig), difficulty)?.BestStars ?? 0) * perGigStar;
                }
            }

            int tierBonus = career.TierBonus?.Get(difficulty) ?? 0;
            if (tierBonus > 0)
            {
                tiers ??= EvaluateTiers(career, difficulty, getResult, getGigResult);
                cash += tiers.Tiers.Count(t => t.IsComplete) * tierBonus;
            }

            return cash;
        }

        private static CareerState EvaluateTiers(CareerDefinition career, Difficulty difficulty,
            Func<CareerSongRef, Difficulty, CareerSongResult?> getResult,
            Func<string, Difficulty, CareerSongResult?> getGigResult)
        {
            var state = new CareerState { Difficulty = difficulty };

            // Stars from single songs plus stars from finished gigs
            int StarsOn(Difficulty starDifficulty)
            {
                int stars = 0;
                foreach (var song in career.AllSongs())
                {
                    stars += getResult(song, starDifficulty)?.BestStars ?? 0;
                }

                foreach (var tier in career.Tiers)
                {
                    foreach (var gig in tier.Gigs ?? new List<CareerGig>())
                    {
                        stars += getGigResult(CareerGig.MakeKey(tier, gig), starDifficulty)?.BestStars ?? 0;
                    }
                }

                return stars;
            }

            // Count stars, fans and cash first, because they can unlock tiers and store items
            state.TotalStars = StarsOn(difficulty);
            state.Fans = state.TotalStars * (career.FansPerStar?.Get(difficulty) ?? 0);

            bool hasEncores = career.HasEncores(difficulty);
            bool previousTierComplete = true;
            // Songs unlocked so far, for make-your-own setlists
            var unlockedSongs = new List<CareerSongRef>();
            for (int i = 0; i < career.Tiers.Count; i++)
            {
                var tier = career.Tiers[i];
                var tierState = new CareerTierState
                {
                    Tier = tier,
                    Index = i,
                    RequiredSongs = tier.RequiredSongs(difficulty),
                    RequiredGigs = tier.RequiredGigs(difficulty),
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

                if (tierState.IsUnlocked)
                {
                    AddUnlocked(unlockedSongs, tier.Songs);
                }

                foreach (var gig in tier.Gigs ?? new List<CareerGig>())
                {
                    string key = CareerGig.MakeKey(tier, gig);
                    var result = getGigResult(key, difficulty);
                    var gigState = new CareerGigState
                    {
                        Gig = gig,
                        Key = key,
                        Result = result,
                        IsUnlocked = tierState.IsUnlocked &&
                            state.TotalStars >= gig.StarsToUnlock && state.Fans >= gig.FansToUnlock,
                        IsRevealed = !gig.Mystery || result is not null,
                    };

                    if (gigState.IsUnlocked && gig.Choose <= 0 && gig.Random <= 0)
                    {
                        AddUnlocked(unlockedSongs, gig.Songs);
                    }

                    if (gig.Choose > 0 || gig.Random > 0)
                    {
                        gigState.Pool = gig.Songs.Count > 0 ? gig.Songs.ToList() : unlockedSongs.ToList();
                    }

                    gigState.MedalThresholds = CareerSpades.GetMedalThresholds(gig.Medals, Math.Max(1, gig.SetlistLength));
                    gigState.Medal = result is null ? CareerMedal.None : CareerSpades.Medal(result.BestSpades, gigState.MedalThresholds);
                    state.TotalSpades += gigState.BestSpades;

                    if (gigState.IsComplete)
                    {
                        tierState.GigsBeaten++;
                    }

                    tierState.Gigs.Add(gigState);
                }

                bool enoughSongsBeaten = tierState.SongsBeaten >= tierState.RequiredSongs &&
                    tierState.GigsBeaten >= tierState.RequiredGigs;
                if (tier.Encore is not null && hasEncores)
                {
                    var encoreState = CreateSongState(career, tier.Encore, true, getResult(tier.Encore, difficulty));
                    encoreState.IsAvailable = tierState.IsUnlocked && enoughSongsBeaten;
                    tierState.Songs.Add(encoreState);
                    if (encoreState.IsAvailable)
                    {
                        AddUnlocked(unlockedSongs, new[] { tier.Encore });
                    }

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

        private static void AddUnlocked(List<CareerSongRef> unlocked, IEnumerable<CareerSongRef> songs)
        {
            foreach (var song in songs)
            {
                if (!unlocked.Any(s => s.Key == song.Key))
                {
                    unlocked.Add(song);
                }
            }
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
