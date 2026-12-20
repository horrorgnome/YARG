#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace YARG.Career
{
    /// <summary>
    /// Reads a career from a plain .txt file the player fills in, so they don't have to write JSON.
    /// </summary>
    /// <remarks>
    /// Two layouts are understood:
    /// <list type="bullet">
    /// <item>A table pasted from a web page or spreadsheet (columns split by tabs), with a header row
    /// that has a song title column, an artist column and a tier column. Tiers are ordered by the
    /// number at the start of their name ("5. Return of the Shred"), else by first appearance.
    /// Rows with no tier ("—") become store songs.</item>
    /// <item>A simple list: a line on its own is a tier name, and "Song - Artist" lines under it are
    /// its songs, in order. "Encore: Song - Artist" marks the tier's encore.</item>
    /// </list>
    /// Lines starting with "preset:", "column:", "songsToBeat:" or "unlock:" change settings.
    /// Lines starting with "//" are ignored.
    /// </remarks>
    public static class CareerTextImporter
    {
        private const string BONUS = "\u0000bonus";

        // Best guesses, not the original games' amounts: about 4 songs at 5 stars buys one bonus song.
        // Change them with "cash:" and "price:" lines.
        private const int DEFAULT_CASH_PER_STAR = 50;
        private const int DEFAULT_PRICE = 1000;

        // Guitar Hero paid by a song's star rating, and only the best rating counts. These amounts come
        // from a player's report on the first Guitar Hero ($100 / $350 / $750 for 3 / 4 / 5 stars) and
        // aren't confirmed for any game. Change them with a line like "cash: 100/350/750".
        private static readonly int[] GUITAR_HERO_STAR_CASH = { 100, 350, 750 };

        // A price after a song: "Song - Artist - $2,000" or "Song - Artist ($2000)"
        private static readonly Regex TrailingPrice = new(@"\s*(?:[-–—:]\s*|\(\s*)\$\s*([\d,]+)\s*\)?\s*$", RegexOptions.Compiled);
        private static readonly Regex LeadingNumber = new(@"^\s*(\d+)", RegexOptions.Compiled);
        private static readonly Regex Footnotes = new(@"(\[[^\]]*\]|\^[a-z0-9]+|[†‡*§¶#]+)", RegexOptions.Compiled);

        public static CareerDefinition Parse(string id, string text)
        {
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var content = new List<string>();

            foreach (var raw in lines)
            {
                string line = raw.TrimEnd();
                if (line.Trim().Length == 0 || line.TrimStart().StartsWith("//"))
                {
                    continue;
                }

                var setting = Regex.Match(line, @"^\s*(preset|enginePreset|column|songsToBeat|gigsToBeat|unlock|spades|cashPerStar|cash|price|tierBonus)\s*:\s*(.*)$", RegexOptions.IgnoreCase);
                if (setting.Success)
                {
                    settings[NormalizeSettingName(setting.Groups[1].Value)] = setting.Groups[2].Value.Trim();
                    continue;
                }

                content.Add(line);
            }

            bool isTable = content.Any(l => l.Contains('\t'));
            var tiers = isTable
                ? ParseTable(content, settings.TryGetValue("column", out var column) ? column : null)
                : ParseList(content);

            string? preset = settings.TryGetValue("preset", out var p) && p.Length > 0
                ? p
                : CareerGenerator.GuessEnginePreset(id, Array.Empty<GeneratorSong>());

            bool rockBand = preset is not null && preset.StartsWith("RB", StringComparison.OrdinalIgnoreCase);
            bool guitarHeroWithEncores = preset is "GH2" or "GH3";

            var career = new CareerDefinition
            {
                Id = id,
                Name = id,
                Description = "Made from a setlist text file.",
                EnginePreset = preset,
                UnlockStyle = settings.TryGetValue("unlock", out var unlock) && unlock.Equals("stars", StringComparison.OrdinalIgnoreCase)
                    ? CareerUnlockStyle.Stars
                    : CareerUnlockStyle.Tiers,
                NoEncoresOn = guitarHeroWithEncores ? new List<YARG.Core.Difficulty> { YARG.Core.Difficulty.Easy } : null,
                FansPerStar = rockBand ? DifficultyValue.Of(100) : null,
                Store = new List<CareerStoreItem>(),
            };

            int? songsToBeat = settings.TryGetValue("songsToBeat", out var stb) && int.TryParse(stb, out int n) ? n : null;
            int? gigsToBeat = settings.TryGetValue("gigsToBeat", out var gtb) && int.TryParse(gtb, out int g) ? g : null;
            career.Spades = settings.TryGetValue("spades", out var spades) && IsYes(spades);

            // Money for the store
            string? cashText = settings.TryGetValue("cashPerStar", out var cps) || settings.TryGetValue("cash", out cps) ? cps : null;
            var starCash = cashText is null ? null : ParseStarCash(cashText);
            int? cashPerStar = starCash is null && cashText is not null &&
                int.TryParse(Regex.Replace(cashText, @"[^\d]", string.Empty), out int cashValue) ? cashValue : null;
            int? tierBonus = settings.TryGetValue("tierBonus", out var bonusText) &&
                int.TryParse(Regex.Replace(bonusText, @"[^\d]", string.Empty), out int bonusValue) ? bonusValue : null;
            int? price = settings.TryGetValue("price", out var priceText) &&
                int.TryParse(Regex.Replace(priceText, @"[^\d]", string.Empty), out int priceValue) ? priceValue : null;

            foreach (var tier in tiers)
            {
                if (tier.Name == BONUS)
                {
                    career.Store = tier.Songs
                        .Select(s => new CareerStoreItem { Name = s.Name, Artist = s.Artist, Hash = s.Hash, Price = s.ListedPrice ?? price ?? DEFAULT_PRICE })
                        .ToList();
                    continue;
                }

                if (songsToBeat is not null)
                {
                    tier.SongsToBeat = DifficultyValue.Of(songsToBeat.Value);
                }

                if (gigsToBeat is not null && tier.Gigs is { Count: > 0 })
                {
                    tier.GigsToBeat = DifficultyValue.Of(gigsToBeat.Value);
                }

                career.Tiers.Add(tier);
            }

            // Turn on cash whenever there's something to buy, unless the file says otherwise
            if (career.Store.Count > 0 || cashText is not null || tierBonus is not null)
            {
                bool guitarHero = preset is "GH1" or "GH2" or "GH3";
                if (starCash is not null || (cashPerStar is null && guitarHero))
                {
                    starCash ??= new Dictionary<int, int>
                    {
                        [3] = GUITAR_HERO_STAR_CASH[0],
                        [4] = GUITAR_HERO_STAR_CASH[1],
                        [5] = GUITAR_HERO_STAR_CASH[2],
                    };
                    career.CashForStars = starCash.ToDictionary(pair => pair.Key, pair => DifficultyValue.Of(pair.Value));
                }
                else
                {
                    // Guitar Hero games paid nothing on Easy, so neither does this default
                    career.CashPerStar = new DifficultyValue
                    {
                        PerDifficulty = new Dictionary<YARG.Core.Difficulty, int> { [YARG.Core.Difficulty.Easy] = 0 },
                        Default = cashPerStar ?? DEFAULT_CASH_PER_STAR,
                    };
                }

                if (tierBonus is not null)
                {
                    career.TierBonus = DifficultyValue.Of(tierBonus.Value);
                }
            }

            return career;
        }

        private static string NormalizeSettingName(string name) =>
            name.Equals("enginePreset", StringComparison.OrdinalIgnoreCase) ? "preset" : name;

        private static List<CareerTier> ParseList(List<string> lines)
        {
            var tiers = new List<CareerTier>();
            CareerTier? current = null;
            CareerGig? currentGig = null;

            void AddSong(string text, bool isEncore)
            {
                foreach (var song in ParseSongs(text))
                {
                    if (current is null)
                    {
                        current = new CareerTier { Name = "Tier 1" };
                        tiers.Add(current);
                    }

                    if (isEncore && current.Name != BONUS)
                    {
                        current.Encore = song;
                    }
                    else if (currentGig is not null)
                    {
                        currentGig.Songs.Add(song);
                    }
                    else
                    {
                        current.Songs.Add(song);
                    }
                }
            }

            foreach (var line in lines)
            {
                string trimmed = line.Trim().TrimStart('-', '*', '•').Trim();

                // "Gig: Name" starts a Rock Band style gig in the current tier
                var gigLine = Regex.Match(trimmed, @"^gig\s*:\s*(.+)$", RegexOptions.IgnoreCase);
                if (gigLine.Success)
                {
                    if (current is null)
                    {
                        current = new CareerTier { Name = "Tier 1" };
                        tiers.Add(current);
                    }

                    currentGig = new CareerGig { Name = TrimEndPunctuation(gigLine.Groups[1].Value) };
                    (current.Gigs ??= new List<CareerGig>()).Add(currentGig);
                    continue;
                }

                // Gig settings: "Challenge: Overdrive Overdose", "Choose: 3", "Random: 2", "Mystery: yes", "Medals: 20/30/40"
                var gigSetting = Regex.Match(trimmed, @"^(challenge|choose|random|mystery|medals)\s*:\s*(.*)$", RegexOptions.IgnoreCase);
                if (gigSetting.Success)
                {
                    if (currentGig is not null)
                    {
                        ApplyGigSetting(currentGig, gigSetting.Groups[1].Value.ToLowerInvariant(), gigSetting.Groups[2].Value.Trim());
                    }

                    continue;
                }

                // "Venue: The Rock Club" under a tier heading (or under a gig)
                var venue = Regex.Match(trimmed, @"^venue\s*:\s*(.+)$", RegexOptions.IgnoreCase);
                if (venue.Success)
                {
                    string venueName = TrimEndPunctuation(venue.Groups[1].Value);
                    if (currentGig is not null)
                    {
                        currentGig.Venue = venueName;
                    }
                    else if (current is not null)
                    {
                        current.Venue = venueName;
                    }

                    continue;
                }

                // "Co-op Encore: ..." is for co-op careers, which aren't in single-player careers
                if (Regex.IsMatch(trimmed, @"^co-?op\s+encore\s*:", RegexOptions.IgnoreCase))
                {
                    continue;
                }

                // "Encore: Song - Artist", "Guitar duel: Song - Artist", "Final Battle Vs Lou: Song - Artist"
                string unlabelled = StripEncore(trimmed, out bool labelIsEncore);
                if (unlabelled != trimmed && ParseSongs(TrimEndPunctuation(unlabelled)).Count > 0)
                {
                    AddSong(TrimEndPunctuation(unlabelled), labelIsEncore);
                    continue;
                }

                // "Tier name: Song - Artist; Song - Artist; encore: Song - Artist."
                var inline = Regex.Match(trimmed, @"^([^:“""]+?)\s*:\s*(.+)$");
                if (inline.Success)
                {
                    var parts = Regex.Split(inline.Groups[2].Value, @";|\.\s+(?=encore\s*:)", RegexOptions.IgnoreCase)
                        .Select(TrimEndPunctuation).ToList();
                    if (parts.Any(part => ParseSongs(StripEncore(part, out _)).Count > 0))
                    {
                        current = NewTier(tiers, inline.Groups[1].Value);
                        currentGig = null;
                        foreach (var part in parts)
                        {
                            AddSong(StripEncore(part, out bool isEncore), isEncore);
                        }

                        continue;
                    }
                }

                if (ParseSongs(TrimEndPunctuation(StripEncore(trimmed, out _))).Count == 0)
                {
                    // A line that isn't a song starts a new tier
                    current = NewTier(tiers, trimmed.TrimEnd(':'));
                    currentGig = null;
                    continue;
                }

                AddSong(TrimEndPunctuation(StripEncore(trimmed, out bool lineIsEncore)), lineIsEncore);
            }

            return tiers.Where(t => t.Songs.Count > 0 || t.Encore is not null || t.Gigs is { Count: > 0 }).ToList();
        }

        private static void ApplyGigSetting(CareerGig gig, string setting, string value)
        {
            switch (setting)
            {
                case "challenge":
                    gig.Challenge = CareerSpades.Parse(value)
                        ?? throw new FormatException($"'{value}' isn't a road challenge. Use Overdrive Overdose, Streakmania, " +
                            "All for One, Overdrive Streak, Overdrive Chain or Share the Spotlight.");
                    break;
                case "choose":
                    gig.Choose = int.TryParse(value, out int choose) ? choose : 0;
                    break;
                case "random":
                    gig.Random = int.TryParse(value, out int random) ? random : 0;
                    break;
                case "mystery":
                    gig.Mystery = IsYes(value);
                    break;
                case "medals":
                    var numbers = Regex.Matches(value, @"\d+").Cast<Match>().Select(m => int.Parse(m.Value)).ToList();
                    if (numbers.Count != 3)
                    {
                        throw new FormatException($"Medals needs three numbers (bronze/silver/gold), not '{value}'.");
                    }

                    gig.Medals = new CareerMedalThresholds { Bronze = numbers[0], Silver = numbers[1], Gold = numbers[2] };
                    break;
            }
        }

        private static bool IsYes(string value) =>
            value.Trim().ToLowerInvariant() is "yes" or "true" or "y" or "on" or "1";

        private static CareerTier NewTier(List<CareerTier> tiers, string heading)
        {
            // "Bonus songs", "The 17 bonus tracks in ... are:" -> store songs
            string name = heading.IndexOf("bonus", StringComparison.OrdinalIgnoreCase) >= 0
                ? BONUS
                : CareerGenerator.CleanTierName(heading.Trim());
            var tier = new CareerTier { Name = name };
            tiers.Add(tier);
            return tier;
        }

        /// <summary>
        /// Removes an "encore:" label (and says so), or a "guitar duel:" / "boss battle:" label
        /// (those songs are kept as ordinary songs, after the others).
        /// </summary>
        private static string StripEncore(string text, out bool isEncore)
        {
            var match = Regex.Match(text.Trim(), @"^encore\s*:\s*(.*)$", RegexOptions.IgnoreCase);
            isEncore = match.Success;
            if (match.Success)
            {
                return match.Groups[1].Value;
            }

            var label = Regex.Match(text.Trim(),
                @"^(guitar\s+duel|duel|guitar\s+battle|boss\s+battle|boss|final\s+battle[^:]*|battle[^:]*)\s*:\s*(.*)$",
                RegexOptions.IgnoreCase);
            return label.Success ? label.Groups[2].Value : text;
        }

        /// <summary>
        /// Removes a sentence-ending period or comma ("Black Sabbath." -> "Black Sabbath").
        /// </summary>
        private static string TrimEndPunctuation(string text)
        {
            string trimmed = text.Trim();
            return trimmed.EndsWith(".") || trimmed.EndsWith(",") ? trimmed.Substring(0, trimmed.Length - 1).TrimEnd() : trimmed;
        }

        /// <summary>
        /// "Song - Artist" (the last dash splits them, since song names can contain one).
        /// Hyphens, en dashes and em dashes all work. Leading "1." numbers and quotes are removed.
        /// </summary>
        /// <summary>
        /// Reads cash per star rating: "100/350/750" (for 3, 4 and 5 stars) or "3 stars $100, 4 stars $350, 5 stars $750".
        /// Returns null for a single number, which means cash per star.
        /// </summary>
        private static Dictionary<int, int>? ParseStarCash(string text)
        {
            var labelled = Regex.Matches(text, @"(\d)\s*(?:stars?|★)\D*?([\d,]+)", RegexOptions.IgnoreCase);
            if (labelled.Count > 0)
            {
                return labelled.Cast<Match>().ToDictionary(
                    m => int.Parse(m.Groups[1].Value),
                    m => int.Parse(m.Groups[2].Value.Replace(",", string.Empty)));
            }

            var numbers = Regex.Matches(text, @"[\d,]+").Cast<Match>()
                .Select(m => m.Value.Replace(",", string.Empty)).Where(v => v.Length > 0).Select(int.Parse).ToList();
            if (numbers.Count < 2)
            {
                return null;
            }

            // The last number is 5 stars, the one before 4 stars, and so on
            var result = new Dictionary<int, int>();
            for (int i = 0; i < numbers.Count; i++)
            {
                result[5 - (numbers.Count - 1 - i)] = numbers[i];
            }

            return result;
        }

        private static List<CareerSongRef> ParseSongs(string line)
        {
            int? listedPrice = null;
            var priceMatch = TrailingPrice.Match(line);
            if (priceMatch.Success)
            {
                listedPrice = int.Parse(priceMatch.Groups[1].Value.Replace(",", string.Empty));
                line = line.Substring(0, priceMatch.Index);
            }

            var songs = ParseSongsWithoutPrice(line);
            foreach (var song in songs)
            {
                song.ListedPrice = listedPrice;
            }

            return songs;
        }

        private static List<CareerSongRef> ParseSongsWithoutPrice(string line)
        {
            var songs = new List<CareerSongRef>();
            var single = ParseSongLine(line, out string namePart, out string artist);
            if (single is null)
            {
                return songs;
            }

            // Several quoted songs by one artist: "A," "B," and "C" - Artist
            var quoted = Regex.Matches(namePart, @"[“""]([^”""]+)[”""]");
            if (quoted.Count > 1)
            {
                foreach (Match match in quoted)
                {
                    string name = CleanCell(match.Groups[1].Value).TrimEnd(',').Trim();
                    if (name.Length > 0)
                    {
                        songs.Add(new CareerSongRef { Name = name, Artist = artist });
                    }
                }

                return songs;
            }

            songs.Add(single);
            return songs;
        }

        private static CareerSongRef? ParseSongLine(string line, out string namePart, out string artistPart)
        {
            namePart = artistPart = string.Empty;
            // "Song - by Artist - 1975": drop a trailing year (or a stray trailing dash)
            line = Regex.Replace(line, @"\s*-+\s*(\d{4})?\s*$", string.Empty);
            int split = -1;
            int dashLength = 3;
            // Dashes need spaces around them, so "3–6" or "Jay-Z" don't split
            foreach (var dash in new[] { " - ", " – ", " — " })
            {
                int index = line.LastIndexOf(dash, StringComparison.Ordinal);
                if (index > split)
                {
                    split = index;
                    dashLength = dash.Length;
                }
            }

            // Fall back to a dash with a space only after it ("Flames- DragonForce")
            if (split <= 0)
            {
                split = line.LastIndexOf("- ", StringComparison.Ordinal);
                dashLength = 2;
            }

            if (split <= 0)
            {
                return null;
            }

            namePart = Regex.Replace(line.Substring(0, split), @"^\s*\d+\s*[\.\)]\s*", string.Empty);
            string name = CleanCell(namePart);
            string artist = artistPart = CleanCell(Regex.Replace(line.Substring(split + dashLength), @"^\s*by\s+", string.Empty,
                RegexOptions.IgnoreCase));
            return name.Length > 0 && artist.Length > 0 ? new CareerSongRef { Name = name, Artist = artist } : null;
        }

        private static List<CareerTier> ParseTable(List<string> lines, string? tierColumnName)
        {
            // A header row is one with a title column and an artist column. A page can have several
            // tables (for example career songs, then bonus songs), each with its own header row.
            // Rows under a header with no tier column become store songs.
            bool TryReadHeader(string line, out int title, out int artist, out int tier)
            {
                var cells = line.Split('\t').Select(c => CleanCell(c).ToLowerInvariant()).ToArray();
                title = Array.FindIndex(cells, c => c.Contains("title") || c == "song" || c == "song name" || c == "name");
                artist = Array.FindIndex(cells, c => c.Contains("artist") || c.Contains("band") || c.Contains("performer"));
                tier = -1;
                if (title < 0 || artist < 0)
                {
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(tierColumnName))
                {
                    string wanted = tierColumnName!.Trim().ToLowerInvariant();
                    tier = Array.FindIndex(cells, c => c.Contains(wanted));
                }

                if (tier < 0)
                {
                    tier = Array.FindIndex(cells, c =>
                        c.Contains("tier") || c.Contains("setlist") || c.Contains("venue") || c.Contains("gig") || c.Contains("career"));
                }

                return true;
            }

            int titleCol = -1, artistCol = -1, tierCol = -1;
            bool foundHeader = false, foundTierColumn = false;
            var byTier = new Dictionary<string, CareerTier>(StringComparer.OrdinalIgnoreCase);
            var firstSeen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            // Text between tables, such as "The Bonus Setlist", puts the next table in the store
            bool inBonusSection = false;

            foreach (var line in lines)
            {
                if (!line.Contains('\t'))
                {
                    if (line.IndexOf("bonus", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        inBonusSection = true;
                    }
                    else if (line.Trim().Length <= 60)
                    {
                        // Another short heading starts a section that isn't bonus songs
                        inBonusSection = false;
                    }
                }

                if (TryReadHeader(line, out int title, out int artist, out int tier))
                {
                    (titleCol, artistCol, tierCol) = (title, artist, tier);
                    foundHeader = true;
                    foundTierColumn |= tier >= 0;
                    continue;
                }

                if (!foundHeader)
                {
                    continue;
                }

                var cells = line.Split('\t');
                if (cells.Length <= Math.Max(titleCol, artistCol))
                {
                    continue;
                }

                // Wikis mark covers as "Song (Cover)"; the song files don't
                string name = Regex.Replace(CleanCell(cells[titleCol]), @"\s*\(cover\)\s*$", string.Empty, RegexOptions.IgnoreCase);
                string artistName = CleanCell(cells[artistCol]);
                if (name.Length == 0 || artistName.Length == 0)
                {
                    continue;
                }

                string tierName = tierCol >= 0 && tierCol < cells.Length ? CleanCell(cells[tierCol]) : string.Empty;
                if (inBonusSection || tierName.Length == 0 || tierName.All(c => c is '-' or '—' or '–' or ' '))
                {
                    tierName = BONUS;
                }

                if (!byTier.TryGetValue(tierName, out var tierEntry))
                {
                    byTier[tierName] = tierEntry = new CareerTier { Name = tierName };
                    firstSeen[tierName] = firstSeen.Count;
                }

                tierEntry.Songs.Add(new CareerSongRef { Name = name, Artist = artistName });
            }

            if (!foundHeader)
            {
                throw new FormatException("Couldn't find the table's header row. It needs a song title column and an artist column.");
            }

            if (!foundTierColumn)
            {
                throw new FormatException("Couldn't find a tier column in the table. Add a line \"column: <part of the column's name>\".");
            }

            var ordered = byTier
                .OrderBy(t => t.Key == BONUS ? 1 : 0)
                .ThenBy(t => TierNumber(t.Key))
                .ThenBy(t => firstSeen[t.Key])
                .Select(t => t.Value)
                .ToList();

            foreach (var tier in ordered.Where(t => t.Name != BONUS))
            {
                tier.Name = CareerGenerator.CleanTierName(tier.Name);
            }

            return ordered;
        }

        /// <summary>
        /// The number that orders a tier: the one at the start ("5. Return of the Shred"),
        /// otherwise the first one in its name ("Tier 5").
        /// </summary>
        private static int TierNumber(string name)
        {
            var match = LeadingNumber.Match(name);
            if (!match.Success)
            {
                match = Regex.Match(name, @"\b(\d+)\b");
            }

            return match.Success && int.TryParse(match.Groups[1].Value, out int number) ? number : int.MaxValue;
        }

        /// <summary>
        /// Removes quotes, footnote marks like [a] or ^a, and extra spaces.
        /// </summary>
        private static string CleanCell(string cell)
        {
            string cleaned = Footnotes.Replace(cell, string.Empty);
            cleaned = Regex.Replace(cleaned, @"\s*\([^)]*exclusive[^)]*\)", string.Empty, RegexOptions.IgnoreCase);
            cleaned = cleaned.Trim().Trim('"', '“', '”', '\'', '‘', '’').Trim();
            return Regex.Replace(cleaned, @"\s+", " ");
        }
    }
}
