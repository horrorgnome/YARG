using System;
using System.Collections.Generic;
using System.Linq;
using YARG.Core;
using YARG.Core.Engine;
using YARG.Core.Game;

namespace YARG.Settings.Customization
{
    /// <summary>
    /// Built-in engine presets that copy the scoring rules of older rhythm games, one per game.
    /// Each covers every instrument that game had. YARG.Core already includes "GH2".
    /// </summary>
    /// <remarks>
    /// All star cutoffs here are multiples of the score you'd get hitting every note at a 1x
    /// multiplier (<see cref="StarThresholdBasis.UnmultipliedScore"/>), which is how both
    /// Guitar Hero and Rock Band defined them. The 6th value is the gold star cutoff.
    /// </remarks>
    public static class ClassicEnginePresets
    {
        // Guitar Hero cutoffs: finishing gives 3 stars, then 4 at 2.0x, 5 at 2.8x (GH1: 3.0x).
        // The last value is the community "6 star" cutoff, shown as gold stars.
        private static readonly float[] GH_STARS = { 0f, 0f, 1.0f, 2.0f, 2.8f, 3.6f };
        private static readonly float[] GH1_STARS = { 0f, 0f, 1.0f, 2.0f, 3.0f, 4.0f };

        // Rock Band cutoffs, read from Rock Band 3's files. Rock Band 1, 2 and 4 are assumed
        // to use the same ones (unverified).
        private static readonly float[] RB_GUITAR_STARS = { 0.21f, 0.46f, 0.77f, 1.85f, 3.08f, 4.52f };
        private static readonly float[] RB_BASS_STARS = { 0.21f, 0.50f, 0.90f, 2.77f, 4.62f, 6.78f };
        private static readonly float[] RB_DRUMS_STARS = { 0.21f, 0.46f, 0.77f, 1.85f, 3.08f, 4.29f };
        private static readonly float[] RB_VOCALS_STARS = { 0.21f, 0.46f, 0.77f, 1.85f, 3.08f, 4.18f };

        // Classic cutoffs don't add anything for solos
        private static float[] NoSoloStars => new float[6];

        /// <summary>
        /// Guitar Hero (2005): guitar and bass only. Same as GH2 except the 5-star cutoff
        /// is 3.0x and each extra star after that is +1.0x.
        /// Unverified: hit window assumed to match GH2's (+/- 100 ms).
        /// </summary>
        public static readonly EnginePreset GuitarHero1 = CreateGuitarHero("GH1", GH1_STARS);

        /// <summary>
        /// Guitar Hero III: guitar and bass only. Same cutoffs as GH2.
        /// Unverified: hit window assumed to match GH2's.
        /// </summary>
        public static readonly EnginePreset GuitarHero3 = CreateGuitarHero("GH3", GH_STARS);

        /// <summary>
        /// Guitar Hero World Tour: guitar, bass, drums and vocals. Every instrument tops out at 4x.
        /// Unlike GH1 to GH3, star power can be earned while it's active.
        /// Unverified: star cutoffs and hit window assumed to match GH3's.
        /// </summary>
        public static readonly EnginePreset GuitarHeroWorldTour = CreateWorldTour();

        public static readonly EnginePreset RockBand1 = CreateRockBand("RB1");
        public static readonly EnginePreset RockBand2 = CreateRockBand("RB2");
        public static readonly EnginePreset RockBand3 = CreateRockBand("RB3");
        public static readonly EnginePreset RockBand4 = CreateRockBand("RB4");

        /// <summary>
        /// The presets added by this class, in menu order.
        /// </summary>
        public static readonly IReadOnlyList<EnginePreset> All = new[]
        {
            GuitarHero1,
            GuitarHero3,
            GuitarHeroWorldTour,
            RockBand1,
            RockBand2,
            RockBand3,
            RockBand4,
        };

        /// <summary>
        /// Every per-game preset, including YARG.Core's GH2.
        /// </summary>
        public static readonly IReadOnlyList<EnginePreset> PerGame = new[] { EnginePreset.GuitarHero2 }.Concat(All).ToList();

        /// <summary>
        /// YARG.Core's default presets followed by the ones above, in the order shown in menus.
        /// </summary>
        public static readonly IReadOnlyList<EnginePreset> AllDefaults = EnginePreset.Defaults.Concat(All).ToList();

        /// <summary>
        /// Whether the preset with this id is one of the per-game presets.
        /// </summary>
        public static bool IsPerGame(Guid presetId) => PerGame.Any(p => p.Id == presetId);

        /// <summary>
        /// Whether the game a per-game preset copies had this instrument.
        /// Other presets are always allowed.
        /// </summary>
        public static bool SupportsMode(EnginePreset preset, GameMode mode)
        {
            if (preset.Id == EnginePreset.GuitarHero2.Id || preset.Id == GuitarHero1.Id || preset.Id == GuitarHero3.Id)
            {
                return mode == GameMode.FiveFretGuitar;
            }

            if (preset.Id == GuitarHeroWorldTour.Id)
            {
                return mode is GameMode.FiveFretGuitar or GameMode.FiveLaneDrums or GameMode.FourLaneDrums or GameMode.Vocals;
            }

            if (preset.Id == RockBand1.Id || preset.Id == RockBand2.Id)
            {
                return mode is GameMode.FiveFretGuitar or GameMode.FourLaneDrums or GameMode.Vocals;
            }

            if (preset.Id == RockBand3.Id || preset.Id == RockBand4.Id)
            {
                // RB4 dropped keys, but the preset still works for them
                return mode is GameMode.FiveFretGuitar or GameMode.FourLaneDrums or GameMode.Vocals or GameMode.ProKeys;
            }

            return true;
        }

        private static EnginePreset CreateGuitarHero(string name, float[] starThresholds)
        {
            var preset = new EnginePreset(name, true)
            {
                FiveFretGuitar = EnginePreset.GuitarHero2.FiveFretGuitar.Copy(),
            };
            preset.FiveFretGuitar.StarMultiplierThresholds = (float[]) starThresholds.Clone();
            return preset;
        }

        private static EnginePreset CreateWorldTour()
        {
            var preset = CreateGuitarHero("GHWT", GH_STARS);

            // World Tour let you earn star power while it was active
            preset.FiveFretGuitar.NoStarPowerOverlap = false;

            var drums = preset.Drums;
            drums.NoStarPowerOverlap = false;
            drums.EnableLanes = false; // no drum roll lanes
            drums.CymbalActivation = true; // no drum fills: hit two cymbals together for star power
            drums.MaxMultiplier = EnginePreset.DEFAULT_MAX_MULTIPLIER;
            drums.StarThresholdBasis = StarThresholdBasis.UnmultipliedScore;
            drums.StarMultiplierThresholds = (float[]) GH_STARS.Clone();
            drums.SoloBonusStarMultiplierThresholds = NoSoloStars;
            drums.HitWindow = EnginePreset.GuitarHero2.FiveFretGuitar.HitWindow.Copy();

            var vocals = preset.Vocals;
            vocals.MaxMultiplier = EnginePreset.DEFAULT_MAX_MULTIPLIER;
            vocals.StarThresholdBasis = StarThresholdBasis.UnmultipliedScore;
            vocals.StarMultiplierThresholds = (float[]) GH_STARS.Clone();
            vocals.SoloBonusStarMultiplierThresholds = NoSoloStars;

            return preset;
        }

        /// <summary>
        /// Rock Band rules: 4x guitar, drums, vocals and keys; 6x bass; overdrive can be
        /// earned while active; drum fills and trill/roll lanes. Hit windows stay at YARG's
        /// defaults, which are modelled on Rock Band.
        /// </summary>
        private static EnginePreset CreateRockBand(string name)
        {
            var preset = new EnginePreset(name, true);

            var guitar = preset.FiveFretGuitar;
            guitar.MaxMultiplier = EnginePreset.DEFAULT_MAX_MULTIPLIER;
            guitar.BassMaxMultiplier = EnginePreset.BASS_MAX_MULTIPLIER;
            guitar.StarThresholdBasis = StarThresholdBasis.UnmultipliedScore;
            guitar.StarMultiplierThresholds = (float[]) RB_GUITAR_STARS.Clone();
            guitar.BassStarMultiplierThresholds = (float[]) RB_BASS_STARS.Clone();
            guitar.SoloBonusStarMultiplierThresholds = NoSoloStars;

            var drums = preset.Drums;
            drums.StarThresholdBasis = StarThresholdBasis.UnmultipliedScore;
            drums.StarMultiplierThresholds = (float[]) RB_DRUMS_STARS.Clone();
            // Pro Drums (cymbals) arrived in Rock Band 3
            drums.NoProCymbals = name is "RB1" or "RB2";
            drums.SoloBonusStarMultiplierThresholds = NoSoloStars;

            var vocals = preset.Vocals;
            vocals.StarThresholdBasis = StarThresholdBasis.UnmultipliedScore;
            vocals.StarMultiplierThresholds = (float[]) RB_VOCALS_STARS.Clone();
            vocals.SoloBonusStarMultiplierThresholds = NoSoloStars;

            var keys = preset.ProKeys;
            keys.StarThresholdBasis = StarThresholdBasis.UnmultipliedScore;
            keys.StarMultiplierThresholds = (float[]) RB_GUITAR_STARS.Clone();
            keys.SoloBonusStarMultiplierThresholds = NoSoloStars;

            return preset;
        }
    }
}
