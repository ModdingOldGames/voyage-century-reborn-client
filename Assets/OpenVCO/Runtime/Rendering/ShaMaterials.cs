// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine), src/libs/renderer/src/technique.cpp
// (technique 0 / pass 0 render states chosen by block name), GPL-3.0
using System;
using System.Collections.Generic;
using OpenVCO.Formats.Shaders;
using UnityEngine;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// Material states from the install's .sha techniques (voyage/DLL/Techniques, OpenVCO.Formats ShaLibrary): a scene
    /// model's Technic= names a block; as Storm, only technique 0 / pass 0 counts. Applied to OpenVCO/SceneUnlit:
    /// CullMode none / cw / ccw -> Cull Off / Front / Back; AlphaTestEnable + AlphaRef -> _Cutoff (AlphaTestEnable false ->
    /// no test); AlphaBlendEnable srcalpha / invsrcalpha (alpha1..9, tga, island_qing) -> alpha blending in the transparent
    /// queue, ZWriteEnable -> _ZWrite, and alpha argument tfactor -> the TextureFactor alpha (alpha5 = 0x7f = 50 %).
    /// Blocks with no states of their own (island, island_obj) keep the default cut-out material. 0.70 scenes: 180 models use
    /// alpha1..9 (light shafts, glass, haze) that were drawn as opaque cut-outs before.
    /// </summary>
    public static class ShaMaterials
    {
        static ShaLibrary _lib;
        static bool _loaded;
        static readonly Dictionary<(Material, string), Material> Cache = new Dictionary<(Material, string), Material>();

        public static ShaLibrary Library
        {
            get
            {
                if (_loaded) return _lib;
                _loaded = true;
                try
                {
                    string root = Core.ClientConfig.Current.ClientPath;
                    string dir = System.IO.Path.Combine(root ?? "", "DLL", "Techniques");
                    _lib = System.IO.Directory.Exists(dir) ? ShaLibrary.Load(dir) : null;
                    if (_lib != null) Debug.Log($"[OpenVCO] .sha techniques: {_lib.Blocks.Count} blocks from {_lib.Files.Count} files");
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] .sha techniques: " + e.Message); }
                return _lib;
            }
        }

        /// <summary>The material for a scene model's Technic (the same material when the block sets nothing it changes).</summary>
        /// <summary>QA switch (AgentBridge "sha 0|1"): off = the previous single cut-out material; next scene load.</summary>
        public static bool Enabled = true;

        public static Material ForTechnic(Material baseMat, string technic)
        {
            if (!Enabled || baseMat == null || string.IsNullOrWhiteSpace(technic)) return baseMat;
            var key = (baseMat, technic.Trim().ToLowerInvariant());
            if (Cache.TryGetValue(key, out var m)) return m;
            var s = Library?.Find(technic.Trim())?.FirstPass?.States;
            m = s == null ? baseMat : Apply(baseMat, s, technic.Trim());
            Cache[key] = m;
            return m;
        }

        static Material Apply(Material baseMat, ShaRenderStates s, string name)
        {
            bool blend = s.AlphaBlendEnable == true && Eq(s.SrcBlend, "srcalpha") && Eq(s.DestBlend, "invsrcalpha");
            bool changes = blend || s.AlphaTestEnable.HasValue || s.CullMode != null;
            if (!changes) return baseMat;
            var m = new Material(baseMat) { name = baseMat.name + " [" + name + "]" };
            if (s.CullMode != null)
                m.SetFloat("_Cull", (float)(Eq(s.CullMode, "none") ? UnityEngine.Rendering.CullMode.Off
                    : Eq(s.CullMode, "cw") ? UnityEngine.Rendering.CullMode.Front : UnityEngine.Rendering.CullMode.Back));
            if (s.AlphaTestEnable == false) m.SetFloat("_Cutoff", 0f);
            else if (s.AlphaTestEnable == true && s.AlphaRef.HasValue) m.SetFloat("_Cutoff", Mathf.Clamp01(s.AlphaRef.Value / 255f));
            if (blend)
            {
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", s.ZWriteEnable == false ? 0f : 1f);
                // see-through blocks (glass, foliage cards blended) cast no sun shadow (dynamic lighting)
                m.SetShaderPassEnabled("ShadowCaster", false);
                if (Eq(s.AlphaArg2(0), "tfactor") && s.TextureFactor.HasValue) m.SetFloat("_AlphaFactor", ((s.TextureFactor.Value >> 24) & 0xFF) / 255f);
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                m.SetOverrideTag("RenderType", "Transparent");
            }
            return m;
        }

        static bool Eq(string a, string b) => a != null && string.Equals(a.Trim(), b, StringComparison.OrdinalIgnoreCase);
    }
}
