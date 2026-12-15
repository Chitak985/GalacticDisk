using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GalacticDisk
{
    public sealed class GalacticDiskCacheSettings
    {
        public int maxDiskMiB=4096;
        public bool pruneOnStartup=true;
        public bool backgroundLoading=false;
        public bool backgroundTypedParsing=false;
        public bool backgroundColdGeneration=false;
        public bool scheduleTextureUploads=false;
        public bool backgroundCacheWrites=false;
        public bool overlapCacheWrites=false;
        public bool splitUploadStages=false;
        public int prefetchMiB=512;
        public bool preloadV3AtStartup=true;
        public int startupWorkers=2,startupWorkingMiB=1024,startupGpuMiB=768;
        public float uploadBudgetMilliseconds=4;
    }
    internal static class DiskCachePolicy
    {
        internal const string NodeName="GalacticDiskCacheSettings";
        internal static GalacticDiskCacheSettings Settings=new GalacticDiskCacheSettings();
        internal static long EvictedBytes;
        internal static int EvictedFiles;
        private static long pendingBytes;
        private static DateTime lastPrune=DateTime.MinValue;
        private static long knownBytes=-1;
        private static string knownRoot;
        internal static void Configure(ConfigNode[] nodes)
        {
            try
            {
                var settings=new GalacticDiskCacheSettings();
                if(nodes.Length>1)throw new ArgumentException("Use one GalacticDiskCacheSettings node.");
                if(nodes.Length==1){PhysicalSchema.Children(nodes[0]);PhysicalSchema.Read(nodes[0],settings);}
                if(settings.maxDiskMiB<0||settings.maxDiskMiB>1048576)throw new ArgumentException("maxDiskMiB must be 0 (unlimited) or 1..1048576.");
                if(settings.prefetchMiB<0||settings.prefetchMiB>4096)throw new ArgumentException("prefetchMiB must be between 0 and 4096; 0 disables read-ahead.");
                if(settings.startupWorkers<1||settings.startupWorkers>8||settings.startupWorkingMiB<64||settings.startupWorkingMiB>4096||settings.startupGpuMiB<0||settings.startupGpuMiB>8192)throw new ArgumentException("Startup workers must be 1..8, working memory 64..4096 MiB and GPU warm cache 0..8192 MiB.");
                if(!PhysicalBakeStore.Finite(settings.uploadBudgetMilliseconds)||settings.uploadBudgetMilliseconds<=0||settings.uploadBudgetMilliseconds>1000)throw new ArgumentException("uploadBudgetMilliseconds must be finite and greater than 0, up to 1000.");
                Settings=settings;pendingBytes=0;if(settings.pruneOnStartup)Prune(null,true);
            }
            catch(Exception e){Settings=new GalacticDiskCacheSettings();Debug.LogWarning("[GalacticDisk] Invalid cache settings: "+e.Message+" Using defaults.");}
        }
        internal static bool Fits(long bytes){return Settings.maxDiskMiB==0||bytes<=(long)Settings.maxDiskMiB*1048576;}
        internal static void Published(string path,long bytes,long replaced=0){pendingBytes+=bytes;if(knownRoot==Path.GetFullPath(PhysicalBakeStore.Root)&&knownBytes>=0)knownBytes+=bytes-replaced;Prune(path,Settings.maxDiskMiB>0&&knownBytes>(long)Settings.maxDiskMiB*1048576);}
        internal static void Touch(string path)
        {
            try{if(DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromMinutes(1))File.SetLastWriteTimeUtc(path,DateTime.UtcNow);}catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        internal static void Prune(string protect,bool force)
        {
            string currentRoot=Path.GetFullPath(PhysicalBakeStore.Root);if(knownRoot!=currentRoot)force=true;
            if(!force&&pendingBytes<8*1048576&&DateTime.UtcNow-lastPrune<TimeSpan.FromSeconds(10))return;
            lastPrune=DateTime.UtcNow;pendingBytes=0;
            try
            {
                string root=Path.GetFullPath(PhysicalBakeStore.Root);if(!Directory.Exists(root))return;
                var files=new List<FileInfo>();long total=0;
                foreach(string candidate in Directory.GetFiles(root))
                {
                    var file=new FileInfo(candidate);if(!Owned(root,file.FullName))continue;
                    if(Completed(file.Name)){total+=ChunkedFile.StoredLength(file.FullName);files.Add(file);}
                    else if(Temporary(file.Name)&&DateTime.UtcNow-file.LastWriteTimeUtc>TimeSpan.FromDays(1))Delete(root,file);
                    else if(DateTime.UtcNow-file.LastWriteTimeUtc>TimeSpan.FromDays(1))
                    {
                        string parent=PartParent(file.Name);if(parent!=null&&!ChunkedFile.IsReferencedPart(file.FullName,Path.Combine(root,parent)))Delete(root,file);
                    }
                }
                knownRoot=root;knownBytes=total;if(Settings.maxDiskMiB==0)return;long limit=(long)Settings.maxDiskMiB*1048576;
                files.Sort((a,b)=>{int c=a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc);return c==0?StringComparer.Ordinal.Compare(a.Name,b.Name):c;});
                foreach(var file in files){if(total<=limit)break;if(string.Equals(protect,file.FullName,StringComparison.OrdinalIgnoreCase))continue;long length=ChunkedFile.StoredLength(file.FullName);if(Delete(root,file))total-=length;}
                knownBytes=total;
            }
            catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        private static bool Delete(string root,FileInfo file)
        {
            try{if(!Owned(root,file.FullName))return false;long length=ChunkedFile.StoredLength(file.FullName);ChunkedFile.Delete(file.FullName);EvictedFiles++;EvictedBytes+=length;return true;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}catch(System.Security.SecurityException){return false;}
        }
        private static bool Owned(string root,string file){return Path.GetFullPath(file).StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&string.Equals(Path.GetDirectoryName(Path.GetFullPath(file)),root,StringComparison.OrdinalIgnoreCase);}
        private static bool Hex(string text,int count){if(text.Length!=count)return false;foreach(char c in text)if(!((c>='0'&&c<='9')||(c>='a'&&c<='f')||(c>='A'&&c<='F')))return false;return true;}
        private static bool Completed(string name){int dot=name.IndexOf('.');if(dot!=64||!Hex(name.Substring(0,64),64))return false;for(int kind=1;kind<=6;kind++)if(name.Substring(64)==PhysicalBakeStore.Extension(kind))return true;return false;}
        private static string PartParent(string name)
        {
            int part=name.LastIndexOf(".part",StringComparison.Ordinal);if(part<17||name.Length-part!=9)return null;for(int i=part+5;i<name.Length;i++)if(name[i]<'0'||name[i]>'9')return null;
            if(name[part-17]!='.'||!Hex(name.Substring(part-16,16),16))return null;string parent=name.Substring(0,part-17);return Completed(parent)?parent:null;
        }
        private static bool Temporary(string name){if(name.Length<6||!name.EndsWith(".tmp",StringComparison.Ordinal))return false;int dot=name.LastIndexOf('.',name.Length-5);if(dot<=0)return false;string id=name.Substring(dot+1,name.Length-dot-5);return (Hex(id,16)||Hex(id,32))&&Completed(name.Substring(0,dot));}
    }
}
