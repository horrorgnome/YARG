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

        private const string CAREER_ICON = "MusicLibraryIcons[Playlists]";
        private const string CAREER_BACK_ICON = "MusicLibraryIcons[Back]";

        private static string _lastCareerId;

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
                        career.Description ?? string.Empty));
                }
            }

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

            if (career.CashPerStar is not null)
            {
                summary += $", ${state.Cash}";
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
                    header += $"  ({tierState.SongsBeaten}/{tierState.RequiredSongs} beaten)";
                }

                var tierSongs = tierState.Songs
                    .Select(s => CareerManager.FindSong(s.Song))
                    .Where(s => s is not null)
                    .ToArray();
                list.Add(new SortHeaderViewType(header, tierSongs.Length, tier.Name, tierSongs));

                foreach (var songState in tierState.Songs)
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
