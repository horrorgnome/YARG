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
        /// <summary>The song's "sub_playlist" from song.ini (often the tier name), or empty.</summary>
        public string SubPlaylist = string.Empty;
    }

    /// <summary>
    /// Builds career files from how the player's songs are laid out in folders.
    /// A folder of numbered tier folders (<c>Game\1. Tier\Song</c>) becomes a career with those tiers.
    /// Any other folder of songs (<c>Game\Song</c>) becomes a career, with tiers from the songs'
    /// <c>sub_playlist</c> if they have one, or else one tier holding every song.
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

            // Folders that directly hold songs ("song groups"), each with its songs
            var groups = new Dictionary<string, List<(GeneratorSong Song, string Folder)>>(StringComparer.OrdinalIgnoreCase);
            foreach (var song in songs)
            {
                string location = NormalizeDirectory(song.Location);
                string? groupDir = Path.GetDirectoryName(location);
                if (groupDir is null || !roots.Any(root => IsInside(groupDir, root)))
                {
                    continue;
                }

                // Songs sitting loose in a song folder itself don't belong to any game
                if (roots.Any(root => groupDir.Equals(root, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (!groups.TryGetValue(groupDir, out var groupSongs))
                {
                    groups[groupDir] = groupSongs = new List<(GeneratorSong, string)>();
                }

                groupSongs.Add((song, Path.GetFileName(location)));
            }

            // A folder whose song groups are mostly numbered ("1. Opening Licks") is a game
            // with a folder per tier. Any other song group is a game of its own.
            var careerFolders = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var byParent in groups.Keys.GroupBy(g => Path.GetDirectoryName(g) ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                var children = byParent.ToList();
                bool parentIsGame = children.Count >= 2 &&
                    !roots.Any(root => byParent.Key.Equals(root, StringComparison.OrdinalIgnoreCase)) &&
                    children.Count(c => LooksLikeTier(Path.GetFileName(c))) * 2 > children.Count;

                if (parentIsGame)
                {
                    careerFolders[byParent.Key] = children;
                }
                else
                {
                    foreach (var child in children)
                    {
                        careerFolders[child] = new List<string> { child };
                    }
                }
            }

            var careers = new List<CareerDefinition>();
            foreach (var (gameDir, tierDirs) in careerFolders.OrderBy(c => c.Key, NaturalComparer.Instance))
            {
                string gameName = Path.GetFileName(gameDir);
                if (gameName.IndexOf("tutorial", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                var gameSongs = tierDirs.SelectMany(t => groups[t]).ToList();
                string? parentName = Path.GetFileName(Path.GetDirectoryName(gameDir) ?? string.Empty);
                string? preset = GuessEnginePreset(gameName, gameSongs.Select(s => s.Song)) ??
                    GuessEnginePreset(parentName ?? string.Empty, Array.Empty<GeneratorSong>());
                bool rockBand = preset is not null && preset.StartsWith("RB", StringComparison.OrdinalIgnoreCase);
                // GH2 and GH3 finish each tier with an encore, which is the last song in the tier
                bool lastSongIsEncore = preset is "GH2" or "GH3";

                // Tiers: one per tier folder, or else from the songs' "sub_playlist", or else one big tier
                var tiers = new List<(string Name, List<(GeneratorSong Song, string Folder)> Songs)>();
                if (tierDirs.Count > 1)
                {
                    foreach (var tierDir in tierDirs.OrderBy(t => Path.GetFileName(t), NaturalComparer.Instance))
                    {
                        tiers.Add((CleanTierName(Path.GetFileName(tierDir)), groups[tierDir]));
                    }
                }
                else if (gameSongs.Any(s => !string.IsNullOrWhiteSpace(s.Song.SubPlaylist)))
                {
                    foreach (var byTier in gameSongs
                        .GroupBy(s => string.IsNullOrWhiteSpace(s.Song.SubPlaylist) ? "Other songs" : s.Song.SubPlaylist.Trim(),
                            StringComparer.OrdinalIgnoreCase)
                        .OrderBy(g => g.Key == "Other songs" ? 1 : 0)
                        .ThenBy(g => g.Min(s => s.Song.PlaylistTrack > 0 ? s.Song.PlaylistTrack : int.MaxValue))
                        .ThenBy(g => g.Key, NaturalComparer.Instance))
                    {
                        tiers.Add((CleanTierName(byTier.Key), byTier.ToList()));
                    }
                }
                else
                {
                    tiers.Add(("All songs", gameSongs));
                }

                var career = new CareerDefinition
                {
                    Id = gameName,
                    Name = gameName,
                    Description = tiers.Count == 1
                        ? $"Made from {gameDir}. The songs had no tier info, so they're all in one tier: split them into tiers in this file."
                        : $"Made from {gameDir}. Edit this file to change anything.",
                    EnginePreset = preset,
                    UnlockStyle = CareerUnlockStyle.Tiers,
                    NoEncoresOn = lastSongIsEncore ? new List<YARG.Core.Difficulty> { YARG.Core.Difficulty.Easy } : null,
                    FansPerStar = rockBand ? DifficultyValue.Of(100) : null,
                };

                foreach (var (tierName, tierSongs) in tiers)
                {
                    var ordered = tierSongs
                        .OrderBy(s => s.Song.PlaylistTrack > 0 ? s.Song.PlaylistTrack : int.MaxValue)
                        .ThenBy(s => s.Folder, NaturalComparer.Instance)
                        .Select(s => new CareerSongRef { Name = s.Song.Name, Artist = s.Song.Artist })
                        .ToList();

                    var tier = new CareerTier { Name = tierName, Songs = ordered };

                    // Only real tiers get an encore, not one big list of every song
                    if (lastSongIsEncore && tiers.Count > 1 && ordered.Count >= 2)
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
        /// Folder names like "1. Opening Licks", "03 - Amp Warmers" or "Tier 2".
        /// </summary>
        public static bool LooksLikeTier(string folderName) =>
            Regex.IsMatch(folderName, @"^\s*(\d+|tier\b)", RegexOptions.IgnoreCase);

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
