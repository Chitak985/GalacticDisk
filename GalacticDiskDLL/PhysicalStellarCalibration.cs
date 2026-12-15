using System;
using System.Collections.Generic;

namespace GalacticDisk
{
    // Calibrates an explicitly supplied present-day number/luminosity function.
    // No implicit IMF, stellar evolution, completeness correction or star catalog.
    public sealed class PhysicalStellarCalibration
    {
        public float totalStarCount=1;
        public string provenance="";
        internal static PhysicalStellarCalibration Read(ConfigNode node)
        {
            PhysicalSchema.Children(node);var c=new PhysicalStellarCalibration();PhysicalSchema.Read(node,c);
            PhysicalSchema.Range(c.totalStarCount,1,1e15f,"StellarCalibration totalStarCount");
            if(string.IsNullOrWhiteSpace(c.provenance))throw new ArgumentException("StellarCalibration requires provenance for its counts and luminosity function.");
            return c;
        }
        internal float Luminosity(List<PhysicalStellarType> types)
        {
            double number=0,power=0;foreach(var t in types){number+=t.numberWeight;power+=(double)t.numberWeight*t.luminositySolar;}
            double total=totalStarCount*power/number;
            if(double.IsNaN(total)||double.IsInfinity(total)||total<0||total>1e16)throw new ArgumentException("StellarCalibration bolometric luminosity must be finite and at most 1e16 solar luminosities.");
            return (float)total;
        }
    }
}
