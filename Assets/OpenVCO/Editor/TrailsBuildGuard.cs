using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace OpenVCO.EditorTools
{
    /// <summary>
    /// The map files of the land expeditions (StreamingAssets/Trails/*.trail) are not in git, so a fresh checkout has none.
    /// A build stops when they are not exactly the rooms the server lists. The list trail-rooms.txt beside this file is
    /// written by the server's tools/sync-unity.sh from data/trails.
    /// </summary>
    sealed class TrailsBuildGuard : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        const string RoomList = "Assets/OpenVCO/Editor/trail-rooms.txt";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report) => Check(Path.Combine(Application.streamingAssetsPath, "Trails"));

        public void OnPostprocessBuild(BuildReport report)
        {
            string exe = report.summary.outputPath;
            string data = Path.GetExtension(exe) == ".app" ? Path.Combine(exe, "Contents", "Resources", "Data") : Path.Combine(Path.GetDirectoryName(exe) ?? "", Path.GetFileNameWithoutExtension(exe) + "_Data");
            Check(Path.Combine(data, "StreamingAssets", "Trails"));
        }

        static void Check(string folder)
        {
            if (!File.Exists(RoomList)) throw new BuildFailedException("map files: no " + RoomList + ". Run tools/sync-unity.sh of the server.");
            var rooms = new HashSet<string>(File.ReadAllLines(RoomList).Select(l => l.Trim()).Where(l => l.Length > 0), StringComparer.Ordinal);
            var files = new HashSet<string>(Directory.Exists(folder) ? Directory.GetFiles(folder, "*.trail").Select(Path.GetFileNameWithoutExtension) : Enumerable.Empty<string>(), StringComparer.Ordinal);
            var missing = rooms.Where(r => !files.Contains(r)).OrderBy(r => r, StringComparer.Ordinal).ToList();
            var extra = files.Where(f => !rooms.Contains(f)).OrderBy(f => f, StringComparer.Ordinal).ToList();
            if (rooms.Count == 0 || missing.Count > 0 || extra.Count > 0)
                throw new BuildFailedException($"map files: the server lists {rooms.Count} rooms, {folder} holds {files.Count} map files. "
                    + $"Missing {missing.Count}: {Some(missing)}. Not on the server's list {extra.Count}: {Some(extra)}. "
                    + "They are not in git. Make them with the server's tools/OpenVCO.Trails or copy the finished folder (docs/proprietary-assets.md).");
            Debug.Log($"[OpenVCO] map files of the expeditions: {files.Count}, as many as the server lists");
        }

        static string Some(List<string> names) => names.Count == 0 ? "none" : string.Join(", ", names.Take(10)) + (names.Count > 10 ? ", ..." : "");
    }
}
