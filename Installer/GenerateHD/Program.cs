using System.Diagnostics;
using OpenVCO.Formats.Textures;

internal static class Program
{
    static readonly string Tools = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
    static readonly string Root = Directory.GetParent(Tools)!.FullName;
    static readonly string Data = Path.Combine(Root,"GameData");
    static readonly string Source = Path.Combine(Data,"voyage");
    static readonly string HD = Path.Combine(Data,"HD");
    static readonly string Job = Path.Combine(Data,"HD-job");
    static readonly string Log = Path.Combine(Job,"generator.log");
    static readonly string Command = Path.Combine(Job,"command");
    static readonly string Running = Path.Combine(Job,"running");
    static volatile bool stop;
    static bool paused,background,cpu;
    static int fails;
    static string Engine => cpu ? "Lanczos (CPU)" : "Real-ESRGAN (GPU)";
    static string PathFor(Texture t,string ext) => Path.Combine(HD,t.Stem+ext);

    static int Main(string[] args)
    {
        bool menu=args.Length==0;
        if(args.Contains("--help"))
        {
            Console.WriteLine("GenerateHD [--group all|ports|actors|ships|other] [--preview] [--cpu] [--limit N] [--background]");
            return 0;
        }
        try
        {
            if(!File.Exists(Path.Combine(Root,"installed.local")) || !Directory.Exists(Path.Combine(Source,"resource")))
                throw new IOException("Run setup with an English 0.70 installation first.");
            Directory.CreateDirectory(Job);
            using var guard=new FileStream(Path.Combine(Job,"lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            if(menu)
            {
                Console.WriteLine("Voyage Century Reborn - HD Texture Generator\n1 All   2 Ports   3 Characters   4 Ships   5 Other   6 Preview one   0 Exit");
                Console.Write("Select an option: ");
                string? choice=Console.ReadLine();
                if(!int.TryParse(choice,out var n) || n<1 || n>6) return 0;
                args=n==6 ? ["--preview"] : ["--group",new[]{"all","ports","actors","ships","other"}[n-1]];
            }
            background=args.Contains("--background");
            cpu=args.Contains("--cpu");
            string Arg(string key,string def) => Array.IndexOf(args,key) is int i && i>=0 ? args[i+1] : def;
            string group=Arg("--group","all");
            int limit=int.Parse(Arg("--limit",int.MaxValue.ToString()));
            if(limit<=0 || group is not ("all" or "actors" or "ships" or "ports" or "other")) throw new ArgumentException("Check --help for valid arguments.");
            Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;stop=true;};
            File.Delete(Command);
            File.WriteAllText(Running,"");
            try
            {
                using var heartbeat=new Timer(_=>{try {File.SetLastWriteTimeUtc(Running,DateTime.UtcNow);} catch(IOException){}},null,1000,2500);
                return Run(group,limit,args.Contains("--preview"));
            }
            catch(Exception e)
            {
                File.AppendAllText(Log,e.Message+Environment.NewLine);
                Status("Stopped. "+e.Message);
                return 1;
            }
            finally { File.Delete(Running); }
        }
        catch(Exception e) { Console.Error.WriteLine(e.Message);return 1; }
        finally { if(menu && !Console.IsInputRedirected){Console.WriteLine("Press Enter to close.");Console.ReadLine();} }
    }

    static void Status(string msg)
    {
        if(!background) Console.WriteLine(msg);
        string file=Path.Combine(Job,"status.txt");
        File.WriteAllText(file+".tmp",msg);
        // On Windows a reader polling the status may briefly block replacement.
        for(int attempt=0;;attempt++)
        {
            try {File.Move(file+".tmp",file,true);break;}
            catch(IOException) when(attempt<5) {Thread.Sleep(30);}
        }
    }

    static bool Continue()
    {
        do
        {
            string cmd="";
            if(!background && !Console.IsInputRedirected && Console.KeyAvailable)
                cmd=Console.ReadKey(true).Key switch {ConsoleKey.P=>"pause",ConsoleKey.R=>"resume",ConsoleKey.Q=>"stop",_=>""};
            if(File.Exists(Command))
            {
                try {cmd=File.ReadAllText(Command).Trim();if(cmd!="") File.Delete(Command);}catch(IOException){}
            }
            if(cmd=="stop") stop=true;
            if(cmd=="resume" && paused){paused=false;Status($"Running {Engine} - resuming...");}
            if(cmd=="pause") {paused=true;Status("Paused. Select Resume to continue or Stop to finish later.");}
            if(stop) return false;
            if(paused) Thread.Sleep(250);
        }while(paused);
        return true;
    }

    static int Run(string group,int limit,bool preview)
    {
        Status("Running - scanning the original textures...");
        var all=Texture.Inventory(Source,group).OrderBy(t=>t.Group=="ports"?0:1).ThenBy(t=>t.Relative,StringComparer.Ordinal).ToList();
        if(all.Count==0) throw new InvalidDataException("No matching textures in GameData/voyage.");
        var queue=preview ? all.Take(1).ToList() :
            all.Where(t=>!File.Exists(PathFor(t,".png")) && !File.Exists(PathFor(t,".dds"))).Take(limit).ToList();
        if(queue.Count==0){Status("All selected textures already exist. Enable HD textures in Settings.");return 0;}
        if(!background) Console.WriteLine("P pause, R resume, Q stop. Completed files are kept.");
        File.AppendAllText(Log,$"{DateTime.UtcNow:u} {group}, {queue.Count} pending, preview={preview}\n");
        var watch=Stopwatch.StartNew();
        int done=0;
        var manifest=Path.Combine(HD,"hd-manifest.tsv");
        var known=File.Exists(manifest) ? File.ReadLines(manifest).Select(s=>s.Split('\t')[0]).ToHashSet() : new HashSet<string>();
        var drive=new DriveInfo(Path.GetPathRoot(Data)!);
        var gpu=new Upscaler(Path.Combine(Tools,"Upscale",OperatingSystem.IsWindows()?"realesrgan-ncnn-vulkan.exe":"realesrgan-ncnn-vulkan"),Continue);
        if(!cpu && Continue())
        {
            Status("Running - checking the graphics card...");
            var trial=Directory.CreateTempSubdirectory("reborn-hd-");
            try {gpu.Check(trial.FullName);}
            catch(Exception e) {if(!stop) UseCpu(e);}
            finally {Discard(trial);}
            watch.Restart();
        }
        // Keep batches small so closing the generator loses at most one batch.
        int next=0;
        while(next<queue.Count && Continue())
        {
            if(drive.AvailableFreeSpace<1_073_741_824L) throw new IOException("Free at least 1 GB of disk space, then continue.");
            var batch=new List<(Texture t,byte[] pixels,string name)>();
            int area=0;
            while(next<queue.Count && batch.Count<8 && area<650000)
            {
                var t=queue[next++];
                try
                {
                    var src=TxTexture.Load(Path.Combine(Source,t.Relative));
                    batch.Add((t,src.DecodeRgba32(),$"{batch.Count:D3}.png"));
                    area+=t.Width*t.Height;
                }
                catch(Exception e){Failure(t,e);}
            }
            if(batch.Count==0) continue;
            var scratch=Directory.CreateTempSubdirectory("reborn-hd-");
            try
            {
                string input=scratch.CreateSubdirectory("input").FullName,output=scratch.CreateSubdirectory("output").FullName;
                if(!cpu)
                {
                    foreach(var item in batch) item.t.Prepare(Path.Combine(input,item.name),item.pixels);
                    try { gpu.Batch(input,output,batch.Select(x=>x.name)); }
                    catch(Exception e)
                    {
                        if(stop) break;
                        UseCpu(e);
                    }
                }
                foreach(var (t,pixels,name) in batch)
                {
                    if(!Continue()) break;
                    try
                    {
                        var scaled=t.Upscale(pixels,cpu?null:Path.Combine(output,name));
                        if(preview)
                        {
                            var path=Path.Combine(Job,"preview.png");
                            t.Preview(pixels,scaled,path+".tmp");
                            File.Move(path+".tmp",path,true);
                            Status($"Preview ready ({Engine}). Original left, HD right. Open GameData/HD-job/preview.png.");
                            return 0;
                        }
                        var dest=PathFor(t,".dds");
                        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                        t.Dds(scaled,dest+".partial");
                        if(known.Add(t.Stem)) File.AppendAllText(manifest,t.Stem+"\t070\n");
                        File.Move(dest+".partial",dest);
                        if(++done==1) File.WriteAllText(Path.Combine(Job,"enable-next-start"),"");
                        if(done==1 || done%5==0 || next==queue.Count)
                        {
                            var left=TimeSpan.FromSeconds(watch.Elapsed.TotalSeconds*(queue.Count-done-fails)/done);
                            Status($"Running {Engine} - {group}: {done}/{queue.Count} ({100*done/queue.Count}%). About {Math.Ceiling(left.TotalMinutes)} min left. {fails} failed.");
                        }
                    }
                    catch(Exception e){Failure(t,e);}
                }
            }
            finally {Discard(scratch);}
        }
        string message=$"{(stop?"Stopped":"Finished")} - {Engine}. {done} written, {fails} failed. "+
            (fails>0?"See GameData/HD-job/generator.log and retry.":stop?"Start again to continue.":"Restart the game to see the results.");
        Status(message);
        File.AppendAllText(Log,message+"\n");
        return fails>0?1:stop?2:0;
    }

    static void Failure(Texture t,Exception e)
    {
        File.AppendAllText(Log,t.Relative+" - "+e.Message+"\n");
        if(++fails>=6) throw new IOException("Multiple conversion errors. See GameData/HD-job/generator.log.",e);
    }

    static void UseCpu(Exception e)
    {
        cpu=true;
        File.AppendAllText(Log,"GPU unavailable, using Lanczos. "+e.Message+"\n");
        Status("Running - GPU unavailable. Continuing with Lanczos on CPU.");
    }

    static void Discard(DirectoryInfo folder)
    {
        // An upscaler that hangs in the driver can keep its files open. Leave them to Windows' temp cleanup then.
        try {folder.Delete(true);} catch(Exception e) when(e is IOException or UnauthorizedAccessException) {File.AppendAllText(Log,"Left behind: "+folder.FullName+"\n");}
    }
}
