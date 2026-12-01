using System;
using System.Linq;

namespace KIViewer
{
    internal static class StageMusic
    {
        // Arcade stage music tables: the first command is the main fight theme;
        // the following commands in audioStages are finish/transition stings.
        // Gold: sequence requested at 8004AB7B in each original stage entry state.
        static readonly int[][] Commands = {
            new[] {0x0a,0x27,0x0f,0x01,0x27,0x24,0x42,0x2c,0x14,0x2c,0x1e,0x1e,0x12,0x18,0x18,0x46},
            new[] {0x177e,0x1772,0,0x1775,0x1784,0x177b,0x178a,0x1781,0x1787,0x1799,0x1778,0x1792,0x1778,0,0,0x178f},
            new[] {0x1b,0x12,0x15,0x0e,0x1e,0x01,0x04,0x0a,0x18,0x07,0x21,0x26,0x29}
        };

        internal static Asset Resolve(int game, Asset stage, Asset[] catalog) {
            if (stage == null || stage.stage == null || game < 0 || game >= Commands.Length) return null;
            int index = stage.stage.index;
            if (index < 0 || index >= Commands[game].Length || Commands[game][index] == 0) return null;
            string id = game == 2 ? "gold-music-" + Commands[game][index].ToString("x2") :
                "dcs-" + Commands[game][index].ToString("x4");
            return catalog.FirstOrDefault(asset => asset.category == "Audio & BGM" && asset.id == id && !String.IsNullOrEmpty(asset.audio));
        }

        internal static void TagGoldStages(Asset[] catalog) {
            foreach (var stage in catalog.Where(asset => asset.stage != null)) {
                var track = Resolve(2, stage, catalog);
                if (track != null) track.audioStages = track.audioStages.Concat(new[] {stage.name}).Distinct().ToArray();
            }
        }
    }
}
