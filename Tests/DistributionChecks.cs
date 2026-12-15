#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class DistributionChecks
{
    public static void Run()
    {
        try
        {
            string filename = "galacticdisk-windows.bundle";
            var packaged = Assembly.Load(File.ReadAllBytes("PackagedMod.bin"));
            string resource = GalaxyShaderAssets.ResourcePrefix + filename;
            byte[] embedded;
            using (Stream stream = packaged.GetManifestResourceStream(resource))
            using (var data = new MemoryStream())
            {
                Require(stream != null, "Built DLL contains Windows shaders"); stream.CopyTo(data); embedded = data.ToArray();
            }
            using (var sha = SHA256.Create())
                Require(Convert.ToBase64String(sha.ComputeHash(embedded)) == Convert.ToBase64String(sha.ComputeHash(
                    File.ReadAllBytes("TestGame/GameData/GalacticDisk/Assets/" + filename))), "Embedded shaders match distributed bundle");
            string[] names = { "galaxyvolume", "galaxymeshstars", "galaxyparticles", "galaxydistant", "galaxysingularity", "galaxyvolumev2", "galaxymergervolume", "galaxymergerstars", "galaxyphysicalvolume", "galaxyphysicalcomposite", "galaxyphysicalstars" };
            var shaders = GalaxyShaderAssets.LoadShaders(names, "windows", Path.GetFullPath("DLLOnly/Plugins"),
                Path.GetFullPath("NoGameData"), packaged.GetManifestResourceStream);
            foreach (Shader shader in shaders) Require(shader != null && shader.isSupported, "DLL-only installation loads supported shaders");
            var versionProbe=new Material(shaders[5]);
            Require(versionProbe.HasProperty("_StructureField"),"Production DLL embeds the optimized V2 shader interface");
            UnityEngine.Object.DestroyImmediate(versionProbe);
            var productionLoader=packaged.GetType("GalacticDisk.GalaxyShaderAssets").GetMethod("LoadVolumeV2",BindingFlags.Static|BindingFlags.NonPublic);
            var productionShader=(Shader)productionLoader.Invoke(null,null);
            var productionMaterial=new Material(productionShader);
            Require(productionMaterial.HasProperty("_StructureField"),"Production V2 loader selects its matched embedded optimized shader");
            UnityEngine.Object.DestroyImmediate(productionMaterial);
            var mergerLoader=packaged.GetType("GalacticDisk.GalaxyShaderAssets").GetMethod("LoadMerger",BindingFlags.Static|BindingFlags.NonPublic);
            object[] mergerArguments={null,null};mergerLoader.Invoke(null,mergerArguments);
            Require(((Shader)mergerArguments[0]).isSupported && ((Shader)mergerArguments[1]).isSupported,"Production DLL loads both matched merger shaders");
            var physicalLoader=packaged.GetType("GalacticDisk.GalaxyShaderAssets").GetMethod("LoadPhysical",BindingFlags.Static|BindingFlags.NonPublic);
            object[] physicalArguments={null,null};physicalLoader.Invoke(null,physicalArguments);
            Require(((Shader)physicalArguments[0]).isSupported && ((Shader)physicalArguments[1]).isSupported,"Production DLL loads both matched physical V3 shaders");
            var stellarLoader=packaged.GetType("GalacticDisk.GalaxyShaderAssets").GetMethod("LoadPhysicalStars",BindingFlags.Static|BindingFlags.NonPublic);
            Require(((Shader)stellarLoader.Invoke(null,null)).isSupported,"Production DLL loads its matched V3 stellar geometry shader");
            var accelerationLoader=packaged.GetType("GalacticDisk.GalaxyShaderAssets").GetMethod("LoadPhysicalAcceleration",BindingFlags.Static|BindingFlags.NonPublic);
            var acceleration=(ComputeShader)accelerationLoader.Invoke(null,null);
            Require(acceleration!=null&&acceleration.FindKernel("CacheScattering")>=0&&acceleration.FindKernel("CacheStars")>=0,"DLL-only installation loads both V3 acceleration kernels");
            string plugins = Path.GetFullPath("Relocated Mod/Plugins"), assets = Path.GetFullPath("Relocated Mod/Assets");
            Directory.CreateDirectory(plugins); Directory.CreateDirectory(assets);
            File.WriteAllBytes(Path.Combine(assets, filename), embedded);
            shaders = GalaxyShaderAssets.LoadShaders(names, "windows", plugins, Path.GetFullPath("WrongRoot"), _ => null);
            Require(shaders.Length == 11, "Assembly-relative Assets work with a renamed mod folder and Plugins layout");
            string game = Path.GetFullPath("TestGame");
            var paths = GalaxyShaderAssets.CandidatePaths("windows", null, Path.Combine(game, "KSP_x64_Data", "..", "."));
            Require(paths.Count == 1 && paths[0] == Path.Combine(game, "GameData", "GalacticDisk", "Assets", filename), "KSP root with data-folder parent segments is normalized");
            bool failed = false;
            try { GalaxyShaderAssets.LoadShaders(names, "windows", null, Path.GetFullPath("NoAssets"), _ => null); }
            catch (FileNotFoundException error) { failed = error.Message.Contains("complete mod package"); }
            Require(failed, "Missing resources give installation instructions");
            Directory.CreateDirectory("DistributionVerification");
            File.WriteAllText("DistributionVerification/Distribution.txt", "PASS - Unity " + Application.unityVersion + "\n" +
                "Loaded all eleven shaders and both V3 compute kernels directly from the production DLL with no Assets folder, including merger and V3 stellar shaders.\n" +
                "Embedded/distributed bytes match; renamed folder + Plugins layout and KSP root normalization verified.\n" +
                "Explicit missing-asset diagnostics verified. Test uses actual compiled shader assets.\n");
            Debug.Log("GALACTICDISK_DISTRIBUTION_PASSED");
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException("Distribution check failed: " + message); }
}
#endif
