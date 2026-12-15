using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GalacticDisk
{
    internal static class GalaxyShaderAssets
    {
        private static Shader volume;
        private static Shader volumeV2;
        private static Shader stars;
        private static Shader particles;
        private static Shader distant;
        private static Shader singularity;
        private static Shader mergerVolume, mergerStars;
        private static Shader physicalVolume,physicalComposite;
        private static Shader physicalStars;
        private static ComputeShader physicalAcceleration;
        internal static ComputeShader LoadPhysicalAcceleration()
        {
            if(physicalAcceleration!=null)return physicalAcceleration;var assembly=typeof(GalaxyShaderAssets).Assembly;string resource=ResourcePrefix+"galacticdisk-"+CurrentPlatform+".bundle";
            AssetBundle bundle=null;
            try
            {
                using(var input=assembly.GetManifestResourceStream(resource))if(input!=null)using(var memory=new MemoryStream()){input.CopyTo(memory);bundle=AssetBundle.LoadFromMemory(memory.ToArray());}
                if(bundle==null)foreach(var path in CandidatePaths(CurrentPlatform,string.IsNullOrEmpty(assembly.Location)?null:Path.GetDirectoryName(assembly.Location),KSPUtil.ApplicationRootPath))if(File.Exists(path)){bundle=AssetBundle.LoadFromFile(path);if(bundle!=null)break;}
                if(bundle==null)throw new FileNotFoundException("V3 acceleration bundle is unavailable.");
                physicalAcceleration=bundle.LoadAsset<ComputeShader>("assets/galacticdisk/shaders/galaxyphysicalacceleration.compute");if(physicalAcceleration==null)throw new InvalidOperationException("V3 acceleration kernels are missing.");return physicalAcceleration;
            }
            finally{if(bundle!=null)bundle.Unload(false);}
        }
        internal const string ResourcePrefix = "GalacticDisk.Shaders.";

        public static void Load(out Shader volumeShader, out Shader starShader)
        {
            if (volume == null || stars == null)
            {
                Shader[] shaders = LoadShaders(new[] { "galaxyvolume", "galaxymeshstars" });
                volume = shaders[0]; stars = shaders[1];
            }
            volumeShader = volume; starShader = stars;
        }

        public static Shader LoadParticles()
        {
            if (particles == null) particles = LoadShaders(new[] { "galaxyparticles" })[0];
            return particles;
        }
        internal static Shader LoadVolumeV2()
        {
            if (volumeV2 == null)
            {
                // Keep V2 shader bindings matched to this DLL even if an older external bundle remains installed.
                var assembly=typeof(GalaxyShaderAssets).Assembly;
                string resource=ResourcePrefix+"galacticdisk-"+CurrentPlatform+".bundle";
                volumeV2=assembly.GetManifestResourceInfo(resource)!=null ?
                    LoadShaders(new[] {"galaxyvolumev2"},CurrentPlatform,null,null,assembly.GetManifestResourceStream)[0] :
                    LoadShaders(new[] {"galaxyvolumev2"})[0];
            }
            return volumeV2;
        }

        internal static Shader LoadDistant()
        {
            if (distant == null) distant = LoadShaders(new[] { "galaxydistant" })[0];
            return distant;
        }
        internal static void LoadMerger(out Shader volumeShader, out Shader starShader)
        {
            if (mergerVolume == null || mergerStars == null)
            {
                var assembly=typeof(GalaxyShaderAssets).Assembly;
                string resource=ResourcePrefix+"galacticdisk-"+CurrentPlatform+".bundle";
                Shader[] shaders=assembly.GetManifestResourceInfo(resource)!=null ?
                    LoadShaders(new[] {"galaxymergervolume","galaxymergerstars"},CurrentPlatform,null,null,assembly.GetManifestResourceStream) :
                    LoadShaders(new[] {"galaxymergervolume","galaxymergerstars"});
                mergerVolume=shaders[0];mergerStars=shaders[1];
            }
            volumeShader=mergerVolume;starShader=mergerStars;
        }
        internal static void LoadPhysical(out Shader volumeShader,out Shader compositeShader)
        {
            if(physicalVolume==null || physicalComposite==null)
            {
                var assembly=typeof(GalaxyShaderAssets).Assembly;string resource=ResourcePrefix+"galacticdisk-"+CurrentPlatform+".bundle";
                Shader[] shaders=assembly.GetManifestResourceInfo(resource)!=null?
                    LoadShaders(new[]{"galaxyphysicalvolume","galaxyphysicalcomposite"},CurrentPlatform,null,null,assembly.GetManifestResourceStream):
                    LoadShaders(new[]{"galaxyphysicalvolume","galaxyphysicalcomposite"});
                physicalVolume=shaders[0];physicalComposite=shaders[1];
            }
            volumeShader=physicalVolume;compositeShader=physicalComposite;
        }
        internal static Shader LoadSingularity()
        {
            if (singularity == null) singularity = LoadShaders(new[] { "galaxysingularity" })[0];
            return singularity;
        }
        internal static Shader LoadPhysicalStars()
        {
            if(physicalStars==null)
            {
                var assembly=typeof(GalaxyShaderAssets).Assembly;string resource=ResourcePrefix+"galacticdisk-"+CurrentPlatform+".bundle";
                physicalStars=(assembly.GetManifestResourceInfo(resource)!=null?LoadShaders(new[]{"galaxyphysicalstars"},CurrentPlatform,null,null,assembly.GetManifestResourceStream):LoadShaders(new[]{"galaxyphysicalstars"}))[0];
            }
            return physicalStars;
        }

        internal static string CurrentPlatform
        {
            get
            {
                return Application.platform == RuntimePlatform.LinuxPlayer || Application.platform == RuntimePlatform.LinuxEditor ? "linux" :
                    Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor ? "macos" : "windows";
            }
        }

        private static Shader[] LoadShaders(string[] names)
        {
            var assembly = typeof(GalaxyShaderAssets).Assembly;
            return LoadShaders(names, CurrentPlatform, string.IsNullOrEmpty(assembly.Location) ? null : Path.GetDirectoryName(assembly.Location),
                KSPUtil.ApplicationRootPath, assembly.GetManifestResourceStream);
        }

        internal static List<string> CandidatePaths(string platform, string assemblyDirectory, string gameRoot)
        {
            string filename = "galacticdisk-" + platform + ".bundle";
            var paths = new List<string>();
            Action<string> add = candidate =>
            {
                try
                {
                    string full = Path.GetFullPath(candidate);
                    if (!paths.Contains(full)) paths.Add(full);
                }
                catch (ArgumentException) { }
                catch (NotSupportedException) { }
                catch (PathTooLongException) { }
            };
            if (!string.IsNullOrEmpty(assemblyDirectory))
            {
                add(Path.Combine(assemblyDirectory, "Assets", filename));
                add(Path.Combine(assemblyDirectory, "..", "Assets", filename)); // Plugins/GalacticDisk.dll
            }
            if (!string.IsNullOrEmpty(gameRoot))
                add(Path.Combine(gameRoot, "GameData", "GalacticDisk", "Assets", filename));
            return paths;
        }

        internal static Shader[] LoadShaders(string[] names, string platform, string assemblyDirectory, string gameRoot,
            Func<string, Stream> openEmbedded)
        {
            var paths = CandidatePaths(platform, assemblyDirectory, gameRoot);
            var failures = new List<string>();
            foreach (string path in paths)
            {
                if (!File.Exists(path)) continue;
                try { return ReadShaders(AssetBundle.LoadFromFile(path), names); }
                catch (InvalidOperationException error) { failures.Add(path + ": " + error.Message); }
            }
            string resource = ResourcePrefix + "galacticdisk-" + platform + ".bundle";
            using (Stream stream = openEmbedded(resource))
            {
                if (stream != null)
                {
                    using (var data = new MemoryStream())
                    {
                        stream.CopyTo(data);
                        try { return ReadShaders(AssetBundle.LoadFromMemory(data.ToArray()), names); }
                        catch (InvalidOperationException error) { failures.Add("Embedded " + resource + ": " + error.Message); }
                    }
                }
            }
            string detail = failures.Count == 0 ? "" : "\n" + string.Join("\n", failures.ToArray());
            if (failures.Count > 0)
                throw new InvalidOperationException("GalacticDisk shaders could not be loaded for " + platform +
                    ". Install the matching DLL and shader bundle, and check graphics-device support." + detail);
            throw new FileNotFoundException("GalacticDisk shader bundle for " + platform +
                " is missing. Install the complete mod package or a DLL with embedded shaders. Searched:\n" +
                string.Join("\n", paths.ToArray()));
        }

        private static Shader[] ReadShaders(AssetBundle bundle, string[] names)
        {
            if (bundle == null) throw new InvalidOperationException("Cannot read the shader bundle.");
            try
            {
                var shaders = new Shader[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    shaders[i] = bundle.LoadAsset<Shader>("assets/galacticdisk/shaders/" + names[i] + ".shader");
                    if (shaders[i] == null || !shaders[i].isSupported)
                        throw new InvalidOperationException("Shader " + names[i] + " is missing or unsupported by this graphics device.");
                }
                return shaders;
            }
            finally { bundle.Unload(false); }
        }
    }
}
