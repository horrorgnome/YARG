#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using YARG.Core;
using YARG.Core.Song;

namespace YARG.Career
{
    /// <summary>
    /// How tiers in a career are unlocked.
    /// </summary>
    public enum CareerUnlockStyle
    {
        /// <summary>
        /// Guitar Hero style: finish a tier (beat its encore, or enough of its songs)
        /// to open the next one.
        /// </summary>
        Tiers,

        /// <summary>
        /// Rock Band style: a tier opens once you've earned enough stars across the career.
        /// </summary>
        Stars,
    }

    /// <summary>
    /// One song in a career setlist. Matched against the player's own library,
    /// by <see cref="Hash"/> if given, otherwise by name and artist.
    /// </summary>
    public class CareerSongRef
    {
        [JsonProperty("name")]
        public string Name = string.Empty;

        [JsonProperty("artist")]
        public string Artist = string.Empty;

        /// <summary>
        /// Optional: the song's checksum, for when name and artist aren't unique.
        /// </summary>
        [JsonProperty("hash", NullValueHandling = NullValueHandling.Ignore)]
        public string? Hash;

        /// <summary>
        /// A stable key used to store progress for this song.
        /// </summary>
        /// <summary>
        /// A price written next to the song in a .txt career's bonus list, if any.
        /// </summary>
        [JsonIgnore]
        public int? ListedPrice;

        [JsonIgnore]
        public string Key => !string.IsNullOrWhiteSpace(Hash)
            ? "hash:" + Hash!.Trim().ToLowerInvariant()
            : "song:" + Normalize(new SortString(Artist).SearchStr) + "|" + Normalize(new SortString(Name).SearchStr);

        public bool Matches(SongEntry song)
        {
            if (!string.IsNullOrWhiteSpace(Hash))
            {
                return string.Equals(song.Hash.ToString(), Hash!.Trim(), StringComparison.OrdinalIgnoreCase);
            }

            return Matches(song.Name, song.Artist);
        }

        public bool Matches(SortString name, SortString artist)
        {
            return MatchesName(name) && Normalize(artist.SearchStr) == Normalize(new SortString(Artist).SearchStr);
        }

        /// <summary>
        /// Compares only the song name, used as a fallback when the artist is spelled differently.
        /// </summary>
        public bool MatchesName(SortString name)
        {
            return Normalize(name.SearchStr) == Normalize(new SortString(Name).SearchStr);
        }

        /// <summary>
        /// Lower case, letters and digits only, without a leading "the", so that
        /// "The Band", "band" and "Band!" all match.
        /// </summary>
        public static string Normalize(string text)
        {
            string lower = text.Trim().ToLowerInvariant();
            if (lower.StartsWith("the "))
            {
                lower = lower.Substring(4);
            }

            var builder = new System.Text.StringBuilder(lower.Length);
            foreach (char c in lower)
            {
                if (char.IsLetterOrDigit(c))
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }

        public override string ToString() => $"{Artist} - {Name}";
    }

    public class CareerTier
    {
        [JsonProperty("name")]
        public string Name = string.Empty;

        /// <summary>
        /// Optional: shown next to the tier name.
        /// </summary>
        [JsonProperty("venue", NullValueHandling = NullValueHandling.Ignore)]
        public string? Venue;

        [JsonProperty("songs")]
        public List<CareerSongRef> Songs = new();

        /// <summary>
        /// Optional: a song that only becomes available after <see cref="SongsToBeat"/> songs
        /// in this tier are beaten. Beating it completes the tier.
        /// </summary>
        [JsonProperty("encore", NullValueHandling = NullValueHandling.Ignore)]
        public CareerSongRef? Encore;

        /// <summary>
        /// How many of <see cref="Songs"/> must be beaten to open the encore
        /// (or to complete the tier if there is no encore). Defaults to all of them.
        /// Can differ per difficulty, like the classic games.
        /// </summary>
        [JsonProperty("songsToBeat", NullValueHandling = NullValueHandling.Ignore)]
        public DifficultyValue? SongsToBeat;

        /// <summary>
        /// Only used with <see cref="CareerUnlockStyle.Stars"/>: total career stars
        /// needed to open this tier.
        /// </summary>
        [JsonProperty("starsToUnlock")]
        public int StarsToUnlock;

        /// <summary>
        /// Only used with <see cref="CareerUnlockStyle.Stars"/>: fans needed to open this tier.
        /// </summary>
        [JsonProperty("fansToUnlock")]
        public int FansToUnlock;

        /// <summary>
        /// Optional: Rock Band style gigs. Each gig is a setlist played back-to-back.
        /// </summary>
        [JsonProperty("gigs", NullValueHandling = NullValueHandling.Ignore)]
        public List<CareerGig>? Gigs;

        /// <summary>
        /// How many of <see cref="Gigs"/> must be finished to complete the tier. Defaults to all of them.
        /// </summary>
        [JsonProperty("gigsToBeat", NullValueHandling = NullValueHandling.Ignore)]
        public DifficultyValue? GigsToBeat;

        public int RequiredSongs(Difficulty difficulty) =>
            Math.Clamp(SongsToBeat?.Get(difficulty) ?? Songs.Count, 0, Songs.Count);

        public int RequiredGigs(Difficulty difficulty)
        {
            int count = Gigs?.Count ?? 0;
            return Math.Clamp(GigsToBeat?.Get(difficulty) ?? count, 0, count);
        }
    }

    /// <summary>
    /// A Rock Band style gig: a setlist played back-to-back as one show.
    /// Its stars are the total stars of every song in the setlist.
    /// </summary>
    public class CareerGig
    {
        [JsonProperty("name")]
        public string Name = string.Empty;

        [JsonProperty("venue", NullValueHandling = NullValueHandling.Ignore)]
        public string? Venue;

        /// <summary>
        /// The setlist, in order. For a <see cref="Choose"/> gig, the songs to choose from
        /// (leave empty to choose from every song unlocked so far).
        /// </summary>
        [JsonProperty("songs")]
        public List<CareerSongRef> Songs = new();

        /// <summary>
        /// Mystery setlist: the songs stay hidden until the gig has been played once.
        /// </summary>
        [JsonProperty("mystery")]
        public bool Mystery;

        /// <summary>
        /// Make-your-own setlist: if above 0, the player picks this many songs.
        /// </summary>
        [JsonProperty("choose")]
        public int Choose;

        /// <summary>
        /// Random setlist: if above 0, this many songs are picked at random from
        /// <see cref="Songs"/> (or every song unlocked so far) when the gig starts.
        /// </summary>
        [JsonProperty("random")]
        public int Random;

        /// <summary>
        /// Rock Band 3 style road challenge goal, which earns bonus spades on every song.
        /// </summary>
        [JsonProperty("challenge")]
        public RoadChallenge Challenge;

        /// <summary>
        /// Optional: the goals for 1 to 5 bonus spades on each song, replacing the defaults.
        /// </summary>
        [JsonProperty("bonusSpades", NullValueHandling = NullValueHandling.Ignore)]
        public double[]? BonusSpades;

        /// <summary>
        /// Optional: spades needed for bronze, silver and gold. Defaults to 4, 6 and 8 per song.
        /// </summary>
        [JsonProperty("medals", NullValueHandling = NullValueHandling.Ignore)]
        public CareerMedalThresholds? Medals;

        /// <summary>How many songs this gig plays.</summary>
        public int SetlistLength => Choose > 0 ? Choose : Random > 0 ? Random : Songs.Count;

        /// <summary>
        /// Total career stars needed to open this gig.
        /// </summary>
        [JsonProperty("starsToUnlock")]
        public int StarsToUnlock;

        /// <summary>
        /// Fans needed to open this gig.
        /// </summary>
        [JsonProperty("fansToUnlock")]
        public int FansToUnlock;

        /// <summary>
        /// Used to save progress. Based on the tier and gig names, so reordering the file keeps progress.
        /// </summary>
        public static string MakeKey(CareerTier tier, CareerGig gig) =>
            $"gig:{CareerSongRef.Normalize(tier.Name)}/{CareerSongRef.Normalize(gig.Name)}";

        public override string ToString() => Name;
    }

    /// <summary>
    /// A bonus song bought with career cash, like the classic games' stores.
    /// </summary>
    public class CareerStoreItem : CareerSongRef
    {
        [JsonProperty("price")]
        public int Price;
    }

    /// <summary>
    /// A career, loaded from a .json file the player writes and keeps on their own computer.
    /// </summary>
    public class CareerDefinition
    {
        /// <summary>
        /// Set from the file name when loading. Used to store progress.
        /// </summary>
        [JsonIgnore]
        public string Id = string.Empty;

        [JsonProperty("name")]
        public string Name = string.Empty;

        [JsonProperty("description", NullValueHandling = NullValueHandling.Ignore)]
        public string? Description;

        /// <summary>
        /// Optional: the name of the engine preset to use for guitar and bass
        /// while playing this career, such as "GH2".
        /// </summary>
        [JsonProperty("enginePreset", NullValueHandling = NullValueHandling.Ignore)]
        public string? EnginePreset;

        [JsonProperty("unlockStyle")]
        public CareerUnlockStyle UnlockStyle = CareerUnlockStyle.Tiers;

        /// <summary>
        /// Stars needed on a song for it to count as beaten. 0 means just finishing it.
        /// </summary>
        [JsonProperty("minimumStarsToBeat")]
        public int MinimumStarsToBeat;

        [JsonProperty("tiers")]
        public List<CareerTier> Tiers = new();

        /// <summary>
        /// Optional: difficulties with no encores, such as Easy in Guitar Hero II.
        /// On these, a tier is finished once enough of its songs are beaten.
        /// </summary>
        [JsonProperty("noEncoresOn", NullValueHandling = NullValueHandling.Ignore)]
        public List<Difficulty>? NoEncoresOn;

        /// <summary>
        /// Optional: cash earned for each star, the first time each star on a song is earned.
        /// Can differ per difficulty.
        /// </summary>
        [JsonProperty("cashPerStar", NullValueHandling = NullValueHandling.Ignore)]
        public DifficultyValue? CashPerStar;

        /// <summary>
        /// Optional, Guitar Hero style: cash for a song's star rating, such as 3 stars = 100, 4 = 350, 5 = 750.
        /// Only a song's best rating pays, so improving from 3 to 4 stars pays the difference.
        /// Can differ per difficulty. Used instead of <see cref="CashPerStar"/> for single songs.
        /// </summary>
        [JsonProperty("cashForStars", NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<int, DifficultyValue>? CashForStars;

        /// <summary>
        /// Optional: cash for finishing a tier, paid once per difficulty.
        /// </summary>
        [JsonProperty("tierBonus", NullValueHandling = NullValueHandling.Ignore)]
        public DifficultyValue? TierBonus;

        public bool EarnsCash => CashPerStar is not null || CashForStars is { Count: > 0 } || TierBonus is not null;

        /// <summary>
        /// Cash a single song pays for its best star rating on a difficulty.
        /// </summary>
        public int CashForSong(int stars, Difficulty difficulty)
        {
            if (CashForStars is { Count: > 0 })
            {
                // The highest rating at or below the song's stars
                int best = 0;
                int bestStars = -1;
                foreach (var pair in CashForStars)
                {
                    if (pair.Key <= stars && pair.Key > bestStars)
                    {
                        bestStars = pair.Key;
                        best = pair.Value?.Get(difficulty) ?? 0;
                    }
                }

                return best;
            }

            return stars * (CashPerStar?.Get(difficulty) ?? 0);
        }

        /// <summary>
        /// Optional: fans earned for each star, used by Rock Band style careers.
        /// </summary>
        [JsonProperty("fansPerStar", NullValueHandling = NullValueHandling.Ignore)]
        public DifficultyValue? FansPerStar;

        /// <summary>
        /// Optional: bonus songs that can be bought with cash.
        /// </summary>
        [JsonProperty("store", NullValueHandling = NullValueHandling.Ignore)]
        public List<CareerStoreItem>? Store;

        /// <summary>
        /// Rock Band 3 style: gigs earn spades and medals. Turned on automatically when any gig has a challenge.
        /// </summary>
        [JsonProperty("spades")]
        public bool Spades;

        public bool UsesSpades => Spades || Tiers.Any(t => t.Gigs?.Any(g => g.Challenge != RoadChallenge.None) == true);

        public bool HasEncores(Difficulty difficulty) => NoEncoresOn is null || !NoEncoresOn.Contains(difficulty);

        public IEnumerable<CareerSongRef> AllSongs()
        {
            foreach (var tier in Tiers)
            {
                foreach (var song in tier.Songs)
                {
                    yield return song;
                }

                if (tier.Encore is not null)
                {
                    yield return tier.Encore;
                }
            }
        }

        public static CareerDefinition FromJson(string id, string json)
        {
            var settings = new JsonSerializerSettings
            {
                Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() },
                MissingMemberHandling = MissingMemberHandling.Ignore,
            };

            var career = JsonConvert.DeserializeObject<CareerDefinition>(json, settings)
                ?? throw new FormatException("The career file is empty.");
            career.Id = id;

            if (string.IsNullOrWhiteSpace(career.Name))
            {
                career.Name = id;
            }

            career.Tiers ??= new List<CareerTier>();
            career.Store ??= new List<CareerStoreItem>();
            foreach (var tier in career.Tiers)
            {
                tier.Songs ??= new List<CareerSongRef>();
                if (tier.Gigs is not null)
                {
                    tier.Gigs.RemoveAll(g => g is null);
                    foreach (var gig in tier.Gigs)
                    {
                        gig.Songs ??= new List<CareerSongRef>();
                    }
                }
            }

            return career;
        }
    }
}
