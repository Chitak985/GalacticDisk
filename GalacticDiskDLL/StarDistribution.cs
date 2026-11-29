using System;
using UnityEngine;

namespace GalacticDisk
{
    internal static class StarDistribution
    {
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
