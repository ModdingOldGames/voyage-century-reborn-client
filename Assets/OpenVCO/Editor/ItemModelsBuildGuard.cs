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
    /// 0.70 fallback, or no LICENSE.txt (docs/item-models.md).
    /// </summary>
    sealed class ItemModelsBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            string root = Path.Combine(Application.streamingAssetsPath, "ItemModels");
            var bad = ItemModelPackage.Problems(root);
            if (bad.Count > 0) throw new BuildFailedException("Assets/StreamingAssets/ItemModels cannot be released:\n" + string.Join("\n", bad));
            Debug.Log($"[OpenVCO] item models in this build: {ItemModelInfo.Scan(root).Count}");
        }
    }
}
