using System.IO;
using OpenVCO.ItemModels;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace OpenVCO.EditorTools
{
    /// <summary>
    /// Every player ships Assets/StreamingAssets/ItemModels as it is, so a build stops when that folder holds anything but our
    /// own finished models: a 0.70 or BBO file (or an export of one), a test model, a model without licence, provenance or
    /// 0.70 fallback, or no LICENSE.txt (docs/item-models.md). The same for our own rooms in StreamingAssets/Rooms.
    /// </summary>
    sealed class ItemModelsBuildGuard : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        /// <summary>The finished build carries the texture packs only: its copy of the models loses the PNGs.</summary>
        public void OnPostprocessBuild(BuildReport report)
        {
            string exe = report.summary.outputPath;
            // macOS builds a bundle: OpenVCO2007.app/Contents/Resources/Data, not OpenVCO2007_Data
            string data = Path.GetExtension(exe) == ".app" ? Path.Combine(exe, "Contents", "Resources", "Data") : Path.Combine(Path.GetDirectoryName(exe) ?? "", Path.GetFileNameWithoutExtension(exe) + "_Data");
            string root = Path.Combine(data, "StreamingAssets", "ItemModels");
            if (!Directory.Exists(root)) throw new BuildFailedException("item models: no " + root + ", so its PNGs would stay in the build");
            long saved = TexturePack.Slim(root);
            var bad = ItemModelPackage.Problems(root);
            if (bad.Count > 0) throw new BuildFailedException("the build's item models are damaged:\n" + string.Join("\n", bad));
            string roomsRoot = Path.Combine(Path.GetDirectoryName(root), "Rooms");
            if (Directory.Exists(roomsRoot))
            {
                saved += SharedPictures.Slim(roomsRoot);
                var rooms = OpenVCO.Rooms.RoomPackage.Problems(roomsRoot);
                if (rooms.Count > 0) throw new BuildFailedException("the build's rooms are damaged:\n" + string.Join("\n", rooms));
            }
            Debug.Log($"[OpenVCO] item models and rooms: {saved / 1000000} MB of PNGs taken out of the build");
        }

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            string root = Path.Combine(Application.streamingAssetsPath, "ItemModels");
            var bad = ItemModelPackage.Problems(root);
            if (bad.Count > 0) throw new BuildFailedException("Assets/StreamingAssets/ItemModels cannot be released:\n" + string.Join("\n", bad));
            var rooms = OpenVCO.Rooms.RoomPackage.Problems(Path.Combine(Application.streamingAssetsPath, "Rooms"));
            if (rooms.Count > 0) throw new BuildFailedException("Assets/StreamingAssets/Rooms cannot be released:\n" + string.Join("\n", rooms));
            Debug.Log($"[OpenVCO] item models in this build: {ItemModelInfo.Scan(root).Count}");
        }
    }
}
