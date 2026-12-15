using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace GalacticDisk
{
    public enum PhysicalProfile { Disk, Gaussian, SersicLike, Ferrers, Halo, Ring, Bar }
    public enum PhysicalVertical { Exponential, SechSquared, Gaussian }
    public enum PhysicalFlareProfile { Linear, Exponential }
    public enum PhysicalArmKind { Logarithmic, Spline, Ring }
    public enum PhysicalToneMap { None, Aces }

    // V3 has its own units/schema. Legacy display colors and intensity never become
    // physical extinction or luminosity implicitly.
    public sealed class PhysicalGalaxyConfig
    {
        public const string NodeName="PhysicalGalaxy";
        public string frameReferenceBody="", presentationLabel="Visible RGB approximation";
        public float frameReferenceHeightKpc=0;
        public Vector3 bandWavelengthNm=new Vector3(650,550,450);
        public Vector3 resolution=new Vector3(128,96,128);
        public Vector3 emissionResolution=Vector3.zero;
        public float volumeRenderScale=1;
        public bool cacheMainMenuFrames=true,continuousStellarSampling=true;
        public bool cacheViewScattering=true,cacheStellarExtinction=true,adaptiveVolumeResolution=true;
        public int scatteringCacheTilePixels=16,scatteringCacheDepth=128;
        public float minimumVolumeRenderScale=.25f;
        internal Vector3 EmissionResolution {get{return emissionResolution.Equals(Vector3.zero)?resolution:emissionResolution;}}
        public float midplaneGridScaleKpc=0.2f;
        public float rayStepKpc=0.12f,haloStepKpc=0.8f,maxOpticalDepthStep=0.15f;
        public int maxSteps=1024;
        public float terminationTransmission=0.00001f;
        public bool singleScattering=false;
        public int scatteringOrders=1;
        public float scatteringRelativeTolerance=0;
        public bool cacheToDisk=false;
        public Vector3 illuminationResolution=new Vector3(20,16,20);
        public int illuminationDirections=12,illuminationSteps=64;
        public float illuminationTerminationTransmission=0.000001f;
        public int stellarSeed=985123,stellarExtinctionSteps=128;
        public float stellarPointSpreadPixels=0.65f,stellarDetailStartPixels=8,stellarDetailFullPixels=64;
        public float displayExposure=200000;
        public PhysicalToneMap toneMapping=PhysicalToneMap.None;
        public Vector3 displayRed=new Vector3(1,0,0),displayGreen=new Vector3(0,1,0),displayBlue=new Vector3(0,0,1);
        public PhysicalObservation observation;
        public readonly List<PhysicalPopulation> populations=new List<PhysicalPopulation>();
        public readonly List<PhysicalDust> dust=new List<PhysicalDust>();
        public readonly List<PhysicalArm> arms=new List<PhysicalArm>();
        public readonly List<PhysicalAssociationConfig> associations=new List<PhysicalAssociationConfig>();
        public readonly List<PhysicalLocalVolumeConfig> localVolumes=new List<PhysicalLocalVolumeConfig>();
        internal static readonly string[] SamplingFields={"sampleCount","sampledLightFraction","maxSampleLuminositySolar","stellarImportanceExponent"};

        public static PhysicalGalaxyConfig Read(ConfigNode node,bool allowEmpty=false)
        {
            if(node==null)throw new ArgumentException("rendererVersion = 3 requires a PhysicalGalaxy node.");
            PhysicalSchema.Children(node,"Population","Dust","Arm","Association","LocalVolume","Observation");
            var c=new PhysicalGalaxyConfig();PhysicalSchema.Read(node,c);
            if(node.GetNodes("Observation").Length>1)throw new ArgumentException("Only one Observation node is allowed.");
            if(node.GetNode("Observation")!=null)c.observation=PhysicalObservation.Read(node.GetNode("Observation"),c.bandWavelengthNm);
            foreach(var n in node.GetNodes("Population"))
            {
                PhysicalSchema.Children(n,"StellarType","Spectrum","StellarCalibration");var p=new PhysicalPopulation();PhysicalSchema.Read(n,p);
                if(n.GetNodes("Spectrum").Length>1)throw new ArgumentException("One Spectrum per Population is supported.");
                if(n.GetNode("Spectrum")!=null)p.spectrum=PhysicalSpectrum.Read(n.GetNode("Spectrum"));
                foreach(var tn in n.GetNodes("StellarType"))p.stellarTypes.Add(PhysicalStellarType.Read(tn));
                if(n.GetNodes("StellarCalibration").Length>1)throw new ArgumentException("One StellarCalibration per Population is supported.");
                if(n.GetNode("StellarCalibration")!=null)p.calibration=PhysicalStellarCalibration.Read(n.GetNode("StellarCalibration"));
                p.Validate();c.populations.Add(p);
            }
            foreach(var n in node.GetNodes("Association")){PhysicalSchema.Children(n);var a=new PhysicalAssociationConfig();PhysicalSchema.Read(n,a);a.Validate();c.associations.Add(a);}
            foreach(var n in node.GetNodes("LocalVolume")){PhysicalSchema.Children(n);var v=new PhysicalLocalVolumeConfig();PhysicalSchema.Read(n,v);v.Validate();c.localVolumes.Add(v);}
            foreach(var n in node.GetNodes("Dust"))
            {
                PhysicalSchema.Children(n,"Cavity","DensityField","SpectralOptics");var d=new PhysicalDust();PhysicalSchema.Read(n,d);
                if(n.GetNodes("SpectralOptics").Length>1)throw new ArgumentException("One SpectralOptics per Dust is supported.");
                if(n.GetNode("SpectralOptics")!=null)d.spectralOptics=PhysicalDustOptics.Read(n.GetNode("SpectralOptics"));
                if(n.GetNodes("DensityField").Length>1)throw new ArgumentException("One DensityField per Dust component is supported; use independent Dust components for separate imports.");
                var input=n.GetNode("DensityField");if(input!=null){PhysicalSchema.Children(input);d.densityField=new PhysicalDensityConfig();PhysicalSchema.Read(input,d.densityField);d.densityField.Validate();}
                foreach(var cn in n.GetNodes("Cavity")){var cavity=new PhysicalCavity();PhysicalSchema.Read(cn,cavity);cavity.Validate();d.cavities.Add(cavity);}
                d.Validate();c.dust.Add(d);
            }
            foreach(var n in node.GetNodes("Arm"))
            {
                PhysicalSchema.Children(n,"Knot","Gap");var a=new PhysicalArm();PhysicalSchema.Read(n,a);
                foreach(var kn in n.GetNodes("Knot")){object value;if(!VolumeConfig.TryParse(typeof(Vector3),kn.GetValue("positionKpc"),out value))throw new ArgumentException("Arm Knot requires positionKpc.");a.knots.Add((Vector3)value);}
                foreach(var gn in n.GetNodes("Gap")){var gap=new PhysicalArmGap();PhysicalSchema.Read(gn,gap);gap.Validate();a.gaps.Add(gap);}
                a.Validate();c.arms.Add(a);
            }
            c.Validate(allowEmpty);return c;
        }
        public ConfigNode ToNode()
        {
            var node=PhysicalSchema.Node(NodeName,this);
            if(observation!=null)node.AddNode(PhysicalSchema.Node("Observation",observation));
            foreach(var a in arms)
            {
                var n=PhysicalSchema.Node("Arm",a);
                foreach(var p in a.knots){var k=new ConfigNode("Knot");k.AddValue("positionKpc",VolumeConfig.Format(p));n.AddNode(k);}
                foreach(var g in a.gaps)n.AddNode(PhysicalSchema.Node("Gap",g));node.AddNode(n);
            }
            foreach(var p in populations){var n=PhysicalSchema.Node("Population",p);foreach(var t in p.stellarTypes)n.AddNode(t.ToNode());if(p.spectrum!=null)n.AddNode(p.spectrum.ToNode());if(p.calibration!=null)n.AddNode(PhysicalSchema.Node("StellarCalibration",p.calibration));node.AddNode(n);}
            foreach(var a in associations)node.AddNode(PhysicalSchema.Node("Association",a));
            foreach(var v in localVolumes)node.AddNode(PhysicalSchema.Node("LocalVolume",v));
            foreach(var d in dust){var n=PhysicalSchema.Node("Dust",d);foreach(var cavity in d.cavities)n.AddNode(PhysicalSchema.Node("Cavity",cavity));if(d.densityField!=null)n.AddNode(PhysicalSchema.Node("DensityField",d.densityField));if(d.spectralOptics!=null)n.AddNode(d.spectralOptics.ToNode());node.AddNode(n);}
            return node;
        }
        public string Export(int indent=1){return PhysicalSchema.Text(ToNode(),indent);}
        internal PhysicalGalaxyConfig Snapshot(){return Read(ToNode());}
        internal string Key {get{return KeyFor(PhysicalDensityInput.Fingerprint);}}
        internal string KeyFor(Func<string,string> fingerprint)
        {
                var node=ToNode();foreach(string name in new[]{"displayExposure","toneMapping","displayRed","displayGreen","displayBlue","presentationLabel","frameReferenceBody","frameReferenceHeightKpc","rayStepKpc","haloStepKpc","maxOpticalDepthStep","maxSteps","terminationTransmission","stellarSeed","stellarExtinctionSteps","stellarPointSpreadPixels","stellarDetailStartPixels","stellarDetailFullPixels"})node.RemoveValue(name);
                node.RemoveNodes("Observation"); // Prepared band coefficients carry spectral changes; distances/presentation do not rebake.
                node.RemoveValue("cacheToDisk");
                node.RemoveValue("volumeRenderScale");node.RemoveValue("cacheMainMenuFrames");node.RemoveValue("continuousStellarSampling");
                foreach(string name in new[]{"cacheViewScattering","cacheStellarExtinction","adaptiveVolumeResolution","scatteringCacheTilePixels","scatteringCacheDepth","minimumVolumeRenderScale"})node.RemoveValue(name);
                foreach(var p in node.GetNodes("Population")){foreach(string name in SamplingFields)p.RemoveValue(name);p.RemoveNodes("StellarType");}
                var key=new StringBuilder(PhysicalSchema.Text(node,0));foreach(var d in dust)if(d.densityField!=null)key.Append("\nDensityContent ").Append(d.name).Append(' ').Append(fingerprint(d.densityField.path));return key.ToString();
        }
        internal string StellarKey {get{return StellarKeyFor(Key);}}
        internal string StellarKeyFor(string physicalKey)
        {
                var b=new StringBuilder(physicalKey).Append("\nstellarSeed=").Append(stellarSeed).Append("\ncontinuousStellarSampling=").Append(continuousStellarSampling);
                if(observation!=null&&observation.spectralRendering)b.Append("\nstellarFilters=").Append(observation.redshift.ToString("R",CultureInfo.InvariantCulture)).Append(' ').Append(VolumeConfig.Format(observation.bandWidthsNm));
                foreach(var p in populations)
                {
                    var n=new ConfigNode("Sampling");n.AddValue("name",p.name);
                    foreach(string field in SamplingFields)n.AddValue(field,VolumeConfig.Format(typeof(PhysicalPopulation).GetField(field).GetValue(p)));
                    foreach(var t in p.stellarTypes)n.AddNode(t.ToNode());b.Append(PhysicalSchema.Text(n,0));
                }
                return b.ToString();
        }
        private void Validate(bool allowEmpty=false)
        {
            PhysicalSchema.Range(volumeRenderScale,.25f,1,"volumeRenderScale");
            PhysicalSchema.Range(minimumVolumeRenderScale,.25f,1,"minimumVolumeRenderScale");PhysicalSchema.Range(scatteringCacheTilePixels,4,64,"scatteringCacheTilePixels");PhysicalSchema.Range(scatteringCacheDepth,32,512,"scatteringCacheDepth");
            PhysicalSchema.Grid(resolution,16,512,"resolution");PhysicalSchema.Grid(illuminationResolution,4,64,"illuminationResolution");
            PhysicalSchema.Finite(emissionResolution,"emissionResolution");
            if(!emissionResolution.Equals(Vector3.zero))PhysicalSchema.Grid(emissionResolution,16,512,"emissionResolution");
            if((double)EmissionResolution.x*EmissionResolution.y*EmissionResolution.z>16777216)throw new ArgumentException("PhysicalGalaxy emissionResolution exceeds 16,777,216 cells.");
            if((double)resolution.x*resolution.y*resolution.z>16777216)throw new ArgumentException("PhysicalGalaxy resolution exceeds 16,777,216 cells.");
            PhysicalSchema.Range(midplaneGridScaleKpc,0.01f,20,"midplaneGridScaleKpc");
            PhysicalSchema.Range(rayStepKpc,0.001f,5,"rayStepKpc");PhysicalSchema.Range(haloStepKpc,rayStepKpc,20,"haloStepKpc");
            PhysicalSchema.Range(maxOpticalDepthStep,0.01f,1,"maxOpticalDepthStep");PhysicalSchema.Range(maxSteps,32,4096,"maxSteps");
            PhysicalSchema.Range(terminationTransmission,0.0000001f,0.001f,"terminationTransmission");
            PhysicalSchema.Range(illuminationDirections,6,32,"illuminationDirections");PhysicalSchema.Range(illuminationSteps,8,512,"illuminationSteps");
            PhysicalSchema.Range(illuminationTerminationTransmission,0.0000001f,0.001f,"illuminationTerminationTransmission");
            PhysicalSchema.Range(scatteringOrders,1,8,"scatteringOrders");PhysicalSchema.Range(scatteringRelativeTolerance,0,0.1f,"scatteringRelativeTolerance");
            if(!singleScattering&&(scatteringOrders!=1||scatteringRelativeTolerance!=0))throw new ArgumentException("Additional scattering orders/tolerance require singleScattering = true.");
            PhysicalSchema.Range(displayExposure,0,1e12f,"displayExposure");
            PhysicalSchema.Range(stellarExtinctionSteps,16,512,"stellarExtinctionSteps");PhysicalSchema.Range(stellarPointSpreadPixels,0.4f,8,"stellarPointSpreadPixels");
            PhysicalSchema.Range(stellarDetailStartPixels,0,4096,"stellarDetailStartPixels");PhysicalSchema.Range(stellarDetailFullPixels,stellarDetailStartPixels+1,8192,"stellarDetailFullPixels");
            PhysicalSchema.Positive(bandWavelengthNm,"bandWavelengthNm");
            if(observation!=null&&observation.spectralRendering)
            {
                foreach(var p in populations)
                {
                    if(p.spectrum==null)throw new ArgumentException("spectralRendering requires a Spectrum on every Population, including '"+p.name+"'.");
                    if(p.spectrum.kind==PhysicalSpectrumKind.StellarMixture)
                    {
                        if(p.stellarTypes.Count==0)throw new ArgumentException("StellarMixture requires StellarTypes on '"+p.name+"'.");
                        foreach(var t in p.stellarTypes)if(t.temperatureKelvin<=0&&t.spectrum==null)throw new ArgumentException("StellarMixture requires temperatureKelvin or Spectrum for every StellarType.");
                    }
                    if(p.sampleCount>0&&p.sampledLightFraction>0)foreach(var t in p.stellarTypes)if(t.temperatureKelvin<=0&&t.spectrum==null)throw new ArgumentException("Spectral stellar sampling requires temperatureKelvin or Spectrum for every StellarType.");
                }
                foreach(var d in dust)
                {
                    if(d.spectralOptics==null)throw new ArgumentException("spectralRendering requires SpectralOptics on every Dust, including '"+d.name+"'.");
                    for(int channel=0;channel<3;channel++){double lo,hi,k,s,g;observation.Band(bandWavelengthNm,channel,out lo,out hi);d.spectralOptics.Average(lo,hi,out k,out s,out g);}
                }
            }
            foreach(var p in populations)if(p.calibration!=null)
            {
                if(observation==null||!observation.spectralRendering||p.spectrum==null||p.spectrum.kind!=PhysicalSpectrumKind.StellarMixture||p.stellarTypes.Count==0)
                    throw new ArgumentException("StellarCalibration requires spectralRendering and a StellarMixture Spectrum with StellarTypes.");
                p.spectrum.bolometricLuminositySolar=p.calibration.Luminosity(p.stellarTypes);
            }
            if(observation==null||!observation.spectralRendering)foreach(var p in populations)if(p.stellarTypes.Exists(t=>t.spectrum!=null))throw new ArgumentException("StellarType Spectrum requires spectralRendering = true.");
            if((populations.Count==0&&!allowEmpty) || populations.Count>24 || dust.Count>12 || arms.Count>24)throw new ArgumentException("V3 requires 1..24 populations, at most 12 dust components and 24 arms.");
            PhysicalSchema.Unique(populations.ConvertAll(p=>p.name),"Population");PhysicalSchema.Unique(dust.ConvertAll(p=>p.name),"Dust");PhysicalSchema.Unique(arms.ConvertAll(p=>p.name),"Arm");
            PhysicalSchema.Unique(associations.ConvertAll(a=>a.name),"Association");
            PhysicalSchema.Unique(localVolumes.ConvertAll(v=>v.name),"LocalVolume");
            if(localVolumes.Count>2)throw new ArgumentException("At most two LocalVolume refinements are supported.");
            double localCells=0;foreach(var v in localVolumes)localCells+=(double)v.resolution.x*v.resolution.y*v.resolution.z;
            if(localCells>4194304)throw new ArgumentException("LocalVolume refinements exceed 4,194,304 total cells.");
            long importedCells=0;foreach(var d in dust)if(d.densityField!=null)importedCells+=PhysicalDensityInput.HeaderCount(d.densityField.path);
            if(importedCells>16777216)throw new ArgumentException("DensityField imports exceed 16,777,216 total cells.");
            if(associations.Count>8)throw new ArgumentException("At most eight shared association sets are supported.");
            var populationNames=new HashSet<string>(populations.ConvertAll(p=>p.name),StringComparer.Ordinal);
            var associationNames=new HashSet<string>(associations.ConvertAll(a=>a.name),StringComparer.Ordinal);
            foreach(var v in localVolumes)if(v.association.Length>0)
            {
                var a=associations.Find(item=>item.name==v.association);
                if(a==null||v.associationIndex>=a.count)throw new ArgumentException("LocalVolume '"+v.name+"' has an invalid association/index.");
            }
            int sampleTotal=0;foreach(var p in populations){sampleTotal+=p.sampleCount;if(p.association.Length>0&&!associationNames.Contains(p.association))throw new ArgumentException("Unknown Association '"+p.association+"' in "+p.name);}
            if(sampleTotal>1000000)throw new ArgumentException("At most 1,000,000 V3 stellar samples per definition are supported.");
            foreach(var a in associations)if(!populationNames.Contains(a.sourcePopulation))throw new ArgumentException("Unknown sourcePopulation '"+a.sourcePopulation+"' in "+a.name);
            var names=new HashSet<string>(arms.ConvertAll(a=>a.name),StringComparer.Ordinal);
            foreach(var p in populations)foreach(string arm in PhysicalSchema.Names(p.arms))if(!names.Contains(arm))throw new ArgumentException("Unknown arm '"+arm+"' in "+p.name);
            foreach(var d in dust)foreach(string arm in PhysicalSchema.Names(d.arms))if(!names.Contains(arm))throw new ArgumentException("Unknown arm '"+arm+"' in "+d.name);
            // Canonical accumulation/cache order is independent of definition order.
            populations.Sort((a,b)=>StringComparer.Ordinal.Compare(a.name,b.name));dust.Sort((a,b)=>StringComparer.Ordinal.Compare(a.name,b.name));arms.Sort((a,b)=>StringComparer.Ordinal.Compare(a.name,b.name));
            associations.Sort((a,b)=>StringComparer.Ordinal.Compare(a.name,b.name));
            localVolumes.Sort((a,b)=>StringComparer.Ordinal.Compare(a.name,b.name));
        }
    }
    public class PhysicalGeometry
    {
        public string name="component",arms="";
        public Vector3 positionKpc=Vector3.zero,rotationDegrees=Vector3.zero;
        public float radialScaleKpc=2.6f,outerRadiusKpc=20,edgeWidthKpc=0.5f,innerHoleKpc=0;
        public PhysicalVertical verticalProfile=PhysicalVertical.Exponential;
        public float scaleHeightKpc=0.3f,flareOnsetKpc=8,flareRatePerKpc=0;
        public PhysicalFlareProfile flareProfile=PhysicalFlareProfile.Linear;
        public float flareReferenceRadiusKpc=8.2f;
        public float warpOnsetKpc=8.5f,warpReferenceRadiusKpc=20,warpAmplitudeKpc=0,warpPhaseDegrees=0,warpPower=1.5f,warpAsymmetry=0;
        public float interarmFraction=1;
        internal Quaternion Rotation {get{return Quaternion.Euler(rotationDegrees);}}
        internal float Midplane(float r,float phi)
        {
            if(r<=warpOnsetKpc || warpAmplitudeKpc==0)return 0;
            float x=(r-warpOnsetKpc)/(warpReferenceRadiusKpc-warpOnsetKpc),a=phi-warpPhaseDegrees*Mathf.Deg2Rad;
            return warpAmplitudeKpc*Mathf.Pow(x,warpPower)*(Mathf.Sin(a)+warpAsymmetry*Mathf.Sin(2*a));
        }
        internal float Height(float r){return flareProfile==PhysicalFlareProfile.Exponential?scaleHeightKpc*Mathf.Exp(flareRatePerKpc*(Mathf.Max(r,flareOnsetKpc)-flareReferenceRadiusKpc)):scaleHeightKpc*(1+flareRatePerKpc*Mathf.Max(0,r-flareOnsetKpc));}
        internal void ValidateGeometry()
        {
            PhysicalSchema.Range(radialScaleKpc,0.0001f,1000,"radialScaleKpc");PhysicalSchema.Range(outerRadiusKpc,0.001f,1000,"outerRadiusKpc");
            PhysicalSchema.Range(edgeWidthKpc,0.0001f,outerRadiusKpc,"edgeWidthKpc");PhysicalSchema.Range(innerHoleKpc,0,outerRadiusKpc,"innerHoleKpc");
            PhysicalSchema.Range(scaleHeightKpc,0.0001f,100,"scaleHeightKpc");PhysicalSchema.Range(flareRatePerKpc,0,5,"flareRatePerKpc");
            PhysicalSchema.Range(flareOnsetKpc,0,1000,"flareOnsetKpc");
            PhysicalSchema.Range(flareReferenceRadiusKpc,0,1000,"flareReferenceRadiusKpc");
            if(flareProfile==PhysicalFlareProfile.Exponential){PhysicalSchema.Range(Height(outerRadiusKpc),0.000001f,1000,"exponential outer scale height in kpc");PhysicalSchema.Range(Height(0),0.000001f,1000,"exponential inner scale height in kpc");}
            PhysicalSchema.Range(warpOnsetKpc,0,1000,"warpOnsetKpc");PhysicalSchema.Range(warpReferenceRadiusKpc,warpOnsetKpc+0.001f,2000,"warpReferenceRadiusKpc");
            PhysicalSchema.Range(warpPower,1,4,"warpPower");PhysicalSchema.Range(warpAsymmetry,-0.8f,0.8f,"warpAsymmetry");PhysicalSchema.Range(warpAmplitudeKpc,-100,100,"warpAmplitudeKpc");
            PhysicalSchema.Range(interarmFraction,0,1,"interarmFraction");
        }
    }
    public sealed class PhysicalPopulation:PhysicalGeometry
    {
        public PhysicalProfile profile=PhysicalProfile.Disk;
        public float luminositySolar=1000000000;
        public Vector3 bandFractions=new Vector3(0.4f,0.35f,0.25f);
        public Vector3 axesKpc=new Vector3(1,0.5f,0.5f);
        public float shapeIndex=1,boxiness=2,ellipsoidCutoff=5;
        public float peanutStrength=0,peanutPeak=0.6f,peanutWidth=0.3f;
        public float ringRadiusKpc=4,ringSigmaKpc=0.5f;
        public bool fineIntegration=true;
        public string provenance="Model assumption";
        public int sampleCount=0;
        public float sampledLightFraction=0,maxSampleLuminositySolar=10000,stellarImportanceExponent=0.5f;
        public string association="";
        public float associationFraction=0;
        public readonly List<PhysicalStellarType> stellarTypes=new List<PhysicalStellarType>();
        public PhysicalSpectrum spectrum;
        public PhysicalStellarCalibration calibration;
        internal void Validate()
        {
            ValidateGeometry();PhysicalSchema.Positive(axesKpc,"axesKpc");PhysicalSchema.Range(luminositySolar,0,1e15f,"luminositySolar");
            PhysicalSchema.Range(Mathf.Max(axesKpc.x,axesKpc.y,axesKpc.z),0.0001f,1000,"axesKpc");
            PhysicalSchema.Nonnegative(bandFractions,"bandFractions");if(bandFractions.x+bandFractions.y+bandFractions.z<=0)throw new ArgumentException("bandFractions must have positive sum.");
            PhysicalSchema.Range(shapeIndex,0.25f,8,"shapeIndex");PhysicalSchema.Range(boxiness,1,6,"boxiness");PhysicalSchema.Range(ellipsoidCutoff,1,20,"ellipsoidCutoff");
            PhysicalSchema.Range(peanutStrength,0,5,"peanutStrength");PhysicalSchema.Range(peanutWidth,0.01f,2,"peanutWidth");PhysicalSchema.Range(peanutPeak,0,3,"peanutPeak");
            PhysicalSchema.Range(ringSigmaKpc,0.0001f,100,"ringSigmaKpc");
            if(profile==PhysicalProfile.Ring)PhysicalSchema.Range(ringRadiusKpc,0,outerRadiusKpc,"ringRadiusKpc");
            if(profile==PhysicalProfile.Bar&&(peanutStrength!=0||PhysicalSchema.Names(arms).Length>0))throw new ArgumentException("Bar uses a planar profile and independent vertical law; model its box/peanut bulge and spiral populations separately.");
            if(profile==PhysicalProfile.Bar)PhysicalSchema.Range(Height(new Vector2(axesKpc.x,axesKpc.z).magnitude),0.000001f,1000,"bar outer scale height in kpc");
            PhysicalSchema.Range(sampleCount,0,1000000,"sampleCount");PhysicalSchema.Range(sampledLightFraction,0,1,"sampledLightFraction");
            PhysicalSchema.Range(maxSampleLuminositySolar,0.0001f,1e8f,"maxSampleLuminositySolar");PhysicalSchema.Range(stellarImportanceExponent,0,1,"stellarImportanceExponent");
            PhysicalSchema.Range(associationFraction,0,1,"associationFraction");
            if(associationFraction>0&&association.Length==0)throw new ArgumentException("associationFraction requires a named Association.");
            PhysicalSchema.Unique(stellarTypes.ConvertAll(t=>t.name),"StellarType");
            if(stellarTypes.Count>24)throw new ArgumentException("At most 24 StellarType nodes per population are supported.");
            stellarTypes.Sort((a,b)=>StringComparer.Ordinal.Compare(a.name,b.name));
        }
    }
    public sealed class PhysicalStellarType
    {
        public string name="type",provenance="Illustrative stellar population, not a catalog or fitted luminosity function";
        public float numberWeight=1,luminositySolar=1,radiusSolar=1,temperatureKelvin=0;
        public Vector3 bandFractions=Vector3.zero;
        public PhysicalSpectrum spectrum;
        internal static PhysicalStellarType Read(ConfigNode node)
        {
            PhysicalSchema.Children(node,"Spectrum");var t=new PhysicalStellarType();PhysicalSchema.Read(node,t);
            if(node.GetNodes("Spectrum").Length>1)throw new ArgumentException("One Spectrum per StellarType is supported.");
            if(node.GetNode("Spectrum")!=null)t.spectrum=PhysicalSpectrum.Read(node.GetNode("Spectrum"));t.Validate();return t;
        }
        internal ConfigNode ToNode(){var n=PhysicalSchema.Node("StellarType",this);if(spectrum!=null)n.AddNode(spectrum.ToNode());return n;}
        internal double Fraction(double lo,double hi){return spectrum==null?PhysicalSpectrum.BlackbodyFraction(temperatureKelvin,lo,hi):spectrum.Fraction(lo,hi);}
        internal void Validate()
        {
            PhysicalSchema.Range(numberWeight,0.0000001f,1e8f,"StellarType numberWeight");PhysicalSchema.Range(luminositySolar,0.000001f,1e8f,"StellarType luminositySolar");
            PhysicalSchema.Range(radiusSolar,0.001f,10000,"radiusSolar");PhysicalSchema.Range(temperatureKelvin,0,100000,"temperatureKelvin");
            if(temperatureKelvin>0&&temperatureKelvin<500)throw new ArgumentException("temperatureKelvin must be zero (use band fractions) or at least 500 K.");
            PhysicalSchema.Nonnegative(bandFractions,"StellarType bandFractions");
            if(spectrum!=null&&spectrum.kind==PhysicalSpectrumKind.StellarMixture)throw new ArgumentException("StellarType Spectrum cannot recursively contain StellarMixture.");
            if(spectrum!=null&&spectrum.bolometricLuminositySolar!=1)throw new ArgumentException("StellarType Spectrum describes shape only: set luminositySolar on the StellarType and leave its Spectrum bolometricLuminositySolar = 1.");
        }
    }
    public sealed class PhysicalAssociationConfig
    {
        public bool continuousPlacement=true;
        public string name="associations",sourcePopulation="",provenance="Procedural associations, not measured HII locations";
        public int count=256,seed=985123;
        public float minSigmaKpc=0.08f,maxSigmaKpc=0.25f,luminosityLogSigma=0.8f;
        public Vector3 placementResolution=new Vector3(96,96,96);
        internal void Validate()
        {
            PhysicalSchema.Range(count,1,4096,"Association count");PhysicalSchema.Range(minSigmaKpc,0.0001f,5,"minSigmaKpc");PhysicalSchema.Range(maxSigmaKpc,minSigmaKpc,10,"maxSigmaKpc");
            PhysicalSchema.Range(luminosityLogSigma,0,3,"luminosityLogSigma");PhysicalSchema.Grid(placementResolution,16,192,"placementResolution");
        }
    }
    public sealed class PhysicalDust:PhysicalGeometry
    {
        public Vector3 extinctionPerKpc=new Vector3(0.8f,1,1.3f),albedo=new Vector3(0.5f,0.55f,0.6f);
        public float referenceRadiusKpc=8.2f,asymmetry=0.45f;
        public float cloudScaleKpc=0.8f,filamentScaleKpc=0.2f,smallScaleKpc=0.05f,structureStrength=0.7f;
        public int seed=1;
        public string provenance="Unmeasured procedural dust; not a survey reconstruction";
        public readonly List<PhysicalCavity> cavities=new List<PhysicalCavity>();
        public PhysicalDensityConfig densityField;
        public PhysicalDustOptics spectralOptics;
        internal void Validate()
        {
            ValidateGeometry();PhysicalSchema.Nonnegative(extinctionPerKpc,"extinctionPerKpc");
            PhysicalSchema.Range(Mathf.Max(extinctionPerKpc.x,extinctionPerKpc.y,extinctionPerKpc.z),0,100000,"extinctionPerKpc");
            PhysicalSchema.Range(referenceRadiusKpc,0,outerRadiusKpc,"referenceRadiusKpc");
            if(referenceRadiusKpc/radialScaleKpc>50)throw new ArgumentException("Dust referenceRadiusKpc / radialScaleKpc exceeds the supported density dynamic range.");
            PhysicalSchema.Range(albedo.x,0,1,"albedo R");PhysicalSchema.Range(albedo.y,0,1,"albedo G");PhysicalSchema.Range(albedo.z,0,1,"albedo B");
            PhysicalSchema.Range(asymmetry,-0.9f,0.9f,"asymmetry");PhysicalSchema.Range(structureStrength,0,3,"structureStrength");
            PhysicalSchema.Range(cloudScaleKpc,0.001f,100,"cloudScaleKpc");PhysicalSchema.Range(filamentScaleKpc,0.001f,100,"filamentScaleKpc");PhysicalSchema.Range(smallScaleKpc,0.001f,100,"smallScaleKpc");
        }
    }
    public sealed class PhysicalCavity
    {
        public Vector3 positionKpc=Vector3.zero,axesKpc=Vector3.one,rotationDegrees=Vector3.zero;
        public float remainingFraction=0.05f,edgeFraction=0.2f;
        public string provenance="Unmeasured analytic cavity";
        internal void Validate(){PhysicalSchema.Positive(axesKpc,"cavity axesKpc");PhysicalSchema.Range(remainingFraction,0,1,"remainingFraction");PhysicalSchema.Range(edgeFraction,0.01f,1,"edgeFraction");}
    }
    public sealed class PhysicalArm
    {
        public string name="arm",provenance="Procedural centerline, not a measured map";
        public PhysicalArmKind kind=PhysicalArmKind.Logarithmic;
        public float referenceRadiusKpc=8,phaseDegrees=0,pitchDegrees=13.5f,pitchGradientDegreesPerKpc=0;
        public float startRadiusKpc=3,endRadiusKpc=18,widthKpc=0.3f,strength=1,taperKpc=0.5f;
        public float startAngleDegrees=0,endAngleDegrees=360;
        public readonly List<Vector3> knots=new List<Vector3>();
        public readonly List<PhysicalArmGap> gaps=new List<PhysicalArmGap>();
        internal void Validate()
        {
            PhysicalSchema.Range(startRadiusKpc,0.01f,1000,"arm startRadiusKpc");PhysicalSchema.Range(endRadiusKpc,startRadiusKpc+0.001f,2000,"arm endRadiusKpc");
            PhysicalSchema.Range(widthKpc,0.001f,50,"arm widthKpc");PhysicalSchema.Range(strength,0,100,"arm strength");PhysicalSchema.Range(taperKpc,0.001f,100,"arm taperKpc");
            PhysicalSchema.Range(Mathf.Abs(pitchDegrees),3,75,"absolute pitchDegrees");PhysicalSchema.Range(pitchGradientDegreesPerKpc,-5,5,"pitchGradientDegreesPerKpc");
            PhysicalSchema.Range(referenceRadiusKpc,0.01f,2000,"referenceRadiusKpc");
            if(kind==PhysicalArmKind.Spline && knots.Count<2)throw new ArgumentException("Spline Arm requires at least two Knot nodes.");
            foreach(var p in knots)PhysicalSchema.Finite(p,"Knot positionKpc");
        }
    }
    public sealed class PhysicalArmGap
    {
        public float startKpc=5,endKpc=6,depth=1,edgeKpc=0.2f;
        internal void Validate(){PhysicalSchema.Range(endKpc,startKpc+0.001f,2000,"gap endKpc");PhysicalSchema.Range(depth,0,1,"gap depth");PhysicalSchema.Range(edgeKpc,0.001f,100,"gap edgeKpc");}
    }
    internal static class PhysicalSchema
    {
        internal static bool Scalar(Type t){return t==typeof(string)||t==typeof(float)||t==typeof(int)||t==typeof(bool)||t==typeof(Vector3)||t.IsEnum;}
        internal static Vector3 Fractions(Vector3 value){double sum=(double)value.x+value.y+value.z;return new Vector3((float)(value.x/sum),(float)(value.y/sum),(float)(value.z/sum));}
        internal static void Read(ConfigNode node,object target)
        {
            var known=new HashSet<string>(StringComparer.Ordinal);var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var field in target.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public))if(Scalar(field.FieldType))known.Add(field.Name);
            foreach(ConfigNode.Value value in node.values)
            {
                if(!known.Contains(value.name))throw new ArgumentException("Unknown field '"+value.name+"' in "+node.name+".");
                if(!seen.Add(value.name))throw new ArgumentException("Duplicate field '"+value.name+"' in "+node.name+".");
            }
            foreach(var field in target.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public))
            {
                if(!Scalar(field.FieldType)||!node.HasValue(field.Name))continue;
                object value;string raw=node.GetValue(field.Name);
                if(field.FieldType==typeof(string))value=raw.Trim();
                else if(field.FieldType.IsEnum){try{value=Enum.Parse(field.FieldType,raw,true);if(!Enum.IsDefined(field.FieldType,value))throw new ArgumentException();}catch{throw new ArgumentException("Invalid "+node.name+" "+field.Name+": "+raw);}}
                else if(!VolumeConfig.TryParse(field.FieldType,raw,out value))throw new ArgumentException("Invalid "+node.name+" "+field.Name+": "+raw);
                if(value is float)Finite((float)value,field.Name);if(value is Vector3)Finite((Vector3)value,field.Name);
                field.SetValue(target,value);
            }
        }
        internal static void Children(ConfigNode node,params string[] allowed)
        {foreach(var child in node.GetNodes())if(Array.IndexOf(allowed,child.name)<0)throw new ArgumentException("Unknown node '"+child.name+"' in "+node.name+".");}
        internal static ConfigNode Node(string name,object value)
        {var n=new ConfigNode(name);foreach(var f in value.GetType().GetFields(BindingFlags.Public|BindingFlags.Instance))if(Scalar(f.FieldType))n.AddValue(f.Name,VolumeConfig.Format(f.GetValue(value)));return n;}
        internal static string Text(ConfigNode node,int indent)
        {
            // Export from our own scalar objects through ConfigNode's canonical text.
            string raw=node.ToString();var b=new StringBuilder();foreach(string line in raw.Replace("\r","").Split('\n'))if(line.Length>0)b.Append(new string(' ',indent*4)).Append(line).Append('\n');return b.ToString();
        }
        internal static string[] Names(string text){var result=new List<string>();foreach(string name in text.Split(new[]{',',';'},StringSplitOptions.RemoveEmptyEntries))if(name.Trim().Length>0)result.Add(name.Trim());return result.ToArray();}
        internal static void Unique(List<string> names,string type){var set=new HashSet<string>(StringComparer.Ordinal);foreach(var name in names)if(string.IsNullOrWhiteSpace(name)||!set.Add(name))throw new ArgumentException(type+" names must be nonempty and unique.");}
        internal static void Grid(Vector3 size,int min,int max,string name){foreach(float v in new[]{size.x,size.y,size.z}){Range(v,min,max,name);if(v!=Mathf.Round(v))throw new ArgumentException(name+" dimensions must be integers.");}}
        internal static void Finite(float v,string n){if(float.IsNaN(v)||float.IsInfinity(v))throw new ArgumentException(n+" must be finite.");}
        internal static void Finite(Vector3 v,string n){Finite(v.x,n);Finite(v.y,n);Finite(v.z,n);}
        internal static void Range(float v,float lo,float hi,string n){Finite(v,n);if(v<lo||v>hi)throw new ArgumentException(n+" must be between "+lo+" and "+hi+".");}
        internal static void Positive(Vector3 v,string n){Finite(v,n);if(v.x<=0||v.y<=0||v.z<=0)throw new ArgumentException(n+" must be positive.");}
        internal static void Nonnegative(Vector3 v,string n){Finite(v,n);if(v.x<0||v.y<0||v.z<0)throw new ArgumentException(n+" must be nonnegative.");}
    }
}
