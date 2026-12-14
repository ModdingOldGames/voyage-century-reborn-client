using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using OpenVCO.Formats.Textures;
using StbImageSharp;
using StbImageWriteSharp;

record Texture(string Relative, string Group, bool Tile, int Width, int Height)
{
    public const int Border = 16;
    public string Stem => Relative[..^3];
    public int W => Math.Min(2048, Width * 2);
    public int H => Math.Min(2048, Height * 2);

    public static IEnumerable<Texture> Inventory(string root, string group)
    {
        var opt = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root,"resource"), "*", opt))
        {
            if (!file.EndsWith(".tx",StringComparison.OrdinalIgnoreCase)) continue;
            var rel = Path.GetRelativePath(root,file).Replace('\\','/');
            var key = rel.ToLowerInvariant();
            if (key.StartsWith("resource/textures/interface") || key.StartsWith("resource/textures/prop") ||
                key.StartsWith("resource/ui") || new[]{"font","cursor","mouse"}.Any(Path.GetFileName(key).Contains)) continue;
            bool tile = key.StartsWith("resource/textures/scene/") || key.StartsWith("resource/models/scene/");
            string category = tile ? "ports" : key.StartsWith("resource/textures/object/actor/") ? "actors" :
                new[]{"ship","flags","sails"}.Any(s => key.StartsWith($"resource/textures/object/{s}/")) ? "ships" : "other";
            if (group != "all" && category != group) continue;
            using var reader = new BinaryReader(File.OpenRead(file));
            if (reader.BaseStream.Length < 24 || (reader.ReadUInt32() & TxTexture.CubeMapFlag) != 0) continue;
            int w = reader.ReadInt32(), h = reader.ReadInt32();
            if (Math.Min(w,h) < 16 || Math.Max(w,h) >= 2048) continue;
            yield return new Texture(rel, category, tile, w, h);
        }
    }

    public static void Png(string file, byte[] rgba, int w, int h)
    {
        using var s = File.Create(file);
        new ImageWriter().WritePng(rgba,w,h,StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha,s);
    }

    // Repeat across terrain UV seams and mirror edges on atlases. Do not feed
    // transparency to the RGB network. Preserve the original mask separately.
    public void Prepare(string file, byte[] source)
    {
        int pad = Border, w = Width + 2*pad, h = Height + 2*pad;
        var pixels = new byte[w*h*3];
        for (int y=0;y<h;y++)
        for (int x=0;x<w;x++)
        {
            int from = 4*(Edge(y-pad,Height,Tile)*Width + Edge(x-pad,Width,Tile));
            int to = (y*w+x)*3;
            pixels[to]=source[from]; pixels[to+1]=source[from+1]; pixels[to+2]=source[from+2];
        }
        using var s = File.Create(file);
        new ImageWriter().WritePng(pixels,w,h,StbImageWriteSharp.ColorComponents.RedGreenBlue,s);
    }

    static int Edge(int i,int n,bool tile) =>
        tile ? (i%n+n)%n : i<0 ? -i : i>=n ? 2*n-2-i : i;

    // Separable Lanczos-3, including the low pass for reducing 4x model output to 2x.
    static (int i, float k)[][] Taps(int src, int dst, int pad, bool tile)
    {
        var result = new (int,float)[dst][];
        double step = (double)src/dst, stretch=Math.Max(1,step);
        static double Sinc(double x) => Math.Abs(x)<1e-8 ? 1 : Math.Sin(Math.PI*x)/(Math.PI*x);
        for (int j=0;j<dst;j++)
        {
            double at=(j+.5)*step-.5;
            var row = new List<(int i, double v)>();
            for(int i=(int)Math.Ceiling(at-3*stretch);i<=at+3*stretch;i++)
            {
                double d=(at-i)/stretch;
                row.Add((pad>0 ? i+pad : Edge(i,src,tile),Sinc(d)*Sinc(d/3)));
            }
            double sum=row.Sum(x=>x.v);
            result[j]=row.Select(x=>(x.i,(float)(x.v/sum))).ToArray();
        }
        return result;
    }

    void Resize(byte[] src,int factor,int first,int end,byte[] dest)
    {
        int pad=factor==4 ? 4*Border : 0, stride=Width*factor+pad*2;
        var xs=Taps(Width*factor,W,pad,Tile);
        var ys=Taps(Height*factor,H,pad,Tile);
        // Keep only the rows needed for one vertical filter window.
        var cache = new float[ys.Max(row=>row.Length)+1][];
        var keys = Enumerable.Repeat(-1,cache.Length).ToArray();
        var sum = new float[4*W];
        for (int y=0;y<H;y++)
        {
            Array.Clear(sum);
            foreach (var (sy,wy) in ys[y])
            {
                int slot=sy%cache.Length;
                var row=cache[slot] ??= new float[4*W];
                if(keys[slot]!=sy)
                {
                    keys[slot]=sy;
                    Array.Clear(row);
                    for(int x=0;x<W;x++)
                    foreach (var (sx,wx) in xs[x])
                    {
                        int k=4*(sy*stride+sx);
                        for (int c=first;c<end;c++) row[4*x+c]+=src[k+c]*wx;
                    }
                }
                for(int j=0;j<row.Length;j++) sum[j]+=row[j]*wy;
            }
            for(int x=0;x<W;x++)
            for(int c=first;c<end;c++)
                dest[4*(y*W+x)+c]=(byte)Math.Clamp((int)(sum[4*x+c]+.5f),0,255);
        }
    }

    public byte[] Upscale(byte[] source,string? result)
    {
        var scaled=new byte[W*H*4];
        if(result==null) Resize(source,1,0,4,scaled);
        else
        {
            using var s=File.OpenRead(result);
            var ai=ImageResult.FromStream(s,StbImageSharp.ColorComponents.RedGreenBlueAlpha);
            if(ai.Width!=(Width+2*Border)*4 || ai.Height!=(Height+2*Border)*4)
                throw new InvalidDataException("Unexpected GPU output size.");
            Resize(ai.Data,4,0,3,scaled);
            Resize(source,1,3,4,scaled);
        }
        return scaled;
    }

    public void Preview(byte[] src,byte[] rgba,string file)
    {
        var both=new byte[8*W*H];
        for(int y=0;y<H;y++)
        for(int x=0;x<W;x++)
        {
            int i=4*(2*W*y+x);
            Buffer.BlockCopy(src,4*((y/2)*Width+x/2),both,i,4);
            Buffer.BlockCopy(rgba,4*(W*y+x),both,i+4*W,4);
        }
        Png(file,both,W*2,H);
    }

    public void Dds(byte[] rgba,string file)
    {
        bool alpha=false;
        for(int i=3;i<rgba.Length;i+=4) if (rgba[i]!=255) { alpha=true; break; }
        // Unity LoadRawTextureData uses the bottom scanline first.
        var flipped=new byte[rgba.Length];
        for(int y=0;y<H;y++) Buffer.BlockCopy(rgba,y*4*W,flipped,(H-1-y)*4*W,4*W);
        var encoder=new BcEncoder(alpha ? CompressionFormat.Bc3 : CompressionFormat.Bc1);
        encoder.OutputOptions.FileFormat=OutputFileFormat.Dds;
        encoder.OutputOptions.GenerateMipMaps=true;
        encoder.OutputOptions.Quality=CompressionQuality.Balanced;
        encoder.Options.TaskCount=Math.Clamp(Environment.ProcessorCount/2,1,8);
        using var s=File.Create(file);
        encoder.EncodeToStream(flipped,W,H,PixelFormat.Rgba32,s);
    }
}
