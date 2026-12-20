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

            foreach (var path in Directory.EnumerateFiles(CareerDirectory, "*.json").OrderBy(p => p))
            {
                string id = Path.GetFileNameWithoutExtension(path);
                try
                {
                    _careers.Add(CareerDefinition.FromJson(id, File.ReadAllText(path)));
                }
                catch (Exception e)
                {
                    YargLogger.LogException(e, $"Failed to load career file {path}");
                    ToastManager.ToastError($"Couldn't read career file '{Path.GetFileName(path)}'. Check it for typos.");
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
                item => Progress.IsBought(career.Id, profileId, item));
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
        public static void RecordResults(SongEntry song, IEnumerable<PlayerScoreRecord> playerScores)
        {
            var career = ActiveCareer;
            if (career is null || !IsCareerActive)
            {
                return;
            }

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
