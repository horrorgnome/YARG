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

                var setting = Regex.Match(line, @"^\s*(preset|enginePreset|column|songsToBeat|unlock)\s*:\s*(.*)$", RegexOptions.IgnoreCase);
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

            foreach (var tier in tiers)
            {
                if (tier.Name == BONUS)
                {
                    career.Store = tier.Songs.Select(s => new CareerStoreItem { Name = s.Name, Artist = s.Artist, Hash = s.Hash }).ToList();
                    continue;
                }

                if (songsToBeat is not null)
                {
                    tier.SongsToBeat = DifficultyValue.Of(songsToBeat.Value);
                }

                career.Tiers.Add(tier);
            }

            return career;
        }

        private static string NormalizeSettingName(string name) =>
            name.Equals("enginePreset", StringComparison.OrdinalIgnoreCase) ? "preset" : name;

        private static List<CareerTier> ParseList(List<string> lines)
        {
            var tiers = new List<CareerTier>();
            CareerTier? current = null;

            void AddSong(string text, bool isEncore)
            {
                var song = ParseSongLine(text);
                if (song is null)
                {
                    return;
                }

                if (current is null)
                {
                    current = new CareerTier { Name = "Tier 1" };
                    tiers.Add(current);
                }

                if (isEncore && current.Name != BONUS)
                {
                    current.Encore = song;
                }
                else
                {
                    current.Songs.Add(song);
                }
            }

            foreach (var line in lines)
            {
                string trimmed = line.Trim().TrimStart('-', '*', '•').Trim();

                // "Encore: Song - Artist"
                var encore = Regex.Match(trimmed, @"^encore\s*:\s*(.*)$", RegexOptions.IgnoreCase);
                if (encore.Success)
                {
                    AddSong(TrimEndPunctuation(encore.Groups[1].Value), true);
                    continue;
                }

                // "Tier name: Song - Artist; Song - Artist; encore: Song - Artist."
                var inline = Regex.Match(trimmed, @"^([^:“""]+?)\s*:\s*(.+)$");
                if (inline.Success)
                {
                    var parts = inline.Groups[2].Value.Split(';').Select(TrimEndPunctuation).ToList();
                    if (parts.Any(part => ParseSongLine(StripEncore(part, out _)) is not null))
                    {
                        current = NewTier(tiers, inline.Groups[1].Value);
                        foreach (var part in parts)
                        {
                            AddSong(StripEncore(part, out bool isEncore), isEncore);
                        }

                        continue;
                    }
                }

                var song = ParseSongLine(TrimEndPunctuation(trimmed));
                if (song is null)
                {
                    // A line that isn't a song starts a new tier
                    current = NewTier(tiers, trimmed.TrimEnd(':'));
                    continue;
                }

                AddSong(TrimEndPunctuation(trimmed), false);
            }

            return tiers.Where(t => t.Songs.Count > 0 || t.Encore is not null).ToList();
        }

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

        private static string StripEncore(string text, out bool isEncore)
        {
            var match = Regex.Match(text.Trim(), @"^encore\s*:\s*(.*)$", RegexOptions.IgnoreCase);
            isEncore = match.Success;
            return match.Success ? match.Groups[1].Value : text;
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
        private static CareerSongRef? ParseSongLine(string line)
        {
            int split = -1;
            int dashLength = 3;
            foreach (var dash in new[] { " - ", " – ", " — ", "—", "–" })
            {
                int index = line.LastIndexOf(dash, StringComparison.Ordinal);
                if (index > split)
                {
                    split = index;
                    dashLength = dash.Length;
                }
            }

            if (split <= 0)
            {
                return null;
            }

            string name = CleanCell(Regex.Replace(line.Substring(0, split), @"^\s*\d+\s*[\.\)]\s*", string.Empty));
            string artist = CleanCell(line.Substring(split + dashLength));
            return name.Length > 0 && artist.Length > 0 ? new CareerSongRef { Name = name, Artist = artist } : null;
        }

        private static List<CareerTier> ParseTable(List<string> lines, string? tierColumnName)
        {
            // Find the header row: the first row with a title column and an artist column
            int headerIndex = -1;
            int titleCol = -1, artistCol = -1, tierCol = -1;
            for (int i = 0; i < lines.Count && headerIndex < 0; i++)
            {
                var cells = lines[i].Split('\t').Select(c => c.Trim().ToLowerInvariant()).ToArray();
                titleCol = Array.FindIndex(cells, c => c.Contains("title") || c == "song" || c == "song name" || c == "name");
                artistCol = Array.FindIndex(cells, c => c.Contains("artist") || c.Contains("band") || c.Contains("performer"));
                if (titleCol < 0 || artistCol < 0)
                {
                    continue;
                }

                headerIndex = i;
                if (!string.IsNullOrWhiteSpace(tierColumnName))
                {
                    string wanted = tierColumnName!.Trim().ToLowerInvariant();
                    tierCol = Array.FindIndex(cells, c => c.Contains(wanted));
                }

                if (tierCol < 0)
                {
                    tierCol = Array.FindIndex(cells, c =>
                        c.Contains("tier") || c.Contains("setlist") || c.Contains("venue") || c.Contains("gig") || c.Contains("career"));
                }
            }

            if (headerIndex < 0)
            {
                throw new FormatException("Couldn't find the table's header row. It needs a song title column and an artist column.");
            }

            if (tierCol < 0)
            {
                throw new FormatException("Couldn't find a tier column in the table. Add a line \"column: <part of the column's name>\".");
            }

            var byTier = new Dictionary<string, CareerTier>(StringComparer.OrdinalIgnoreCase);
            var firstSeen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = headerIndex + 1; i < lines.Count; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length <= Math.Max(titleCol, Math.Max(artistCol, tierCol)))
                {
                    continue;
                }

                string name = CleanCell(cells[titleCol]);
                string artist = CleanCell(cells[artistCol]);
                if (name.Length == 0 || artist.Length == 0)
                {
                    continue;
                }

                string tierName = CleanCell(cells[tierCol]);
                if (tierName.Length == 0 || tierName.All(c => c is '-' or '—' or '–' or ' '))
                {
                    tierName = BONUS;
                }

                if (!byTier.TryGetValue(tierName, out var tier))
                {
                    byTier[tierName] = tier = new CareerTier { Name = tierName };
                    firstSeen[tierName] = firstSeen.Count;
                }

                tier.Songs.Add(new CareerSongRef { Name = name, Artist = artist });
            }

            var ordered = byTier
                .OrderBy(t => t.Key == BONUS ? 1 : 0)
                .ThenBy(t => LeadingNumber.Match(t.Key) is { Success: true } m ? int.Parse(m.Groups[1].Value) : int.MaxValue)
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
        /// Removes quotes, footnote marks like [a] or ^a, and extra spaces.
        /// </summary>
        private static string CleanCell(string cell)
        {
            string cleaned = Footnotes.Replace(cell, string.Empty);
            cleaned = cleaned.Trim().Trim('"', '“', '”', '\'', '‘', '’').Trim();
            return Regex.Replace(cleaned, @"\s+", " ");
        }
    }
}
