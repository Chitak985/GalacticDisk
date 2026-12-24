using UnityEngine;

namespace GalacticDisk
{
    internal sealed partial class PhysicalDiskRenderer
    {
        // Compare against the last rendered image, so small drift accumulates.
        // Camera bob below a quarter display pixel need not re-integrate a galaxy.
        private bool ReusableMenuView(Camera camera,CameraState state,Matrix4x4 view,Matrix4x4 projection)
        {
            if(SameMatrix(view,state.view)&&SameMatrix(projection,state.projection))return true;
            if(camera.orthographic)return false;
            AccelerationBindings();
            var current=projection*view;var previous=state.projection*state.view;
            var inverseView=state.view.inverse;var inverseProjection=state.projection.inverse;
            Vector3 origin=inverseView.MultiplyPoint3x4(Vector3.zero);
            // Flared/warped populations can have loose boxes containing an
            // observer far above their actual disk. Use the existing geometric
            // membership calculation before treating that as an internal view.
            foreach(var shape in entry.field.model.stars)
                if(shape.bounds.Contains(origin)&&Membership(shape,origin)>0)return false;
            foreach(var shape in entry.field.model.dust)
                if(shape.bounds.Contains(origin)&&DiskMembership(shape,shape.inverse.MultiplyPoint3x4(origin),shape.geometry)>0)return false;
            foreach(var association in entry.field.model.associations.Values)
                if(association.bounds.Contains(origin))return false;
            var supports=entry.field.model.fineBounds;bool visible=false;
            for(int i=0;i<9+supports.Count;i++)
            {
                // Sample visible support surfaces. Offscreen box corners can have
                // unbounded perspective coordinates. Include each component's
                // projected center so small, off-center menu galaxies are covered.
                Vector2 pixel=new Vector2(i%3-1,i/3-1);
                if(i>=9)
                {
                    Vector3 center=supports[i-9].center;Vector4 clip=previous*new Vector4(center.x,center.y,center.z,1);
                    if(clip.w<=.00001f)continue;
                    pixel=new Vector2(Mathf.Clamp(clip.x/clip.w,-1,1),Mathf.Clamp(clip.y/clip.w,-1,1));
                }
                Vector4 rayView=inverseProjection*new Vector4(pixel.x,pixel.y,1,1);
                Vector3 direction=inverseView.MultiplyVector(new Vector3(rayView.x,rayView.y,rayView.z)/rayView.w).normalized;
                var ray=new Ray(origin,direction);float nearest=float.PositiveInfinity,distance;
                if(supports.Count==0)
                {
                    if(entry.field.model.bounds.Contains(origin))continue;
                    if(entry.field.model.bounds.IntersectRay(ray,out distance))nearest=distance;
                }
                else if(i>=9)
                {
                    var support=supports[i-9];if(support.Contains(origin))continue;
                    if(support.IntersectRay(ray,out distance))nearest=distance;
                }
                else foreach(var support in supports)
                {
                    if(support.Contains(origin))continue;
                    if(support.IntersectRay(ray,out distance))nearest=Mathf.Min(nearest,distance);
                }
                if(float.IsPositiveInfinity(nearest))continue;
                // Internal observers retain exact updates: tiny translations can
                // reveal nearby structure with substantial parallax.
                if(nearest<=.00001f)return false;
                Vector3 point=origin+direction*nearest;
                Vector4 p=new Vector4(point.x,point.y,point.z,1),a=current*p,b=previous*p;
                if(a.w<=.00001f&&b.w<=.00001f)continue;
                if(a.w<=.00001f||b.w<=.00001f)return false;
                visible=true;
                float dx=(a.x/a.w-b.x/b.w)*camera.pixelWidth*.5f,dy=(a.y/a.w-b.y/b.w)*camera.pixelHeight*.5f;
                if(float.IsNaN(dx)||float.IsNaN(dy)||float.IsInfinity(dx)||float.IsInfinity(dy)||dx*dx+dy*dy>.0625f)return false;
            }
            return visible;
        }
    }
}
