using System;
using UnityEngine;

namespace GalacticDisk
{
    internal sealed class PhysicalLocalVolume:IDisposable
    {
        internal readonly PhysicalLocalVolumeConfig config;
        internal readonly PhysicalGrid grid;
        internal Color[] extinctionData,scatteringData;
        internal Color[] illuminationData;
        internal Texture3D extinction,scattering,illumination;
        internal PhysicalGrid illuminationGrid;
        internal long TextureBytes;
        internal readonly float footprint;
        internal PhysicalLocalVolume(PhysicalLocalVolumeConfig config,PhysicalGalaxyModel model,bool bake=true,Action check=null)
        {
            this.config=config;Vector3 center=config.positionKpc;
            if(config.association.Length>0)
            {
                var regions=model.associations[config.association].regions;int index=config.associationIndex;
                if(index<0){index=0;for(int i=1;i<regions.Length;i++)if(regions[i].weight>regions[index].weight)index=i;}
                center+=regions[index].position;
            }
            grid=new PhysicalGrid(new Bounds(center,config.sizeKpc),config.resolution,config.midplaneGridScaleKpc);
            footprint=Mathf.Max(grid.dx,grid.dz);foreach(float height in grid.dy)footprint=Mathf.Max(footprint,height);
            if(!bake)return;
            extinctionData=new Color[grid.Count];scatteringData=new Color[grid.Count];
            PhysicalGalaxyField.Fill(grid.nz,z=>
            {
                check?.Invoke();for(int y=0;y<grid.ny;y++)for(int x=0;x<grid.nx;x++)
                {
                    Vector3 k,s;float g;model.Extinction(grid.Point(x,y,z),Mathf.Max(grid.dx,grid.dz,grid.dy[y]),out k,out s,out g);
                    if(!Finite(k.x+k.y+k.z)||!Finite(s.x+s.y+s.z)||float.IsNaN(g))throw new ArgumentException("LocalVolume '"+config.name+"' exceeds the dust numeric range.");
                    int i=x+grid.nx*(y+grid.ny*z);extinctionData[i]=new Color(k.x,k.y,k.z,0);scatteringData[i]=new Color(s.x,s.y,s.z,g*(s.x+s.y+s.z));
                }
            });
        }
        internal float Weight(Vector3 p)
        {
            Vector3 d=grid.bounds.extents-Abs(p-grid.bounds.center);float edge=Mathf.Min(d.x,d.y,d.z);
            return edge<=0?0:GalaxyStructureV2.Smooth(0,config.featherKpc,edge);
        }
        internal void Upload(bool keepCpu)
        {
            extinction=PhysicalGalaxyField.Texture(grid.nx,grid.ny,grid.nz,"GalacticDisk local extinction: "+config.name,extinctionData);
            scattering=PhysicalGalaxyField.Texture(grid.nx,grid.ny,grid.nz,"GalacticDisk local scattering: "+config.name,scatteringData);
            TextureBytes+=(long)grid.Count*32;if(!keepCpu){extinctionData=null;scatteringData=null;illuminationData=null;}
        }
        internal void Bind(Material material,int slot)
        {
            material.SetTexture("_PhysicalLocalExt"+slot,extinction);
            material.SetTexture("_PhysicalLocalScatter"+slot,scattering);
            if(illumination!=null)material.SetTexture("_PhysicalLocalIllum"+slot,illumination);
        }
        private static bool Finite(float x){return x>=0&&x<=float.MaxValue;}
        private static Vector3 Abs(Vector3 v){return new Vector3(Mathf.Abs(v.x),Mathf.Abs(v.y),Mathf.Abs(v.z));}
        public void Dispose(){GalacticDiskObject.Release(extinction);GalacticDiskObject.Release(scattering);GalacticDiskObject.Release(illumination);extinction=scattering=illumination=null;extinctionData=scatteringData=illuminationData=null;}
    }
}
