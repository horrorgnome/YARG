using System.Collections.Generic;
using System.Linq;
using YARG.Core.Game;

namespace YARG.Settings.Customization
{
    /// <summary>
    /// Built-in engine presets for older Guitar Hero games, on top of YARG.Core's defaults
    /// (which already include "GH2").
    /// </summary>
    /// <remarks>
    /// Rock Band careers can use YARG's "Default" preset: YARG's default rules
    /// (overdrive can be earned while active, 6x bass, its star cutoffs) follow Rock Band.
    /// </remarks>
    public static class ClassicEnginePresets
    {
        /// <summary>
        /// Guitar Hero (2005). Same as GH2, except the 5-star cutoff is 3.0x the 1x base score
        /// instead of 2.8x, and each extra "star" after that is +1.0x.
        /// Unverified: the hit window is assumed to match GH2's.
        /// </summary>
        public static readonly EnginePreset GuitarHero1 = CreateFromGh2("GH1", new[] { 0f, 0f, 1.0f, 2.0f, 3.0f, 4.0f });

        /// <summary>
        /// Guitar Hero III. Same star cutoffs as GH2 (3, 4 and 5 stars at 1.0x, 2.0x and 2.8x).
        /// GH3's tap notes come from the charts themselves.
        /// Unverified: the hit window is assumed to match GH2's.
        /// </summary>
        public static readonly EnginePreset GuitarHero3 = CreateFromGh2("GH3", new[] { 0f, 0f, 1.0f, 2.0f, 2.8f, 3.6f });

        public static readonly IReadOnlyList<EnginePreset> All = new[]
        {
            GuitarHero1,
            GuitarHero3,
        };

        /// <summary>
        /// Every preset that only changes five-fret guitar and bass.
        /// </summary>
        public static readonly IReadOnlyList<EnginePreset> GuitarOnly = new[]
        {
            EnginePreset.GuitarHero2,
            GuitarHero1,
            GuitarHero3,
        };

        /// <summary>
        /// YARG.Core's default presets followed by the ones above, in the order shown in menus.
        /// </summary>
        public static readonly IReadOnlyList<EnginePreset> AllDefaults = EnginePreset.Defaults.Concat(All).ToList();

        private static EnginePreset CreateFromGh2(string name, float[] starThresholds)
        {
            var preset = new EnginePreset(name, true)
            {
                FiveFretGuitar = EnginePreset.GuitarHero2.FiveFretGuitar.Copy(),
            };
            preset.FiveFretGuitar.StarMultiplierThresholds = starThresholds;
            return preset;
        }
    }
}
