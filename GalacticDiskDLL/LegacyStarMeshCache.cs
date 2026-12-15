using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GalacticDisk
{
    // Shared immutable GPU meshes. Transforms, materials and visibility stay per disk.
    internal static class LegacyStarMeshCache
    {
        internal sealed class Entry{internal string key;internal int users;internal GalaxyStar[] stars;internal readonly List<Mesh> meshes=new List<Mesh>();internal long bytes;}
        private static readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>(StringComparer.Ordinal);
        internal static int Hits,Builds;
        internal static int Count{get{return entries.Count;}}
        internal static long Bytes;
        internal static Entry Acquire(string key,GalaxyStar[] stars,Vector3 extents,float maxSize,float renderScale)
        {
            DeferredGpuUploads.EnsureExternalReady();
            key+="|mesh|"+VolumeConfig.Format(extents)+"|"+VolumeConfig.Format(maxSize)+"|"+VolumeConfig.Format(renderScale);Entry found;
            if(entries.TryGetValue(key,out found)){found.users++;Hits++;return found;}
            var e=new Entry{key=key,users=1,stars=stars};
            try
            {
                const int capacity=16000;
                for(int first=0;first<stars.Length;first+=capacity)
                {
                    int count=Math.Min(capacity,stars.Length-first);var positions=new Vector3[count*4];var colors=new Color32[count*4];var uv=new Vector2[count*4];var sizes=new Vector2[count*4];var indices=new int[count*6];
                    for(int i=0;i<count;i++)
                    {
                        var star=stars[first+i];int v=i*4,t=i*6;for(int j=0;j<4;j++){positions[v+j]=star.position;colors[v+j]=star.color;sizes[v+j]=new Vector2(star.size,0);}
                        uv[v]=Vector2.zero;uv[v+1]=Vector2.right;uv[v+2]=Vector2.one;uv[v+3]=Vector2.up;indices[t]=v;indices[t+1]=v+1;indices[t+2]=v+2;indices[t+3]=v;indices[t+4]=v+2;indices[t+5]=v+3;
                    }
                    var mesh=new Mesh{name="GalacticDisk shared legacy stars "+first,indexFormat=IndexFormat.UInt16};e.meshes.Add(mesh);var bounds=new Bounds(Vector3.zero,(extents*2f+Vector3.one*maxSize*2f)*Mathf.Max(1f,renderScale));
                    DeferredGpuUploads.Stages(mesh,()=>mesh.vertices=positions,()=>mesh.colors32=colors,()=>mesh.uv=uv,()=>mesh.uv2=sizes,()=>{mesh.triangles=indices;mesh.bounds=bounds;},()=>mesh.UploadMeshData(true));e.bytes+=(long)count*140;
                }
                entries.Add(key,e);Bytes+=e.bytes;Builds++;return e;
            }
            catch{foreach(var mesh in e.meshes)GalacticDiskObject.Release(mesh);throw;}
        }
        internal static void Release(Entry e)
        {
            if(e==null||--e.users>0)return;entries.Remove(e.key);Bytes-=e.bytes;foreach(var mesh in e.meshes)GalacticDiskObject.Release(mesh);e.meshes.Clear();e.stars=null;
        }
    }
}
