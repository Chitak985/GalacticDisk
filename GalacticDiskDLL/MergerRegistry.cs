using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    internal static class MergerRegistry
    {
        private static readonly List<MergerDiskRenderer> mergers=new List<MergerDiskRenderer>();
        private static int frames;
        internal static int Count {get{return mergers.Count;}}
        internal static MergerDiskRenderer[] Renderers {get{return mergers.ToArray();}}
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
                    var first=FindDisk(config.mergerBody1);var second=FindDisk(config.mergerBody2);
                    root=new GameObject("GalacticDisk Merger "+config.name){layer=10};root.transform.SetParent(DiskSceneCache.Parent,false);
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
        private static GalacticDiskObject FindDisk(string body)
        {
            GalacticDiskObject found=null;
            foreach(var disk in DiskSceneCache.GetDisks(body))
            {
                if(disk.config.isRing)continue;
                if(found!=null)throw new ArgumentException("Merger body '"+body+"' has multiple galaxy definitions; use one galaxy per merger body. Rings are ignored.");
                found=disk;
            }
            if(found==null || found.config.renderMode!=DiskRenderMode.Volumetric || found.config.volume.rendererVersion!=2 || !found.config.volume.enableVolume || found.volume==null)
                throw new ArgumentException("Merger body '"+body+"' requires one GalacticDiskDefinition with renderMode = Volumetric, rendererVersion = 2, enableVolume = true.");
            return found;
        }
        internal static void Tick()
        {
            if(mergers.Count==0 || !DiskSceneCache.SceneReady || ++frames%30!=0)return;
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
            foreach(var merger in mergers)if(merger!=null)
            {var root=merger.transform.parent.gameObject;merger.DisposeResources();root.SetActive(false);GalacticDiskObject.Release(root);}
            mergers.Clear();frames=0;
        }
    }
}
