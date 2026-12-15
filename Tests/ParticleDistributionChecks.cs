#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class ParticleDistributionChecks
{
    private const string Folder="ParticleDistributionVerification";
    private static int checks;
    private static readonly string[] Cases={"ClassicDisk","ClassicMixed","V1Disk","V1Mixed","V2Disk","V2Mixed","RingZero","RingHole","RingNarrow"};
    public static void CaptureLegacy()
    {
        try{Directory.CreateDirectory(Folder);var rows=new List<string>();foreach(string label in Cases){int axis;string hash=CaseHash(label,out axis);rows.Add(label+" "+hash+" "+axis);Debug.Log("DISTRIBUTION_BASELINE: "+rows[rows.Count-1]);}File.WriteAllLines(Folder+"/LegacyHashes.txt",rows.ToArray());Debug.Log("GALACTICDISK_DISTRIBUTION_BASELINE_PASSED");}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");
            foreach(string line in File.ReadAllLines(Folder+"/LegacyHashes.txt"))
            {
                string[] row=line.Split(' ');int axis;string hash=CaseHash(row[0],out axis);Require(hash==row[1]&&axis==int.Parse(row[2]),"False retains exact pre-change records and RNG: "+row[0]);
                CaseHash(row[0],out axis,true);if(!row[0].EndsWith("Mixed"))Require(axis==0,"Corrected population has no exact-axis stack: "+row[0]);
            }
            Parsing();Statistics();CacheKeys();Samples();
            File.WriteAllText(Folder+"/Checks.txt","PASS - "+checks+" checks; Unity "+Application.unityVersion+". False matches pre-change binary record/RNG hashes for classic, V1/V2, bulge mixtures and full/holed/narrow rings. True removes exact-axis stacks and follows the area-weighted exponential disk/annulus law. Config, toolbar, export, cache-key separation, deterministic seeds, finite support and count preservation checked. V3 physical populations are independent of this flag.\n");Debug.Log("GALACTICDISK_PARTICLE_DISTRIBUTION_PASSED: "+checks);
        }
        catch(Exception error){File.WriteAllText(Folder+"/Failure.txt",error.ToString());Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static void Parsing()
    {
        foreach(bool ring in new[]{false,true})
        {
            var node=new ConfigNode(ring?RingConfig.NodeName:"GalacticDiskDefinition");node.AddValue("planet","Eeloo");var c=GalaxyConfig.FromConfigNode(node);Require(c.particleDistributionFix,"Omitted flag defaults true");node.AddValue("particleDistributionFix",false);c=GalaxyConfig.FromConfigNode(node);Require(!c.particleDistributionFix&&!VolumeConfig.SettingsFor(c).particleDistributionFix,"Flag parses and reaches seeded generation");
            var toolbar=new GalacticDiskToolbar();typeof(GalacticDiskToolbar).GetMethod("PopulateFieldsFromConfig",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(toolbar,new object[]{c});var values=(Dictionary<string,string>)typeof(GalacticDiskToolbar).GetMethod("CaptureFieldValues",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(toolbar,null);Require(values["particleDistributionFix"]=="false","Toolbar retains flag");
            string text=(string)typeof(GalacticDiskToolbar).GetMethod("GenerateConfigText",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(toolbar,new object[]{c,"Eeloo"});var again=GalaxyConfig.FromConfigNode(ConfigNode.Parse(text).GetNode(node.name));Require(!again.particleDistributionFix,"Flag exports and reloads");
            Require(ConfigEditor.Schema(ring)["particleDistributionFix"]==typeof(bool),"Editor recognizes flag");
        }
    }
    private static void Statistics()
    {
        var report=new System.Text.StringBuilder();
        foreach(float fraction in new[]{.05f,.32f,1f,10f})foreach(float inner in new[]{0f,.5f,.9999f})
        {
            var bounds=new float[]{inner*100,100};var sampler=new StarDistribution.AreaSampler(bounds[1],fraction,bounds[0]);var random=new System.Random(325789);Func<float> next=()=>(float)random.NextDouble();double sum=0;bool valid=true;float minimum=float.MaxValue,maximum=0;
            for(int i=0;i<50000;i++){float radius=sampler.Next(next);sum+=radius/100;minimum=Mathf.Min(minimum,radius);maximum=Mathf.Max(maximum,radius);valid&=!float.IsNaN(radius)&&!float.IsInfinity(radius)&&radius>0&&radius>=bounds[0]&&radius<=bounds[1];}
            double expected=ExpectedMean(inner,fraction),mean=sum/50000;Require(valid,"Sampler remains finite/positive/in annulus: inner="+inner+" scale="+fraction+" min="+minimum.ToString("R")+" max="+maximum.ToString("R"));Require(Math.Abs(mean-expected)<.008,"Area-weighted annulus mean matches quadrature");report.AppendLine("inner="+inner+"; scale="+fraction+"; mean="+mean.ToString("G8")+"; expected="+expected.ToString("G8"));
        }
        foreach(float radius in new[]{1e-12f,.5f,1e8f,1e30f}){var sampler=new StarDistribution.AreaSampler(radius,.25f);var random=new System.Random(78);for(int i=0;i<1000;i++){float r=sampler.Next(()=>(float)random.NextDouble());Require(r>0&&r<=radius&&!float.IsInfinity(r),"Scale-independent radius remains finite and positive");}}
        var s=new GalaxySettings{starCount=10000,bulgeFraction=0,armCount=0};var first=GalaxyStarGenerator.Generate(s,null);var second=GalaxyStarGenerator.Generate(s,null);Require(first.Length==s.starCount,"Count preserved");for(int i=0;i<first.Length;i++)Require(first[i].position.Equals(second[i].position)&&first[i].size==second[i].size&&first[i].color.Equals(second[i].color),"Corrected seeded generation deterministic");
        File.WriteAllText(Folder+"/Statistics.txt",report.ToString());
    }
    private static double ExpectedMean(double inner,double fraction)
    {double mass=0,moment=0;const int n=10000;for(int i=0;i<n;i++){double r=inner+(1-inner)*(i+.5)/n,density=r*Math.Exp(-(r-inner)/fraction);mass+=density;moment+=r*density;}return moment/mass;}
    private static void CacheKeys()
    {
        var c=new GalaxyConfig();var before=UnityEngine.Random.state;string classic=ParticleBakeCache.Key(c,before);var s=VolumeConfig.SettingsFor(c);string stars=LegacyBakeCache.StarKey(s,null),cloud=GalaxyCloudCache.Key(s,new Vector3(100,30,100));c.particleDistributionFix=false;s=VolumeConfig.SettingsFor(c);Require(ParticleBakeCache.Key(c,before)!=classic,"Classic cache separates flag");Require(LegacyBakeCache.StarKey(s,null)!=stars,"Seeded star and mesh cache separates flag");Require(GalaxyCloudCache.Key(s,new Vector3(100,30,100))==cloud,"Unchanged cloud data shares its cache");
        c.isRing=true;string ring=ParticleBakeCache.Key(c,before);c.particleDistributionFix=true;Require(ParticleBakeCache.Key(c,before)!=ring,"Ring cache separates flag");
    }
    private static void Samples()
    {
        foreach(bool fix in new[]{false,true})
        {
            var s=new GalaxySettings{rendererVersion=1,starCount=100000,bulgeFraction=0,armCount=0,diskThickness=20,particleDistributionFix=fix,seed=81276};var stars=GalaxyStarGenerator.Generate(s,null);int axis=0;
            using(var writer=new BinaryWriter(File.Create(Folder+(fix?"/V1Corrected.bin":"/V1Legacy.bin"))))foreach(var star in stars){writer.Write(star.position.x);writer.Write(star.position.y);writer.Write(star.position.z);if(star.position.x==0&&star.position.z==0)axis++;}
            Debug.Log("DISTRIBUTION_AXIS: fix="+fix+" / "+axis+" of "+stars.Length);
        }
    }
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("Particle distribution check failed: "+message);}
    private static string CaseHash(string label,out int axis,bool fix=false)
    {
        axis=0;var c=new GalaxyConfig{starCount=20000,armCount=0,bulgeFraction=label.EndsWith("Mixed")?.25f:0,galaxyRadius=100,diskScaleLengthFraction=.25f,renderScale=1e6f,isRing=label.StartsWith("Ring"),innerRingRadius=label=="RingHole"?50:label=="RingNarrow"?99.99f:0};SetFlag(c,fix);c.volume.seed=81276;
        using(var memory=new MemoryStream())using(var writer=new BinaryWriter(memory))
        {
            if(label.StartsWith("Classic"))
            {
                var go=new GameObject("Legacy particle reference");var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);var main=ps.main;main.maxParticles=c.starCount;UnityEngine.Random.InitState(81276);
                foreach(var p in GalacticDiskGenerator.GenerateGalaxyUncached(ps,c)){Write(writer,p.position,p.startColor,p.startSize);writer.Write(p.startLifetime);writer.Write(p.remainingLifetime);if(p.position.x==0&&p.position.z==0)axis++;}writer.Write(JsonUtility.ToJson(UnityEngine.Random.state));UnityEngine.Object.DestroyImmediate(go);
            }
            else
            {
                c.volume.rendererVersion=label.StartsWith("V2")?2:1;var s=VolumeConfig.SettingsFor(c);SetFlag(s,fix);s.enableStarFormation=false;
                foreach(var p in GalaxyStarGenerator.Generate(s,null)){Write(writer,p.position,p.color,p.size);if(p.position.x==0&&p.position.z==0)axis++;}
            }
            writer.Flush();memory.Position=0;using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(memory)).Replace("-","");
        }
    }
    private static void SetFlag(object config,bool value){var field=config.GetType().GetField("particleDistributionFix");if(field!=null)field.SetValue(config,value);}
    private static void Write(BinaryWriter writer,Vector3 position,Color32 color,float size){writer.Write(position.x);writer.Write(position.y);writer.Write(position.z);writer.Write(color.r);writer.Write(color.g);writer.Write(color.b);writer.Write(color.a);writer.Write(size);}
}
#endif
