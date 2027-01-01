using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

// The few engine and client types the checked files touch.
namespace UnityEngine
{
    public enum RuntimePlatform { OSXPlayer = 1, WindowsPlayer = 2 }

    public static class Application
    {
        public static RuntimePlatform platform = RuntimePlatform.WindowsPlayer;
        public static string persistentDataPath = "", dataPath = "";
        public static bool isEditor = true; // so that ClientArgs reads Temp/openvco-agent/args.txt
    }

    public static class Debug
    {
        public static void Log(object o) { }
        public static void LogWarning(object o) => Console.WriteLine("  warning: " + o);
    }

    /// <summary>Public fields only, like Unity's.</summary>
    public static class JsonUtility
    {
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            IncludeFields = true, WriteIndented = true,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { FieldsOnly } },
        };

        static void FieldsOnly(JsonTypeInfo t)
        {
            for (int i = t.Properties.Count - 1; i >= 0; i--)
                if (!(t.Properties[i].AttributeProvider is System.Reflection.FieldInfo f) || f.IsNotSerialized) t.Properties.RemoveAt(i);
        }

        public static string ToJson(object o, bool pretty) => JsonSerializer.Serialize(o, o.GetType(), Options);
        public static T FromJson<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
    }

    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public static class Mathf
    {
        public static float Clamp01(float v) => Math.Clamp(v, 0f, 1f);
        public static float Clamp(float v, float a, float b) => Math.Clamp(v, a, b);
        public static int Clamp(int v, int a, int b) => Math.Clamp(v, a, b);
    }
    public class MonoBehaviour { public static void DontDestroyOnLoad(object o) { } }
    public class GameObject { public GameObject(string name) { } public T AddComponent<T>() where T : new() => new T(); }
    public static class Time { public static float unscaledTime = 0f; }
    public enum RuntimeInitializeLoadType { AfterSceneLoad }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t) { } }
}

namespace OpenVCO.Net
{
    public sealed class NetSession { public static NetSession Instance = null; public OpenVCO.Client.GameClient Client = null; }
}

namespace OpenVCO.UI
{
    public static class UiData { public static bool AtSea = false; }
}
