using System;
using System.Collections.Generic;
using System.Linq;
using YARG.Career;
using YARG.Core;
using YARG.Core.Game;
using YARG.Core.Song;
using YARG.Helpers;
using YARG.Menu.Persistent;
using YARG.Player;
using YARG.Song;

namespace YARG.Menu.MusicLibrary
{
    public partial class MusicLibraryMenu
    {
        private const int CAREER_SELECT_ID = 100;
        private const int CAREER_LOCKED_ID = 101;
        private const int CAREER_RELOAD_ID = 102;
        private const int CAREER_GIG_ID = 103;
        private const int CAREER_GIG_SONG_ID = 104;

        private const string CAREER_ICON = "MusicLibraryIcons[Playlists]";
        private const string CAREER_BACK_ICON = "MusicLibraryIcons[Back]";

        private static string _lastCareerId;

        /// <summary>
        /// Songs picked so far for each make-your-own-setlist gig, by gig key.
        /// </summary>
        private static readonly Dictionary<string, List<CareerSongRef>> _gigPicks = new();

        /// <summary>
        /// Called from OnEnable when the library is opened in career mode.
        /// Puts the menu back on the career the player was last in.
        /// </summary>
        private void EnterCareerModeOnEnable()
        {
            if (CareerManager.Careers.Count == 0)
            {
                CareerManager.ReloadCareers();
            }

            if (CareerManager.ActiveCareer is null && _lastCareerId is not null)
            {
                CareerManager.ActiveCareer = CareerManager.Careers.FirstOrDefault(c => c.Id == _lastCareerId);
            }

            SelectedPlaylist = null;
            _savedPlaylist = null;
            MenuState = CareerManager.ActiveCareer is null ? MenuState.CareerSelect : MenuState.Career;
        }

        /// <summary>
        /// The profile whose progress is shown: the first player that isn't a bot.
        /// </summary>
        private static YargProfile GetCareerProfile()
        {
            foreach (var player in PlayerContainer.Players)
            {
                if (!player.Profile.IsBot)
                {
                    return player.Profile;
                }
            }

            return null;
        }

        private List<ViewType> CreateCareerSelectViewList()
        {
            _searchField.gameObject.SetActive(false);
            var list = new List<ViewType>();

            if (CareerManager.Careers.Count == 0)
            {
                list.Add(new SortHeaderViewType("No careers found", 0, null, Array.Empty<SongEntry>()));
                list.Add(new ButtonViewType($"Add career files to: {CareerManager.CareerDirectory}", CAREER_ICON,
                    () => { }, CAREER_LOCKED_ID));
            }
            else
            {
                list.Add(new SortHeaderViewType("Choose a career", CareerManager.Careers.Count, null,
                    Array.Empty<SongEntry>()));

                var profile = GetCareerProfile();
                foreach (var career in CareerManager.Careers)
                {
                    string label = career.Name;
                    if (profile is not null)
                    {
                        var state = CareerManager.GetState(career, profile.Id, profile.CurrentDifficulty);
                        int tiersDone = state.Tiers.Count(t => t.IsComplete);
                        label += $"  ({tiersDone}/{state.Tiers.Count} tiers, {state.TotalStars} stars)";
                    }

                    var selected = career;
                    list.Add(new ButtonViewType(label, CAREER_ICON, () => EnterCareerView(selected), CAREER_SELECT_ID,
                        ShortCareerDescription(career)));
                }
            }

            list.Add(new ButtonViewType("Make careers from song folders", CAREER_ICON, () =>
            {
                if (SongContainer.Count == 0)
                {
                    ToastManager.ToastWarning("Your song library is empty. Add your songs folder in Settings > Songs and scan it first.");
                    return;
                }

                var made = CareerManager.GenerateCareersFromFolders();
                Refresh();
                if (made.Count == 0)
                {
                    ToastManager.ToastWarning("No new careers made. Careers need a folder per game with a folder per tier inside it, and existing careers are skipped.");
                }
                else
                {
                    ToastManager.ToastSuccess($"Made {made.Count} career(s): {string.Join(", ", made)}");
                }
            }, CAREER_RELOAD_ID, "One career per game folder, one tier per subfolder"));

            list.Add(new ButtonViewType("Open careers folder", CAREER_ICON, () =>
            {
                System.IO.Directory.CreateDirectory(CareerManager.CareerDirectory);
                FileExplorerHelper.OpenFolder(CareerManager.CareerDirectory);
            }, CAREER_RELOAD_ID));

            list.Add(new ButtonViewType("Reload career files", CAREER_ICON, () =>
            {
                CareerManager.ReloadCareers();
                Refresh();
                ToastManager.ToastSuccess($"Loaded {CareerManager.Careers.Count} career(s)");
            }, CAREER_RELOAD_ID));

            return list;
        }

        private List<ViewType> CreateCareerViewList()
        {
            _searchField.gameObject.SetActive(false);
            var list = new List<ViewType>();
            var career = CareerManager.ActiveCareer;
            if (career is null)
            {
                return list;
            }

            list.Add(new ButtonViewType("Back to careers", CAREER_BACK_ICON, ExitCareerView, BACK_ID));

            var profile = GetCareerProfile();
            if (profile is null)
            {
                list.Add(new SortHeaderViewType("Add a player profile to play this career", 0, null,
                    Array.Empty<SongEntry>()));
                return list;
            }

            var state = CareerManager.GetState(career, profile.Id, profile.CurrentDifficulty);
            string summary = $"{career.Name}: {profile.Name}, {profile.CurrentDifficulty} ({state.TotalStars} stars";
            if (career.FansPerStar is not null)
            {
                summary += $", {state.Fans} fans";
            }

            if (career.EarnsCash)
            {
                summary += $", ${state.Cash}";
            }

            if (career.UsesSpades)
            {
                summary += $", {state.TotalSpades} spades";
            }

            list.Add(new SortHeaderViewType(summary + ")", 0, null, Array.Empty<SongEntry>()));

            _totalSongCount = 0;
            _totalStarCount = state.TotalStars;

            foreach (var tierState in state.Tiers)
            {
                var tier = tierState.Tier;
                string header = string.IsNullOrWhiteSpace(tier.Venue) ? tier.Name : $"{tier.Name}: {tier.Venue}";
                if (tierState.IsComplete)
                {
                    header += "  (complete)";
                }
                else if (!tierState.IsUnlocked)
                {
                    header += career.UnlockStyle == CareerUnlockStyle.Stars
                        ? tier.FansToUnlock > 0
                            ? $"  (locked: needs {tier.StarsToUnlock} stars and {tier.FansToUnlock} fans)"
                            : $"  (locked: needs {tier.StarsToUnlock} stars)"
                        : "  (locked)";
                }
                else
                {
                    var progressParts = new List<string>();
                    if (tierState.Tier.Songs.Count > 0)
                    {
                        progressParts.Add($"{tierState.SongsBeaten}/{tierState.RequiredSongs} beaten");
                    }

                    if (tierState.Gigs.Count > 0)
                    {
                        progressParts.Add($"{tierState.GigsBeaten}/{tierState.RequiredGigs} gigs");
                    }

                    if (progressParts.Count > 0)
                    {
                        header += $"  ({string.Join(", ", progressParts)})";
                    }
                }

                var tierSongs = tierState.Songs
                    .Select(s => CareerManager.FindSong(s.Song))
                    .Where(s => s is not null)
                    .ToArray();
                list.Add(new SortHeaderViewType(header, tierSongs.Length, tier.Name, tierSongs));

                foreach (var songState in tierState.Songs.Where(s => !s.IsEncore))
                {
                    list.Add(CreateCareerSongView(tierState, songState));
                }

                foreach (var gigState in tierState.Gigs)
                {
                    AddCareerGig(list, career, tierState, gigState);
                }

                // The encore comes last, after the tier's songs and gigs
                foreach (var songState in tierState.Songs.Where(s => s.IsEncore))
                {
                    list.Add(CreateCareerSongView(tierState, songState));
                }
            }

            AddCareerStore(list, career, profile, state);

            return list;
        }

        private void AddCareerStore(List<ViewType> list, CareerDefinition career, YargProfile profile, CareerState state)
        {
            if (state.Store.Count == 0)
            {
                return;
            }

            var storeSongs = state.Store
                .Where(s => s.IsBought)
                .Select(s => CareerManager.FindSong(s.Item))
                .Where(s => s is not null)
                .ToArray();
            list.Add(new SortHeaderViewType($"Store: bonus songs (you have ${state.Cash})", storeSongs.Length, "Store",
                storeSongs));

            foreach (var itemState in state.Store)
            {
                var item = itemState.Item;
                if (itemState.IsBought)
                {
                    var entry = CareerManager.FindSong(item);
                    list.Add(entry is not null
                        ? new SongViewType(this, entry, "career-store")
                        : new ButtonViewType($"[Missing] {item}", CAREER_ICON,
                            () => ToastManager.ToastWarning("This song isn't in your library."), CAREER_LOCKED_ID));
                    continue;
                }

                list.Add(new ButtonViewType($"Buy for ${item.Price}: {item}", CAREER_ICON, () =>
                {
                    if (CareerManager.TryBuy(career, profile.Id, profile.CurrentDifficulty, item))
                    {
                        ToastManager.ToastSuccess($"Bought {item}!");
                        Refresh();
                    }
                    else
                    {
                        ToastManager.ToastWarning($"Not enough cash. You need ${item.Price}.");
                    }
                }, CAREER_LOCKED_ID));
            }
        }

        private void AddCareerGig(List<ViewType> list, CareerDefinition career, CareerTierState tierState,
            CareerGigState gigState)
        {
            var gig = gigState.Gig;
            string title = string.IsNullOrWhiteSpace(gig.Venue) ? gig.Name : $"{gig.Name} at {gig.Venue}";

            if (!gigState.IsUnlocked)
            {
                string reason = !tierState.IsUnlocked
                    ? "Unlock this tier first"
                    : gig.FansToUnlock > 0
                        ? $"Needs {gig.StarsToUnlock} stars and {gig.FansToUnlock} fans"
                        : $"Needs {gig.StarsToUnlock} stars";
                list.Add(new ButtonViewType($"[Locked] Gig: {title}", CAREER_ICON,
                    () => ToastManager.ToastWarning(reason), CAREER_GIG_ID));
                return;
            }

            string best = string.Empty;
            if (gigState.Result is { } result)
            {
                best = career.UsesSpades
                    ? $"  (best: {result.BestSpades} spades{(gigState.Medal == CareerMedal.None ? "" : ", " + gigState.Medal)})"
                    : $"  (best: {result.BestStars} stars)";
            }

            if (gig.Challenge != RoadChallenge.None)
            {
                var medals = gigState.MedalThresholds;
                title += $" [{CareerSpades.DisplayName(gig.Challenge)}]";
                best += $"  Gold: {medals.Gold} spades";
            }

            if (gig.Choose > 0)
            {
                AddChooseGig(list, career, gigState, title, best);
                return;
            }

            if (gig.Random > 0)
            {
                int count = Math.Min(gig.Random, gigState.Pool.Count);
                list.Add(new ButtonViewType($"Play gig: {title} ({count} random songs){best}", CAREER_ICON, () =>
                {
                    // Only pick songs that are in the library
                    var picks = gigState.Pool
                        .Where(s => CareerManager.FindSong(s) is not null)
                        .OrderBy(_ => UnityEngine.Random.value)
                        .Take(count)
                        .ToList();
                    StartCareerGig(career, gigState, picks);
                }, CAREER_GIG_ID, "Random setlist"));
                return;
            }

            list.Add(new ButtonViewType($"Play gig: {title}{best}", CAREER_ICON,
                () => StartCareerGig(career, gigState, gig.Songs), CAREER_GIG_ID,
                gig.Mystery && !gigState.IsRevealed ? "Mystery setlist" : $"{gig.Songs.Count} songs, played back-to-back"));

            for (int i = 0; i < gig.Songs.Count; i++)
            {
                var song = gig.Songs[i];
                string label = gigState.IsRevealed ? song.ToString() : "???";
                if (gigState.IsRevealed && CareerManager.FindSong(song) is null)
                {
                    label = $"[Missing] {label}";
                }

                list.Add(new ButtonViewType($"    {i + 1}. {label}", CAREER_ICON,
                    () => ToastManager.ToastWarning("Gig songs are played together. Pick \"Play gig\" above."),
                    CAREER_GIG_SONG_ID));
            }
        }

        private void AddChooseGig(List<ViewType> list, CareerDefinition career, CareerGigState gigState, string title,
            string best)
        {
            var gig = gigState.Gig;
            if (!_gigPicks.TryGetValue(gigState.Key, out var picks))
            {
                _gigPicks[gigState.Key] = picks = new List<CareerSongRef>();
            }

            // Drop picks that are no longer in the pool (for example after editing the career file)
            picks.RemoveAll(p => !gigState.Pool.Any(s => s.Key == p.Key));

            int remaining = gig.Choose - picks.Count;
            if (remaining > 0)
            {
                list.Add(new ButtonViewType($"Gig: {title}: pick {remaining} more song(s){best}", CAREER_ICON,
                    () => ToastManager.ToastWarning($"Pick {gig.Choose} songs below, then start the gig."),
                    CAREER_GIG_ID, "Make your own setlist"));
            }
            else
            {
                list.Add(new ButtonViewType($"Play gig: {title}{best}", CAREER_ICON,
                    () => StartCareerGig(career, gigState, picks.ToList()), CAREER_GIG_ID,
                    "Make your own setlist"));
            }

            if (gigState.Pool.Count == 0)
            {
                list.Add(new ButtonViewType("    No songs unlocked yet", CAREER_ICON, () => { }, CAREER_GIG_SONG_ID));
                return;
            }

            foreach (var song in gigState.Pool)
            {
                int pickIndex = picks.FindIndex(p => p.Key == song.Key);
                string mark = pickIndex >= 0 ? $"[{pickIndex + 1}]" : "[  ]";
                var picked = song;
                list.Add(new ButtonViewType($"    {mark} {song}", CAREER_ICON, () =>
                {
                    int existing = picks.FindIndex(p => p.Key == picked.Key);
                    if (existing >= 0)
                    {
                        picks.RemoveAt(existing);
                    }
                    else if (picks.Count < gig.Choose)
                    {
                        picks.Add(picked);
                    }
                    else
                    {
                        ToastManager.ToastWarning($"You've already picked {gig.Choose} songs. Pick one again to remove it.");
                        return;
                    }

                    int index = SelectedIndex;
                    Refresh();
                    SelectedIndex = index;
                }, CAREER_GIG_SONG_ID));
            }
        }

        private void StartCareerGig(CareerDefinition career, CareerGigState gigState, List<CareerSongRef> setlist)
        {
            if (PlayerContainer.Players.Count <= 0)
            {
                ToastManager.ToastWarning("Add a player before starting a gig.");
                return;
            }

            if (setlist.Count == 0)
            {
                ToastManager.ToastWarning("This gig has no songs.");
                return;
            }

            var entries = new List<SongEntry>();
            foreach (var song in setlist)
            {
                var entry = CareerManager.FindSong(song);
                if (entry is null)
                {
                    ToastManager.ToastWarning($"Can't start the gig: {song} isn't in your library.");
                    return;
                }

                entries.Add(entry);
            }

            CareerManager.StartGig(career, gigState, entries);
            _gigPicks.Remove(gigState.Key);

            ResetMainLibraryIndex();
            SetReload(MusicLibraryReloadState.Partial);

            GlobalVariables.State.PlayingAShow = true;
            GlobalVariables.State.ShowSongs = entries;
            GlobalVariables.State.CurrentSong = entries[0];
            GlobalVariables.State.ShowIndex = 0;
            MenuManager.Instance.PushMenu(MenuManager.Menu.DifficultySelect);
        }

        /// <summary>
        /// A short note for the right side of the career list. Long descriptions ran over the career names.
        /// </summary>
        private static string ShortCareerDescription(CareerDefinition career)
        {
            string description = career.Description?.Trim() ?? string.Empty;
            if (description.StartsWith("Made from a setlist", StringComparison.OrdinalIgnoreCase))
            {
                return "Setlist file";
            }

            if (description.StartsWith("Made from", StringComparison.OrdinalIgnoreCase))
            {
                return "From song folder";
            }

            return description.Length <= 30 ? description : string.Empty;
        }

        private ViewType CreateCareerSongView(CareerTierState tierState, CareerSongState songState)
        {
            string prefix = songState.IsEncore ? "Encore: " : string.Empty;

            if (!songState.IsAvailable)
            {
                string reason = songState.IsEncore && tierState.IsUnlocked
                    ? $"Beat {tierState.RequiredSongs} songs in this tier to unlock the encore"
                    : "Finish the previous tier to unlock this song";
                return new ButtonViewType($"[Locked] {prefix}{songState.Song}", CAREER_ICON,
                    () => ToastManager.ToastWarning(reason), CAREER_LOCKED_ID);
            }

            var entry = CareerManager.FindSong(songState.Song);
            if (entry is null)
            {
                string missingReason = SongContainer.Count == 0
                    ? "Your song library is empty here. Add your songs folder in Settings > Songs and scan it."
                    : "No song in your library has this name. Check the spelling against the song's name in Quickplay.";
                return new ButtonViewType($"[Missing] {prefix}{songState.Song}", CAREER_ICON,
                    () => ToastManager.ToastWarning(missingReason), CAREER_LOCKED_ID);
            }

            _totalSongCount++;
            return new SongViewType(this, entry, "career");
        }

        private void EnterCareerSelect()
        {
            CareerManager.ActiveCareer = null;
            _lastCareerId = null;
            MenuState = MenuState.CareerSelect;
            SetNavigationScheme(true);
            ClearPreview();
            SelectedIndex = 0;
            Refresh();
        }

        private void EnterCareerView(CareerDefinition career)
        {
            CareerManager.ActiveCareer = career;
            _lastCareerId = career.Id;
            MenuState = MenuState.Career;
            SetNavigationScheme(true);
            SelectedIndex = 0;
            Refresh();

            if (career.EnginePreset is not null && CareerManager.GetEnginePresetOverride() is null)
            {
                ToastManager.ToastWarning($"Engine preset '{career.EnginePreset}' wasn't found, so your profile's engine will be used.");
            }

            if (!SetIndexTo(i => i is SongViewType))
            {
                SelectedIndex = 0;
            }
        }

        private void ExitCareerView()
        {
            var lastCareer = CareerManager.ActiveCareer;
            EnterCareerSelect();
            SetIndexTo(i => i is ButtonViewType { ID: CAREER_SELECT_ID } button &&
                lastCareer is not null && button.GetPrimaryText(false).Contains(lastCareer.Name));
        }

        private void ExitCareerMode()
        {
            CareerManager.ActiveCareer = null;
            _lastCareerId = null;
            MenuState = MenuState.Library;
            ExitLibrary();
        }
    }
}
