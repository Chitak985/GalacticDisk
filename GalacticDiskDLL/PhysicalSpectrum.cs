using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    public enum PhysicalSpectrumKind { Blackbody, Tabulated, Lines, StellarMixture }
    public sealed class PhysicalSpectralPoint
    {
        public float wavelengthNm=550,relativePerNm=1;
    }
    public sealed class PhysicalSpectralLine
    {
        public float wavelengthNm=656.28f,sigmaNm=0.1f,relativeLuminosity=1;
    }
    public sealed class PhysicalSpectrum
    {
        public PhysicalSpectrumKind kind=PhysicalSpectrumKind.Blackbody;
        public float bolometricLuminositySolar=1,temperatureKelvin=5772;
        public float representedBolometricFraction=1;
        public string provenance="Illustrative spectrum, not calibrated population synthesis";
        public readonly List<PhysicalSpectralPoint> points=new List<PhysicalSpectralPoint>();
        public readonly List<PhysicalSpectralLine> lines=new List<PhysicalSpectralLine>();
        internal static PhysicalSpectrum Read(ConfigNode node)
        {
            PhysicalSchema.Children(node,"Point","Line");var s=new PhysicalSpectrum();PhysicalSchema.Read(node,s);
            foreach(var n in node.GetNodes("Point")){PhysicalSchema.Children(n);var p=new PhysicalSpectralPoint();PhysicalSchema.Read(n,p);PhysicalSchema.Range(p.wavelengthNm,0.01f,1e8f,"Spectrum wavelengthNm");PhysicalSchema.Range(p.relativePerNm,0,1e20f,"relativePerNm");s.points.Add(p);}
            foreach(var n in node.GetNodes("Line")){PhysicalSchema.Children(n);var p=new PhysicalSpectralLine();PhysicalSchema.Read(n,p);PhysicalSchema.Range(p.wavelengthNm,0.01f,1e8f,"Line wavelengthNm");PhysicalSchema.Range(p.sigmaNm,0.000001f,1e7f,"Line sigmaNm");PhysicalSchema.Range(p.relativeLuminosity,0,1e20f,"relativeLuminosity");s.lines.Add(p);}
            PhysicalSchema.Range(s.bolometricLuminositySolar,0,1e16f,"bolometricLuminositySolar");
            PhysicalSchema.Range(s.representedBolometricFraction,0.0000001f,1,"representedBolometricFraction");
            if(s.representedBolometricFraction!=1&&(s.kind==PhysicalSpectrumKind.Blackbody||s.kind==PhysicalSpectrumKind.StellarMixture))throw new ArgumentException("representedBolometricFraction applies only to Tabulated or Lines spectra.");
            if(s.kind==PhysicalSpectrumKind.Blackbody){PhysicalSchema.Range(s.temperatureKelvin,1,1e7f,"Spectrum temperatureKelvin");if(s.points.Count+s.lines.Count>0)throw new ArgumentException("Blackbody Spectrum has no Point/Line children.");}
            if(s.kind==PhysicalSpectrumKind.StellarMixture&&s.points.Count+s.lines.Count>0)throw new ArgumentException("StellarMixture uses the owning Population's StellarTypes, without Point/Line children.");
            if(s.kind==PhysicalSpectrumKind.Tabulated)
            {
                if(s.points.Count<2||s.points.Count>4096||s.lines.Count>0)throw new ArgumentException("Tabulated Spectrum requires 2..4096 Points and no Lines.");
                s.points.Sort((a,b)=>a.wavelengthNm.CompareTo(b.wavelengthNm));double norm=0;
                for(int i=1;i<s.points.Count;i++){var a=s.points[i-1];var b=s.points[i];if(b.wavelengthNm<=a.wavelengthNm)throw new ArgumentException("Spectrum wavelengths must be distinct.");norm+=(b.wavelengthNm-a.wavelengthNm)*((double)a.relativePerNm+b.relativePerNm)*0.5;}
                if(norm<=0)throw new ArgumentException("Tabulated Spectrum has zero luminosity.");
            }
            if(s.kind==PhysicalSpectrumKind.Lines)
            {
                if(s.lines.Count<1||s.lines.Count>256||s.points.Count>0)throw new ArgumentException("Lines Spectrum requires 1..256 Lines and no Points.");
                s.lines.Sort((a,b)=>{int n=a.wavelengthNm.CompareTo(b.wavelengthNm);if(n==0)n=a.sigmaNm.CompareTo(b.sigmaNm);return n==0?a.relativeLuminosity.CompareTo(b.relativeLuminosity):n;});
                double sum=0;foreach(var line in s.lines)sum+=line.relativeLuminosity;if(sum<=0)throw new ArgumentException("Lines Spectrum has zero luminosity.");
            }
            return s;
        }
        internal ConfigNode ToNode()
        {
            var n=PhysicalSchema.Node("Spectrum",this);foreach(var p in points)n.AddNode(PhysicalSchema.Node("Point",p));foreach(var p in lines)n.AddNode(PhysicalSchema.Node("Line",p));return n;
        }
        internal double Fraction(double lo,double hi,List<PhysicalStellarType> types=null)
        {
            if(kind==PhysicalSpectrumKind.Blackbody)return BlackbodyFraction(temperatureKelvin,lo,hi);
            if(kind==PhysicalSpectrumKind.StellarMixture)
            {
                if(types==null||types.Count==0)throw new ArgumentException("StellarMixture requires the owning Population's temperature-based StellarTypes.");
                double power=0,mixtureBand=0;foreach(var type in types){double weight=(double)type.numberWeight*type.luminositySolar;power+=weight;mixtureBand+=weight*type.Fraction(lo,hi);}return mixtureBand/power;
            }
            if(kind==PhysicalSpectrumKind.Lines)
            {
                double sum=0,value=0;foreach(var line in lines){double normalization=0.5*(1+PhysicalStellarMath.Erf(line.wavelengthNm/(Math.Sqrt(2)*line.sigmaNm)));sum+=line.relativeLuminosity;
                    double mass=0.5*(PhysicalStellarMath.Erf((hi-line.wavelengthNm)/(Math.Sqrt(2)*line.sigmaNm))-PhysicalStellarMath.Erf((Math.Max(0,lo)-line.wavelengthNm)/(Math.Sqrt(2)*line.sigmaNm)));value+=line.relativeLuminosity*mass/normalization;}return representedBolometricFraction*Math.Max(0,value/sum);
            }
            double total=0,captured=0;
            for(int i=1;i<points.Count;i++)
            {
                var a=points[i-1];var b=points[i];double span=b.wavelengthNm-a.wavelengthNm;total+=span*((double)a.relativePerNm+b.relativePerNm)*0.5;
                double left=Math.Max(lo,a.wavelengthNm),right=Math.Min(hi,b.wavelengthNm);if(right<=left)continue;
                double slope=((double)b.relativePerNm-a.relativePerNm)/span;
                captured+=(right-left)*(a.relativePerNm+slope*((left+right)*0.5-a.wavelengthNm));
            }
            return representedBolometricFraction*Math.Max(0,captured/total);
        }
        // Planck energy integral, normalized over all positive wavelengths. Simpson
        // integration is in log x (x=hc/lambda/kT), avoiding Wien/Rayleigh overflow.
        internal static double BlackbodyFraction(double temperature,double loNm,double hiNm)
        {
            double lo=Math.Max(1e-12,0.014387768775039337/(hiNm*1e-9*temperature)),hi=Math.Min(750,0.014387768775039337/(loNm*1e-9*temperature));
            if(hi<=lo)return 0;double a=Math.Log(lo),b=Math.Log(hi);int steps=Math.Max(16,(int)Math.Ceiling((b-a)*64));if((steps&1)!=0)steps++;
            double h=(b-a)/steps,sum=0;
            for(int i=0;i<=steps;i++){double x=Math.Exp(a+i*h),den=x<0.0001?x*(1+x/2+x*x/6):Math.Exp(x)-1;double f=x>700?0:Math.Pow(x,4)/den;sum+=f*(i==0||i==steps?1:(i%2==0?2:4));}
            return Math.Max(0,Math.Min(1,sum*h/3/(Math.Pow(Math.PI,4)/15)));
        }
    }
    public sealed class PhysicalDustOpticalPoint
    {
        public float wavelengthNm=550,extinctionPerKpc=1,albedo=0.5f,asymmetry=0.4f;
    }
    public sealed class PhysicalDustOptics
    {
        public string provenance="User-supplied differential extinction / albedo / HG g";
        public readonly List<PhysicalDustOpticalPoint> points=new List<PhysicalDustOpticalPoint>();
        internal static PhysicalDustOptics Read(ConfigNode node)
        {
            PhysicalSchema.Children(node,"Point");var result=new PhysicalDustOptics();PhysicalSchema.Read(node,result);
            foreach(var n in node.GetNodes("Point"))
            {
                PhysicalSchema.Children(n);var p=new PhysicalDustOpticalPoint();PhysicalSchema.Read(n,p);PhysicalSchema.Range(p.wavelengthNm,0.01f,1e8f,"SpectralOptics wavelengthNm");PhysicalSchema.Range(p.extinctionPerKpc,0,100000,"SpectralOptics extinctionPerKpc");PhysicalSchema.Range(p.albedo,0,1,"SpectralOptics albedo");PhysicalSchema.Range(p.asymmetry,-0.9f,0.9f,"SpectralOptics asymmetry");result.points.Add(p);
            }
            if(result.points.Count<2||result.points.Count>4096)throw new ArgumentException("SpectralOptics requires 2..4096 Points.");
            result.points.Sort((a,b)=>a.wavelengthNm.CompareTo(b.wavelengthNm));for(int i=1;i<result.points.Count;i++)if(result.points[i].wavelengthNm<=result.points[i-1].wavelengthNm)throw new ArgumentException("SpectralOptics wavelengths must be distinct.");return result;
        }
        internal ConfigNode ToNode(){var n=PhysicalSchema.Node("SpectralOptics",this);foreach(var p in points)n.AddNode(PhysicalSchema.Node("Point",p));return n;}
        internal void Average(double lo,double hi,out double k,out double s,out double moment)
        {
            if(lo<points[0].wavelengthNm||hi>points[points.Count-1].wavelengthNm)throw new ArgumentException("SpectralOptics must cover all emitted-frame filter edges; extrapolation is not assumed.");
            k=s=moment=0;
            for(int i=1;i<points.Count;i++)
            {
                var a=points[i-1];var b=points[i];double left=Math.Max(lo,a.wavelengthNm),right=Math.Min(hi,b.wavelengthNm);if(right<=left)continue;
                // Two-point Gauss-Legendre exactly integrates the cubic product k*w*g
                // when all three supplied quantities interpolate linearly.
                for(int j=0;j<2;j++)
                {
                    double x=(left+right)*0.5+(j==0?-1:1)*(right-left)/(2*Math.Sqrt(3)),t=(x-a.wavelengthNm)/(b.wavelengthNm-a.wavelengthNm),weight=(right-left)*0.5/(hi-lo);
                    double opacity=a.extinctionPerKpc+t*(b.extinctionPerKpc-a.extinctionPerKpc),albedo=a.albedo+t*(b.albedo-a.albedo),g=a.asymmetry+t*(b.asymmetry-a.asymmetry);
                    k+=weight*opacity;s+=weight*opacity*albedo;moment+=weight*opacity*albedo*g;
                }
            }
        }
    }
}
