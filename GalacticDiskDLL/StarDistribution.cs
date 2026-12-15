using System;
using UnityEngine;

namespace GalacticDisk
{
    internal static class StarDistribution
    {
        // Sample r*exp(-(r-inner)/L), including narrow annuli, without radial
        // jitter/clamping. The shifted density is a mixture of truncated
        // exponential and shape-2 gamma laws. Shallow profiles use area rejection.
        internal struct AreaSampler
        {
            private readonly double radius,inner,width,fraction,edge,gammaWeight;
            private readonly bool shallow;
            internal AreaSampler(float radius,float scaleFraction,float innerRadius=0)
            {
                if(float.IsNaN(radius)||float.IsInfinity(radius)||radius<=0||float.IsNaN(innerRadius)||innerRadius<0||innerRadius>=radius)throw new ArgumentException("Invalid particle annulus radii.");
                this.radius=radius;inner=(double)innerRadius/radius;width=1-inner;
                fraction=float.IsNaN(scaleFraction)||float.IsInfinity(scaleFraction)||scaleFraction<=0?.32:Math.Max(.000001,scaleFraction);
                double b=width/fraction;shallow=b<=1;edge=Math.Exp(-b);
                double exponential=fraction*(1-edge),gamma=fraction*fraction*(1-edge*(1+b));
                gammaWeight=shallow?0:gamma/(inner*exponential+gamma);
            }
            internal float Next(Func<float> next)
            {
                double r;
                if(shallow)
                {
                    do{r=Math.Sqrt(inner*inner+width*(1+inner)*Unit(next()));}while(Unit(next())>Math.Exp(-(r-inner)/fraction));
                }
                else
                {
                    double x;
                    if(inner>0&&Unit(next())>gammaWeight)x=-fraction*Math.Log(1-Unit(next())*(1-edge));
                    else{do{x=-fraction*(Math.Log(Unit(next()))+Math.Log(Unit(next())));}while(x>width);}
                    r=inner+x;
                }
                return (float)(radius*Math.Min(1,Math.Max(inner,r)));
            }
            private static double Unit(float value){return Math.Max(1e-12,Math.Min(.99999994,(double)value));}
        }

        // A disk with exponential surface density needs p(r) proportional to
        // r * exp(-r/L). Sampling exp(-r/L) alone creates a singularity on the axis.
        internal static float DiskRadius(float radius, float scaleFraction, Func<float> next)
        {
            float fraction = float.IsNaN(scaleFraction) || float.IsInfinity(scaleFraction) || scaleFraction <= 0
                ? 0.32f : Mathf.Max(0.000001f, scaleFraction);
            float r;
            if (fraction <= 1f)
            {
                // Sum of two exponential variables, truncated at the disk edge.
                do { r = -fraction * (Mathf.Log(OpenUnit(next())) + Mathf.Log(OpenUnit(next()))); }
                while (r > 1f);
            }
            else
            {
                // For shallow profiles, rejection from a uniform-area disk avoids
                // the very low acceptance rate of an untruncated gamma distribution.
                do { r = Mathf.Sqrt(OpenUnit(next())); }
                while (next() > Mathf.Exp(-r / fraction));
            }
            return radius * r;
        }

        private static float OpenUnit(float value) { return Mathf.Clamp(value, 1e-12f, 0.99999994f); }
    }
}
