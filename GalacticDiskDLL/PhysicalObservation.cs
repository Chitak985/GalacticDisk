using System;
using UnityEngine;

namespace GalacticDisk
{
    public enum PhysicalDistanceMode { Local, Explicit, FlatLambdaCDM }
    public enum PhysicalObservationInput { Intrinsic, AlreadyObserved }
    public enum PhysicalPresentation { OpticalApproximation, InfraredFalseColor, UserDefined }
    public sealed class PhysicalObservation
    {
        public bool spectralRendering=false;
        public bool exactSrgbConversion=false;
        public bool boundedRayCoordinates=false;
        public Vector3 bandWidthsNm=new Vector3(100,100,100);
        public float redshift=0;
        public PhysicalDistanceMode distanceMode=PhysicalDistanceMode.Local;
        public PhysicalObservationInput input=PhysicalObservationInput.Intrinsic;
        public PhysicalPresentation presentation=PhysicalPresentation.OpticalApproximation;
        public float angularDiameterDistanceMpc=0,luminosityDistanceMpc=0,gameReferenceDistanceMpc=0;
        public float hubbleKmPerSecPerMpc=70,omegaMatter=0.3f;
        public string provenance="User-supplied static morphology; no automatic epoch evolution";
        internal static PhysicalObservation Read(ConfigNode node,Vector3 centers)
        {
            PhysicalSchema.Children(node);var o=new PhysicalObservation();PhysicalSchema.Read(node,o);
            PhysicalSchema.Range(o.redshift,0,30,"Observation redshift");PhysicalSchema.Range(o.hubbleKmPerSecPerMpc,1,200,"hubbleKmPerSecPerMpc");PhysicalSchema.Range(o.omegaMatter,0,1,"omegaMatter");
            PhysicalSchema.Nonnegative(new Vector3(o.angularDiameterDistanceMpc,o.luminosityDistanceMpc,o.gameReferenceDistanceMpc),"Observation distances");
            if(o.spectralRendering)
            {
                if(o.input==PhysicalObservationInput.AlreadyObserved)throw new ArgumentException("AlreadyObserved input disables spectralRendering: observed bands must not be redshifted a second time.");
                PhysicalSchema.Positive(o.bandWidthsNm,"Observation bandWidthsNm");
                for(int i=0;i<3;i++)if(o.bandWidthsNm[i]>=2*centers[i])throw new ArgumentException("Observation filters must have positive wavelength edges.");
            }
            if(o.distanceMode==PhysicalDistanceMode.Local)
            {
                if(o.angularDiameterDistanceMpc!=0||o.luminosityDistanceMpc!=0||o.gameReferenceDistanceMpc!=0)throw new ArgumentException("Observation Local distances must be zero; use Explicit or FlatLambdaCDM for angular/distance mapping.");
            }
            else
            {
                PhysicalSchema.Range(o.gameReferenceDistanceMpc,1e-6f,1e9f,"gameReferenceDistanceMpc");
                if(o.distanceMode==PhysicalDistanceMode.Explicit)PhysicalSchema.Range(o.angularDiameterDistanceMpc,1e-6f,1e9f,"angularDiameterDistanceMpc");
                else if(o.redshift<=0||o.angularDiameterDistanceMpc!=0||o.luminosityDistanceMpc!=0)throw new ArgumentException("FlatLambdaCDM requires redshift > 0 and derives both distances; omit explicit distances.");
            }
            double da,dl;o.Distances(out da,out dl);
            if(o.luminosityDistanceMpc>0)PhysicalSchema.Range(o.luminosityDistanceMpc,1e-6f,1e9f,"luminosityDistanceMpc");
            if(o.distanceMode!=PhysicalDistanceMode.Local&&dl<da)throw new ArgumentException("For nonnegative redshift luminosity distance must be at least angular-diameter distance.");
            double scale=o.GeometryScale;if(double.IsNaN(scale)||double.IsInfinity(scale)||scale<1e-8||scale>1e8)throw new ArgumentException("Observation angular mapping exceeds the supported scale ratio (1e-8..1e8).");
            if(o.RadianceScale>1e20)throw new ArgumentException("Observation brightness distance ratio exceeds the supported dynamic range.");
            if(!o.spectralRendering&&o.redshift>0&&o.input==PhysicalObservationInput.Intrinsic)throw new ArgumentException("Intrinsic redshift > 0 requires spectralRendering and explicit population spectra; three fixed RGB values cannot supply a spectral K-correction.");
            return o;
        }
        internal void Distances(out double da,out double dl)
        {
            if(distanceMode==PhysicalDistanceMode.Local){da=dl=0;return;}
            if(distanceMode==PhysicalDistanceMode.Explicit)da=angularDiameterDistanceMpc;
            else
            {
                // Flat matter+Lambda FLRW model (radiation/neutrinos not included).
                const int steps=4096;double h=redshift/(double)steps,sum=0;
                for(int i=0;i<=steps;i++){double z=i*h;double f=1/Math.Sqrt(omegaMatter*Math.Pow(1+z,3)+1-omegaMatter);sum+=f*(i==0||i==steps?1:(i%2==0?2:4));}
                da=299792.458/hubbleKmPerSecPerMpc*sum*h/3/(1.0+redshift);
            }
            dl=distanceMode==PhysicalDistanceMode.Explicit&&luminosityDistanceMpc>0?luminosityDistanceMpc:da*(1.0+redshift)*(1.0+redshift);
        }
        internal double GeometryScale {get{if(distanceMode==PhysicalDistanceMode.Local)return 1;double da,dl;Distances(out da,out dl);return gameReferenceDistanceMpc/da;}}
        internal double RadianceScale
        {
            get
            {
                if(input==PhysicalObservationInput.AlreadyObserved)return 1;
                if(distanceMode==PhysicalDistanceMode.Local)return 1/Math.Pow(1.0+redshift,4);
                double da,dl;Distances(out da,out dl);return (da/dl)*(da/dl);
            }
        }
        internal void Band(Vector3 centers,int channel,out double lo,out double hi){double shift=1.0+redshift;lo=(centers[channel]-bandWidthsNm[channel]*0.5)/shift;hi=(centers[channel]+bandWidthsNm[channel]*0.5)/shift;}
        internal static PhysicalGalaxyConfig Prepare(PhysicalGalaxyConfig source)
        {
            var o=source.observation;if(o==null||!o.spectralRendering)return source;
            var c=source.Snapshot();o=c.observation;
            foreach(var p in c.populations)
            {
                if(p.spectrum==null)throw new ArgumentException("spectralRendering requires a Spectrum on every Population, including '"+p.name+"'.");
                Vector3 power=Vector3.zero;
                for(int channel=0;channel<3;channel++){double lo,hi;o.Band(c.bandWavelengthNm,channel,out lo,out hi);power[channel]=(float)(p.spectrum.bolometricLuminositySolar*p.spectrum.Fraction(lo,hi,p.stellarTypes));}
                double sum=(double)power.x+power.y+power.z;
                if(sum>1e15)throw new ArgumentException("Spectrum of '"+p.name+"' exceeds the renderer's 1e15 solar-power band budget.");
                // A line-only population can be completely outside all observed bands.
                p.luminositySolar=(float)sum;p.bandFractions=sum>0?power:Vector3.one;
            }
            foreach(var d in c.dust)
            {
                if(d.spectralOptics==null)throw new ArgumentException("spectralRendering requires SpectralOptics on every Dust, including '"+d.name+"'.");
                double totalS=0,totalMoment=0;
                for(int channel=0;channel<3;channel++){double lo,hi,k,s,g;o.Band(c.bandWavelengthNm,channel,out lo,out hi);d.spectralOptics.Average(lo,hi,out k,out s,out g);d.extinctionPerKpc[channel]=(float)k;d.albedo[channel]=(float)(k>0?s/k:0);totalS+=s;totalMoment+=g;}
                d.asymmetry=(float)(totalS>0?totalMoment/totalS:0);
            }
            return c;
        }
        internal static Vector3 StellarBands(PhysicalStellarType t,PhysicalPopulation p,PhysicalGalaxyConfig c)
        {
            if(c.observation==null||!c.observation.spectralRendering||(t.temperatureKelvin<=0&&t.spectrum==null))return PhysicalStellarMath.Bands(t,p,c.bandWavelengthNm);
            Vector3 values=Vector3.zero;for(int channel=0;channel<3;channel++){double lo,hi;c.observation.Band(c.bandWavelengthNm,channel,out lo,out hi);values[channel]=(float)t.Fraction(lo,hi);}
            // A type's luminosity is bolometric in spectral mode. Retain the
            // captured fraction instead of forcing a cool and hot type to put
            // equal fractions of their total power into the observing window.
            return values;
        }
    }
}
