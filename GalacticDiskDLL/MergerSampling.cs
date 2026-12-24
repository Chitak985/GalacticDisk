using UnityEngine;

namespace GalacticDisk
{
    // Source-local, conservatively warped component bounds. Keep the thin disk
    // separate from a deep bulge; an unrelated component must not dilute its samples.
    internal static class MergerSampling
    {
        internal static float DiskHeight(GalaxySettings s, Vector3 extents)
        {
            float height=Mathf.Max(s.diskThickness*.22f,s.galaxyRadius*.00015f)*4.5f;
            if(s.enableDustClouds&&s.dustCloudCount>0)height=Mathf.Max(height,s.maxDustCloudSize*s.dustCloudThickness*1.6f+s.diskThickness*.4f);
            if(s.enableStarFormation&&s.starFormingRegionCount>0)height=Mathf.Max(height,s.maxStarFormingRegionSize*2.2f+s.diskThickness*.4f,extents.y/32f*4.5f);
            return Mathf.Min(height,extents.y);
        }
        internal static void Bounds(GalaxySettings s,Vector3 extents,Vector4 warp,float start,Vector4[] minimum,Vector4[] maximum)
        {
            float bar=s.enableBar?s.barFraction:0;
            Add(0,!GalaxyCloudCache.IsAnalyticBulge(s),new Vector3(extents.x,DiskHeight(s,extents),extents.z),s,warp,start,minimum,maximum);
            Add(1,s.bulgeFraction*(1-bar)>.000001f,new Vector3(s.bulgeScaleX,s.bulgeScaleY,s.bulgeScaleZ)*4,s,warp,start,minimum,maximum);
            Vector3 axes=new Vector3(s.barLength*.25f,s.barHeight*.35f,s.barWidth*.35f)*4;
            float sn=Mathf.Abs(Mathf.Sin(s.barAngle*Mathf.Deg2Rad)),cs=Mathf.Abs(Mathf.Cos(s.barAngle*Mathf.Deg2Rad));
            Add(2,s.bulgeFraction*bar>.000001f,new Vector3(cs*axes.x+sn*axes.z,axes.y,sn*axes.x+cs*axes.z),s,warp,start,minimum,maximum);
        }
        private static void Add(int i,bool enabled,Vector3 extents,GalaxySettings s,Vector4 warp,float start,Vector4[] minimum,Vector4[] maximum)
        {
            if(!enabled){minimum[i]=maximum[i]=Vector4.zero;return;}
            extents=Vector3.Max(extents,Vector3.one*.001f);
            var bounds=MergerGeometry.WarpedBounds(extents,warp,s.galaxyRadius,start,Matrix4x4.identity);
            minimum[i]=new Vector4(bounds.min.x,bounds.min.y,bounds.min.z,1);maximum[i]=bounds.max;
        }
    }
}
