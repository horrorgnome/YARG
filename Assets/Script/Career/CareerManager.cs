#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using YARG.Core;
using YARG.Core.Game;
using YARG.Core.Logging;
using YARG.Core.Song;
using YARG.Helpers;
using YARG.Menu.MusicLibrary;
using YARG.Menu.Persistent;
using YARG.Scores;
using YARG.Settings.Customization;
using YARG.Song;

namespace YARG.Career
{
    /// <summary>
    /// Loads career files and saved progress, and tracks which career is being played.
    /// </summary>
    /// <remarks>
    /// Career files are .json files in the "careers" folder inside YARG's data folder.
    /// Progress is saved to "careers/progress/progress.json" in the same place.
    /// </remarks>
    public static class CareerManager
    {
        private static readonly List<CareerDefinition> _careers = new();
        private static CareerProgress? _progress;

        public static string CareerDirectory => Path.Combine(PathHelper.PersistentDataPath, "careers");
        private static string ProgressDirectory => Path.Combine(CareerDirectory, "progress");
        private static string ProgressPath => Path.Combine(ProgressDirectory, "progress.json");

        public static IReadOnlyList<CareerDefinition> Careers => _careers;

        /// <summary>
        /// The career the player is currently in, or null outside of career mode.
        /// Songs only count towards a career while this is set.
        /// </summary>
        public static CareerDefinition? ActiveCareer { get; set; }

        /// <summary>
        /// True while songs are being picked from a career.
        /// </summary>
        public static bool IsCareerActive =>
            ActiveCareer is not null && MusicLibraryMenu.LibraryMode == MusicLibraryMode.Career;

        public static CareerProgress Progress
        {
            get
            {
                _progress ??= LoadProgress();
                return _progress;
            }
        }

        /// <summary>
        /// Re-reads every career file from disk.
        /// </summary>
        public static void ReloadCareers()
        {
            _careers.Clear();

            try
            {
                Directory.CreateDirectory(CareerDirectory);
            }
            catch (Exception e)
            {
                YargLogger.LogException(e, "Failed to create the careers folder!");
                return;
            }

            // Setlist .txt files (for example a table pasted from Wikipedia) are careers too.
            // A .txt replaces a .json with the same name.
            var textIds = new HashSet<string>(
                Directory.EnumerateFiles(CareerDirectory, "*.txt").Select(Path.GetFileNameWithoutExtension),
                StringComparer.OrdinalIgnoreCase);

            var files = Directory.EnumerateFiles(CareerDirectory, "*.json")
                .Where(p => !textIds.Contains(Path.GetFileNameWithoutExtension(p)))
                .Concat(Directory.EnumerateFiles(CareerDirectory, "*.txt"))
                .OrderBy(p => Path.GetFileNameWithoutExtension(p), StringComparer.OrdinalIgnoreCase);

            foreach (var path in files)
            {
                string id = Path.GetFileNameWithoutExtension(path);
                try
                {
                    string text = File.ReadAllText(path);
                    _careers.Add(path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                        ? CareerTextImporter.Parse(id, text)
                        : CareerDefinition.FromJson(id, text));
                }
                catch (Exception e)
                {
                    YargLogger.LogException(e, $"Failed to load career file {path}");
                    ToastManager.ToastError(e is FormatException
                        ? $"Couldn't read career file '{Path.GetFileName(path)}': {e.Message}"
                        : $"Couldn't read career file '{Path.GetFileName(path)}'. Check it for typos.");
                }
            }

            // Keep the active career pointing at the freshly loaded copy
            if (ActiveCareer is not null)
            {
                ActiveCareer = _careers.FirstOrDefault(c => c.Id == ActiveCareer.Id);
            }
        }

        public static CareerState GetState(CareerDefinition career, Guid profileId, Difficulty difficulty)
        {
            return CareerRules.Evaluate(career, difficulty,
                (song, songDifficulty) => Progress.GetResult(career.Id, profileId, songDifficulty, song),
                item => Progress.IsBought(career.Id, profileId, item),
                (gigKey, gigDifficulty) => Progress.GetGigResult(career.Id, profileId, gigDifficulty, gigKey));
        }

        /// <summary>
        /// A gig being played right now: its setlist and each finished song's results.
        /// </summary>
        public class GigRun
        {
            public CareerDefinition Career = null!;
            public CareerGig Gig = null!;
            public string Key = string.Empty;
            public List<SongEntry> Songs = new();

            /// <summary>Per setlist position, per player.</summary>
            public readonly Dictionary<int, Dictionary<Guid, GigSongResult>> Results = new();
        }

        public class GigSongResult
        {
            public Difficulty Difficulty;
            public int Stars;
            public int Score;
            public CareerPlayStats? Stats;
        }

        /// <summary>
        /// The gig being played, or null. Set by the career screen when a gig starts.
        /// </summary>
        public static GigRun? ActiveGig { get; private set; }

        public static void StartGig(CareerDefinition career, CareerGigState gig, List<SongEntry> songs)
        {
            ActiveGig = new GigRun
            {
                Career = career,
                Gig = gig.Gig,
                Key = gig.Key,
                Songs = songs.ToList(),
            };
        }

        public static void CancelGig() => ActiveGig = null;

        /// <summary>
        /// Adds a finished song to the active gig. When the last song is done, saves the gig.
        /// </summary>
        private static void RecordGigSong(CareerDefinition career, SongEntry song, List<PlayerScoreRecord> playerScores,
            IReadOnlyDictionary<Guid, CareerPlayStats>? playStats)
        {
            var gig = ActiveGig;
            if (gig is null)
            {
                return;
            }

            var state = GlobalVariables.State;
            int index = state.ShowIndex;
            bool stillInGig = gig.Career.Id == career.Id && state.PlayingAShow &&
                index >= 0 && index < gig.Songs.Count && gig.Songs[index].Hash.Equals(song.Hash);
            if (!stillInGig)
            {
                // The player left the gig (ended the setlist early, or started something else)
                ActiveGig = null;
                return;
            }

            // A restarted song replaces its earlier result
            var results = new Dictionary<Guid, GigSongResult>();
            foreach (var score in playerScores.Where(s => !s.IsReplay))
            {
                results[score.PlayerId] = new GigSongResult
                {
                    Difficulty = score.Difficulty,
                    Stars = score.Stars.GetStarCount(),
                    Score = score.Score,
                    Stats = playStats is not null && playStats.TryGetValue(score.PlayerId, out var stats) ? stats : null,
                };
            }

            gig.Results[index] = results;

            if (index != gig.Songs.Count - 1)
            {
                return;
            }

            ActiveGig = null;
            if (Enumerable.Range(0, gig.Songs.Count).Any(i => !gig.Results.ContainsKey(i)))
            {
                return;
            }

            // Road challenge spades are earned by the whole band, song by song
            int spades = 0;
            foreach (var songResults in gig.Results.Values)
            {
                var band = songResults.Values
                    .Select(r => r.Stats ?? new CareerPlayStats { Stars = r.Stars })
                    .ToList();
                spades += CareerSpades.SongSpades(gig.Gig.Challenge, gig.Gig.BonusSpades, band);
            }

            // Every song was played: total up each player's stars and save the gig
            bool changed = false;
            foreach (var playerId in results.Keys)
            {
                var perSong = new List<GigSongResult>();
                foreach (var songResults in gig.Results.Values)
                {
                    if (songResults.TryGetValue(playerId, out var songResult))
                    {
                        perSong.Add(songResult);
                    }
                }

                // Only count players who played every song in the gig
                if (perSong.Count != gig.Songs.Count)
                {
                    continue;
                }

                var difficulty = perSong[0].Difficulty;
                int stars = perSong.Sum(r => r.Stars);
                int score = perSong.Sum(r => r.Score);

                var before = GetState(career, playerId, difficulty);
                changed |= Progress.RecordGig(career.Id, playerId, difficulty, gig.Key, stars, score,
                    career.UsesSpades ? spades : 0);
                var after = GetState(career, playerId, difficulty);

                if (career.UsesSpades)
                {
                    var thresholds = CareerSpades.GetMedalThresholds(gig.Gig.Medals, gig.Songs.Count);
                    var medal = CareerSpades.Medal(spades, thresholds);
                    string medalText = medal == CareerMedal.None ? "no medal" : $"{medal} medal";
                    ToastManager.ToastSuccess($"Gig complete: {gig.Gig.Name}, {spades} spades ({medalText})!");
                }
                else
                {
                    ToastManager.ToastSuccess($"Gig complete: {gig.Gig.Name}, {stars} stars!");
                }
                AnnounceUnlocks(before, after);
            }

            if (changed)
            {
                SaveProgress();
            }
        }

        /// <summary>
        /// Writes a career file for every game folder in the player's song folders
        /// (Game folder, then a folder per tier, then the songs). Careers with a name that
        /// already exists are skipped, so nothing gets overwritten.
        /// </summary>
        /// <returns>The names of the careers written.</returns>
        public static List<string> GenerateCareersFromFolders()
        {
            var songs = SongContainer.Songs.Select(s => new GeneratorSong
            {
                Location = s.SortBasedLocation,
                Name = s.Name.Original,
                Artist = s.Artist.Original,
                Source = s.Source.Original,
                PlaylistTrack = s.PlaylistTrack,
                SubPlaylist = ReadSubPlaylist(s.ActualLocation),
            });

            var written = new List<string>();
            var generated = CareerGenerator.Generate(YARG.Settings.SettingsManager.Settings.SongFolders, songs);
            Directory.CreateDirectory(CareerDirectory);
            foreach (var career in generated)
            {
                if (_careers.Any(c => string.Equals(c.Name, career.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                try
                {
                    File.WriteAllText(CareerGenerator.GetFreePath(CareerDirectory, career.Name), CareerGenerator.ToJson(career));
                    written.Add(career.Name);
                }
                catch (Exception e)
                {
                    YargLogger.LogException(e, $"Failed to write career for {career.Name}");
                }
            }

            ReloadCareers();
            return written;
        }

        /// <summary>
        /// Reads "sub_playlist" from a song folder's song.ini. YARG doesn't keep this value,
        /// but many song packs use it for the tier name. Returns "" if there isn't one.
        /// </summary>
        private static string ReadSubPlaylist(string songFolder)
        {
            try
            {
                string ini = Path.Combine(songFolder, "song.ini");
                if (!Directory.Exists(songFolder) || !File.Exists(ini))
                {
                    return string.Empty;
                }

                foreach (var line in File.ReadLines(ini))
                {
                    int equals = line.IndexOf('=');
                    if (equals > 0 && line.Substring(0, equals).Trim().Equals("sub_playlist", StringComparison.OrdinalIgnoreCase))
                    {
                        return line.Substring(equals + 1).Trim();
                    }
                }
            }
            catch (Exception e)
            {
                YargLogger.LogException(e, $"Failed to read song.ini in {songFolder}");
            }

            return string.Empty;
        }

        /// <summary>
        /// Buys a store item if the player has enough cash. Returns true if it was bought.
        /// </summary>
        public static bool TryBuy(CareerDefinition career, Guid profileId, Difficulty difficulty, CareerStoreItem item)
        {
            var state = GetState(career, profileId, difficulty);
            var itemState = state.Store.FirstOrDefault(s => s.Item == item);
            if (itemState is null || !itemState.CanAfford)
            {
                return false;
            }

            Progress.MarkBought(career.Id, profileId, item);
            SaveProgress();
            return true;
        }

        /// <summary>
        /// Finds a career song in the player's own library. Returns null if it isn't there.
        /// </summary>
        public static SongEntry? FindSong(CareerSongRef song)
        {
            // First try name and artist (or the hash, if the career gives one)
            var match = PickBest(SongContainer.Songs.Where(song.Matches));
            if (match is not null || !string.IsNullOrWhiteSpace(song.Hash))
            {
                return match;
            }

            // Otherwise accept a match on the name alone, as long as only one song has that name
            var byName = SongContainer.Songs.Where(e => song.MatchesName(e.Name)).ToList();
            var distinct = byName.Where(e => !e.IsDuplicate).ToList();
            if (distinct.Count == 1)
            {
                return distinct[0];
            }

            return distinct.Count == 0 && byName.Count > 0 ? byName[0] : null;
        }

        private static SongEntry? PickBest(IEnumerable<SongEntry> songs)
        {
            SongEntry? fallback = null;
            foreach (var entry in songs)
            {
                if (!entry.IsDuplicate)
                {
                    return entry;
                }

                fallback ??= entry;
            }

            return fallback;
        }

        /// <summary>
        /// The engine preset the active career asks for, if any.
        /// </summary>
        public static EnginePreset? GetEnginePresetOverride(GameMode mode)
        {
            var preset = GetEnginePresetOverride();
            // A per-game preset only applies to instruments that game had.
            // Others keep the player's own preset.
            return preset is not null && ClassicEnginePresets.SupportsMode(preset, mode) ? preset : null;
        }

        public static EnginePreset? GetEnginePresetOverride()
        {
            if (!IsCareerActive)
            {
                return null;
            }

            var name = ActiveCareer!.EnginePreset;
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            var presets = CustomContentManager.EnginePresets;
            return presets.DefaultPresets.Concat(presets.CustomPresets)
                .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Called when a song finishes. Saves results if the song is part of the active career.
        /// </summary>
        /// <param name="playStats">Optional per-player stats, used by road challenge goals.</param>
        public static void RecordResults(SongEntry song, IEnumerable<PlayerScoreRecord> playerScores,
            IReadOnlyDictionary<Guid, CareerPlayStats>? playStats = null)
        {
            var career = ActiveCareer;
            if (career is null || !IsCareerActive)
            {
                return;
            }

            var scores = playerScores.ToList();
            RecordGigSong(career, song, scores, playStats);
            playerScores = scores;

            var candidates = career.AllSongs().Concat(career.Store ?? new List<CareerStoreItem>()).ToList();
            var careerSong = candidates.FirstOrDefault(s => s.Matches(song)) ??
                candidates.FirstOrDefault(s => FindSong(s) is { } found && found.Hash.Equals(song.Hash));
            if (careerSong is null)
            {
                return;
            }

            bool changed = false;
            foreach (var score in playerScores)
            {
                // Replays don't count towards career progress
                if (score.IsReplay)
                {
                    continue;
                }

                var before = GetState(career, score.PlayerId, score.Difficulty);
                changed |= Progress.Record(career.Id, score.PlayerId, score.Difficulty, careerSong,
                    score.Stars.GetStarCount(), score.Score);
                var after = GetState(career, score.PlayerId, score.Difficulty);

                AnnounceUnlocks(before, after);
            }

            if (changed)
            {
                SaveProgress();
            }
        }

        private static void AnnounceUnlocks(CareerState before, CareerState after)
        {
            if (after.Cash > before.Cash)
            {
                ToastManager.ToastSuccess($"Earned ${after.Cash - before.Cash}!");
            }

            if (after.Fans > before.Fans)
            {
                ToastManager.ToastSuccess($"Gained {after.Fans - before.Fans} fans!");
            }

            for (int i = 0; i < after.Tiers.Count; i++)
            {
                var tierBefore = before.Tiers[i];
                var tierAfter = after.Tiers[i];

                if (!tierBefore.IsUnlocked && tierAfter.IsUnlocked)
                {
                    ToastManager.ToastSuccess($"Unlocked {tierAfter.Tier.Name}!");
                }

                for (int g = 0; g < tierAfter.Gigs.Count && g < tierBefore.Gigs.Count; g++)
                {
                    if (!tierBefore.Gigs[g].IsUnlocked && tierAfter.Gigs[g].IsUnlocked)
                    {
                        ToastManager.ToastSuccess($"New gig: {tierAfter.Gigs[g].Gig.Name}!");
                    }
                }

                var encoreBefore = tierBefore.Songs.FirstOrDefault(s => s.IsEncore);
                var encoreAfter = tierAfter.Songs.FirstOrDefault(s => s.IsEncore);
                if (encoreBefore is { IsAvailable: false } && encoreAfter is { IsAvailable: true })
                {
                    ToastManager.ToastSuccess($"Encore unlocked: {encoreAfter.Song}");
                }
            }

            if (!before.IsComplete && after.IsComplete)
            {
                ToastManager.ToastSuccess("Career complete!");
            }
        }

        public static void SaveProgress()
        {
            try
            {
                Directory.CreateDirectory(ProgressDirectory);
                File.WriteAllText(ProgressPath, Progress.ToJson());
            }
            catch (Exception e)
            {
                YargLogger.LogException(e, "Failed to save career progress!");
            }
        }

        private static CareerProgress LoadProgress()
        {
            try
            {
                if (File.Exists(ProgressPath))
                {
                    return CareerProgress.FromJson(File.ReadAllText(ProgressPath));
                }
            }
            catch (Exception e)
            {
                YargLogger.LogException(e, "Failed to load career progress!");
                ToastManager.ToastError("Couldn't read saved career progress. A backup was kept as progress.json.broken.");

                // Keep a copy so the next save doesn't wipe out the player's progress for good
                try
                {
                    File.Copy(ProgressPath, ProgressPath + ".broken", true);
                }
                catch (Exception copyError)
                {
                    YargLogger.LogException(copyError, "Failed to back up career progress!");
                }
            }

            return new CareerProgress();
        }
    }
}
