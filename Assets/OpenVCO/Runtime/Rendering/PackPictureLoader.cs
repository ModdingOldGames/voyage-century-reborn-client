using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using GLTFast.Addons;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// Unpacks the pictures of a character pack beside the game. glTFast unpacks a picture inside a .glb on the main thread,
    /// and one of 4096 x 4096 holds the game up for about a tenth of a second. Unity unpacks beside the game only what it
    /// fetches from an address, so the picture goes through a short-lived file. Whatever fails is unpacked as before.
    /// </summary>
    sealed class PackPictureLoader : ImportAddonInstance, IDefaultImageFormatLoader
    {
        /// <summary>Below this size (bytes) a picture is unpacked at once: the detour would cost more.</summary>
        public const int Small = 64 * 1024;
        static string _folder;

        public static bool Takes(ReadOnlySpan<byte> data) => data.Length >= Small
            && (data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF || data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47);

        public override bool SupportsGltfExtension(string extensionName) => false;
        public override void Inject(GltfImportBase gltfImport) => gltfImport.AddImportAddonInstance(this);
        public override void Inject(IInstantiator instantiator) { }
        public override void Dispose() { }

        public bool IsAbleToLoad(ImageFormat format) => false; // pictures by their bytes only, see below
        public bool IsAbleToLoad(ReadOnlySpan<byte> data) => Takes(data);

        public async Task<ImageResult> LoadImage(NativeArray<byte>.ReadOnly data, bool linear, bool readable, bool generateMipMaps, CancellationToken cancellationToken)
        {
            Texture2D made = null;
            string file = null;
            try
            {
                file = Path.Combine(Folder(), Guid.NewGuid().ToString("N"));
                await Task.Run(() => { using var to = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16); to.Write(data.AsReadOnlySpan()); });
                made = await FromFile(file, linear, readable, generateMipMaps);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning("[OpenVCO] character pack picture: " + e.Message + "; unpacked at once"); }
            finally { if (file != null) _ = Task.Run(() => { try { File.Delete(file); } catch (Exception) { } }); }
            if (made == null)
            {
                await CharacterPacks.PackPace.Turn();
                made = new Texture2D(4, 4, TextureFormat.RGBA32, generateMipMaps, linear);
                if (!made.LoadImage(data.AsReadOnlySpan(), !readable)) { UnityEngine.Object.Destroy(made); return ImageResult.Null; }
            }
            return new ImageResult(made);
        }

        /// <summary>A PNG or JPEG file as a texture, unpacked beside the game; null when it cannot be read.</summary>
        public static async Task<Texture2D> FromFile(string file, bool linear, bool readable, bool mipmaps)
        {
            var how = DownloadedTextureParams.Default;
            how.readable = readable;
            how.mipmapChain = mipmaps;
            how.linearColorSpace = linear;
            using var request = new UnityWebRequest(new Uri(file).AbsoluteUri, UnityWebRequest.kHttpVerbGET, new DownloadHandlerTexture(how), null);
            var running = request.SendWebRequest();
            while (!running.isDone) await Task.Yield();
            if (request.result != UnityWebRequest.Result.Success) return null;
            await CharacterPacks.PackPace.Turn();
            float from = Time.realtimeSinceStartup;
            var made = DownloadHandlerTexture.GetContent(request);
            CharacterPacks.Slow("a picture of " + (made ? made.width + " x " + made.height : "nothing"), from);
            return made;
        }

        static string Folder()
        {
            if (_folder != null) return _folder;
            string folder = Path.Combine(Application.temporaryCachePath, "pack-pictures");
            Directory.CreateDirectory(folder);
            // left over from a game that was ended in the middle; a second game running now keeps its own
            foreach (string old in Directory.GetFiles(folder))
                if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddHours(-1))
                    try { File.Delete(old); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            return _folder = folder;
        }
    }
}
