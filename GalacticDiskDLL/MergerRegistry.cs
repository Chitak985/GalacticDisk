using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    internal static class MergerRegistry
    {
        private static readonly List<MergerDiskRenderer> mergers=new List<MergerDiskRenderer>();
        private static readonly List<PhysicalMergerController> physicalMergers=new List<PhysicalMergerController>();
        private static int frames;
        internal static int Count {get{return mergers.Count+physicalMergers.Count;}}
        internal static MergerDiskRenderer[] Renderers {get{return mergers.ToArray();}}
        internal static PhysicalMergerController[] PhysicalRenderers {get{return physicalMergers.ToArray();}}
        internal static void LoadDefinitions()
        {
            Clear();var used=new HashSet<string>(StringComparer.Ordinal);
            foreach(ConfigNode node in GameDatabase.Instance.GetConfigNodes(MergerConfig.NodeName))
            {
                GameObject root=null;
                try
                {
                    MergerConfig config=MergerConfig.FromConfigNode(node);
                    if(FlightGlobals.GetBodyByName(config.mergerBody1)?.scaledBody==null || FlightGlobals.GetBodyByName(config.mergerBody2)?.scaledBody==null)
                    {
                        if(!config.silenceNoBodyError)Debug.LogWarning("[GalacticDisk] Merger parent missing ('"+config.mergerBody1+"', '"+config.mergerBody2+"'); skipping merger.");
                        continue;
                    }
                    if(used.Contains(config.mergerBody1) || used.Contains(config.mergerBody2))throw new ArgumentException("A galaxy may belong to only one merger group.");
                    var first=FindDisk(config.mergerBody1,config.rendererVersion);var second=FindDisk(config.mergerBody2,config.rendererVersion);
                    root=new GameObject("GalacticDisk Merger "+config.name){layer=10};root.transform.SetParent(DiskSceneCache.Parent,false);
                    if(config.rendererVersion==3)
                    {
                        var shared=root.AddComponent<PhysicalMergerController>();shared.Initialize(config,first,second);physicalMergers.Add(shared);used.Add(config.mergerBody1);used.Add(config.mergerBody2);continue;
                    }
                    var rendererObject=new GameObject("GalacticDisk Merger Renderer"){layer=10};rendererObject.transform.SetParent(root.transform,false);
                    var renderer=rendererObject.AddComponent<MergerDiskRenderer>();renderer.Initialize(config,first,second);
                    mergers.Add(renderer);used.Add(config.mergerBody1);used.Add(config.mergerBody2);
                    Debug.Log("[GalacticDisk] Loaded merger '"+config.name+"' between "+config.mergerBody1+" and "+config.mergerBody2+".");
                }
                catch(Exception error)
                {
                    if(root!=null){root.SetActive(false);GalacticDiskObject.Release(root);}
                    Debug.LogError("[GalacticDisk] Could not load merger: "+error.Message+" The original disks remain available.");
                }
            }
        }
        private static GalacticDiskObject FindDisk(string body,int version=2)
        {
            GalacticDiskObject found=null;
            foreach(var disk in DiskSceneCache.GetDisks(body))
            {
                if(disk.config.isRing)continue;
                if(found!=null)throw new ArgumentException("Merger body '"+body+"' has multiple galaxy definitions; use one galaxy per merger body. Rings are ignored.");
                found=disk;
            }
            if(found==null || found.config.renderMode!=DiskRenderMode.Volumetric || found.config.volume.rendererVersion!=version || (version==2&&(!found.config.volume.enableVolume||found.volume==null)) || (version==3&&(found.physical==null||!found.physical.IsReady)))
                throw new ArgumentException("Merger body '"+body+"' requires one GalacticDiskDefinition with renderMode = Volumetric, rendererVersion = "+version+(version==2?", enableVolume = true.":" and a valid PhysicalGalaxy."));
            return found;
        }
        internal static void Tick()
        {
            if(Count==0 || !DiskSceneCache.SceneReady || ++frames%30!=0)return;
            foreach(var group in physicalMergers)if(group!=null)try{group.BindSources(FindDisk(group.Config.mergerBody1,3),FindDisk(group.Config.mergerBody2,3));}catch(ArgumentException){}
            foreach(var merger in mergers)
            {
                if(merger==null)continue;
                // Missing/removed disks release ownership immediately through IsManaging.
                // Rebind replacement scene roots or toolbar-generated renderers without
                // rebuilding the cached bridge textures or bridge star meshes.
                try{merger.BindSources(FindDisk(merger.Config.mergerBody1),FindDisk(merger.Config.mergerBody2));}
                catch(ArgumentException){ }
            }
        }
        internal static void Clear()
        {
            foreach(var shared in physicalMergers)if(shared!=null){shared.DisposeResources();shared.gameObject.SetActive(false);GalacticDiskObject.Release(shared.gameObject);}physicalMergers.Clear();
            foreach(var merger in mergers)if(merger!=null)
            {var root=merger.transform.parent.gameObject;merger.DisposeResources();root.SetActive(false);GalacticDiskObject.Release(root);}
            mergers.Clear();frames=0;
        }
    }
}
