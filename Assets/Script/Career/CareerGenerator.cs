#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace YARG.Career
{
    /// <summary>
    /// One song from the player's library, as the generator needs it.
    /// </summary>
    public class GeneratorSong
    {
        /// <summary>Where the song is: its folder, .sng file, or a path inside a CON file.</summary>
        public string Location = string.Empty;
        public string Name = string.Empty;
        public string Artist = string.Empty;
        /// <summary>The song's "source" metadata, such as "gh2" or "rb3". May be empty.</summary>
        public string Source = string.Empty;
        /// <summary>The song's "playlist_track" metadata, or 0 if it has none.</summary>
        public int PlaylistTrack;
    }

    /// <summary>
    /// Builds career files from how the player's songs are laid out in folders:
    /// <c>Game folder\Tier folder\Song folder</c>. Each game folder becomes a career,
    /// each tier folder becomes a tier, in folder-name order.
    /// </summary>
    public static class CareerGenerator
    {
        private static readonly Regex LeadingNumber = new(@"^\s*\d+\s*[\.\-_):]*\s*", RegexOptions.Compiled);
        private static readonly Regex Digits = new(@"\d+", RegexOptions.Compiled);

        /// <param name="songFolders">The song folders set in YARG's settings.</param>
        public static List<CareerDefinition> Generate(IEnumerable<string> songFolders, IEnumerable<GeneratorSong> songs)
        {
            var roots = songFolders
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Select(NormalizeDirectory)
                .ToList();

            // game folder -> tier folder -> songs
            var games = new Dictionary<string, Dictionary<string, List<(GeneratorSong Song, string Folder)>>>(StringComparer.OrdinalIgnoreCase);
            foreach (var song in songs)
            {
                string location = NormalizeDirectory(song.Location);
                string? tierDir = Path.GetDirectoryName(location);
                string? gameDir = tierDir is null ? null : Path.GetDirectoryName(tierDir);
                if (tierDir is null || gameDir is null)
                {
                    continue;
                }

                // The game folder must be inside (or be) one of the song folders,
                // so that a song folder itself never becomes a "tier".
                if (!roots.Any(root => IsInside(gameDir, root)))
                {
                    continue;
                }

                if (!games.TryGetValue(gameDir, out var tiers))
                {
                    games[gameDir] = tiers = new Dictionary<string, List<(GeneratorSong, string)>>(StringComparer.OrdinalIgnoreCase);
                }

                if (!tiers.TryGetValue(tierDir, out var tierSongs))
                {
                    tiers[tierDir] = tierSongs = new List<(GeneratorSong, string)>();
                }

                tierSongs.Add((song, Path.GetFileName(location)));
            }

            var careers = new List<CareerDefinition>();
            foreach (var (gameDir, tiers) in games.OrderBy(g => g.Key, NaturalComparer.Instance))
            {
                // A single loose folder of songs isn't a career
                if (tiers.Count < 2)
                {
                    continue;
                }

                string gameName = Path.GetFileName(gameDir);
                var allSongs = tiers.Values.SelectMany(t => t).Select(t => t.Song).ToList();
                string? preset = GuessEnginePreset(gameName, allSongs);
                bool rockBand = preset is not null && preset.StartsWith("RB", StringComparison.OrdinalIgnoreCase);
                // GH2 and GH3 finish each tier with an encore, which is the last song in the tier
                bool lastSongIsEncore = preset is "GH2" or "GH3";

                var career = new CareerDefinition
                {
                    Id = gameName,
                    Name = gameName,
                    Description = $"Made from the folders in {gameDir}. Edit this file to change anything.",
                    EnginePreset = preset,
                    UnlockStyle = CareerUnlockStyle.Tiers,
                    NoEncoresOn = lastSongIsEncore ? new List<YARG.Core.Difficulty> { YARG.Core.Difficulty.Easy } : null,
                    FansPerStar = rockBand ? DifficultyValue.Of(100) : null,
                };

                foreach (var (tierDir, tierSongs) in tiers.OrderBy(t => Path.GetFileName(t.Key), NaturalComparer.Instance))
                {
                    var ordered = tierSongs
                        .OrderBy(s => s.Song.PlaylistTrack > 0 ? s.Song.PlaylistTrack : int.MaxValue)
                        .ThenBy(s => s.Folder, NaturalComparer.Instance)
                        .Select(s => new CareerSongRef { Name = s.Song.Name, Artist = s.Song.Artist })
                        .ToList();

                    var tier = new CareerTier
                    {
                        Name = CleanTierName(Path.GetFileName(tierDir)),
                        Songs = ordered,
                    };

                    if (lastSongIsEncore && ordered.Count >= 2)
                    {
                        tier.Encore = ordered[^1];
                        ordered.RemoveAt(ordered.Count - 1);
                    }

                    career.Tiers.Add(tier);
                }

                careers.Add(career);
            }

            return careers;
        }

        /// <summary>
        /// Picks a per-game engine preset from the songs' "source" metadata, or the folder name.
        /// Returns null if it can't tell.
        /// </summary>
        public static string? GuessEnginePreset(string folderName, IEnumerable<GeneratorSong> songs)
        {
            // Most common source first, e.g. "gh2" or "rb3"
            string? fromSource = songs
                .Select(s => PresetFromText(s.Source))
                .Where(p => p is not null)
                .GroupBy(p => p)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key)
                .FirstOrDefault();

            return fromSource ?? PresetFromText(folderName);
        }

        private static string? PresetFromText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            // Letters and digits only, lowercase, with roman numerals spelled as in game titles
            string t = " " + Regex.Replace(text.ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim() + " ";
            t = t.Replace(" guitar hero ", " gh ").Replace(" rock band ", " rb ");

            if (t.Contains(" world tour ") || t.Contains(" ghwt ") || t.Contains(" gh wt ")) return "GHWT";
            if (Regex.IsMatch(t, @" (gh ?3|gh iii) ")) return "GH3";
            if (Regex.IsMatch(t, @" (gh ?2|gh ii) ")) return "GH2";
            if (Regex.IsMatch(t, @" (gh ?1|gh) ")) return "GH1";
            if (Regex.IsMatch(t, @" rb ?4 ")) return "RB4";
            if (Regex.IsMatch(t, @" rb ?3 ")) return "RB3";
            if (Regex.IsMatch(t, @" rb ?2 ")) return "RB2";
            if (Regex.IsMatch(t, @" (rb ?1|rb) ")) return "RB1";
            return null;
        }

        /// <summary>
        /// "1. Opening Licks" becomes "Opening Licks". Names that are only a number are kept.
        /// </summary>
        public static string CleanTierName(string folderName)
        {
            string cleaned = LeadingNumber.Replace(folderName, string.Empty).Trim();
            return cleaned.Length > 0 ? cleaned : folderName;
        }

        public static string ToJson(CareerDefinition career)
        {
            var settings = new JsonSerializerSettings
            {
                Formatting = Formatting.Indented,
                NullValueHandling = NullValueHandling.Ignore,
                Converters = { new StringEnumConverter(new CamelCaseNamingStrategy()) },
            };
            return JsonConvert.SerializeObject(career, settings);
        }

        /// <summary>
        /// A file name in <paramref name="directory"/> for this career that doesn't overwrite anything.
        /// </summary>
        public static string GetFreePath(string directory, string name)
        {
            string safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
            if (safe.Length == 0)
            {
                safe = "career";
            }

            string path = Path.Combine(directory, safe + ".json");
            for (int i = 2; File.Exists(path); i++)
            {
                path = Path.Combine(directory, $"{safe} ({i}).json");
            }

            return path;
        }

        private static string NormalizeDirectory(string path) =>
            path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)
                .TrimEnd(Path.DirectorySeparatorChar);

        private static bool IsInside(string path, string root) =>
            path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Sorts "Tier 2" before "Tier 10".
        /// </summary>
        private class NaturalComparer : IComparer<string>
        {
            public static readonly NaturalComparer Instance = new();

            public int Compare(string? x, string? y)
            {
                string a = Digits.Replace(x ?? string.Empty, m => m.Value.PadLeft(10, '0'));
                string b = Digits.Replace(y ?? string.Empty, m => m.Value.PadLeft(10, '0'));
                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
