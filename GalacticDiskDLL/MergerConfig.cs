using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace GalacticDisk
{
    // All lengths in merger curves are fractions of the bodies' center separation.
    public sealed class MergerConfig
    {
        public const string NodeName = "GalacticDiskMergerDefinition";
        public string name = "Galaxy merger", mergerBody1, mergerBody2;
        public int rendererVersion=2;
        public PhysicalGalaxyConfig physical;
        public bool silenceNoBodyError;
        public bool enableBridge = true;
        public float bridgeWidth = 0.07f, bridgeThickness = 0.018f, bridgeDensity = 1f;
        public Color color = new Color(1f, 0.85f, 0.65f, 0.65f);
        public float volumeIntensity = 12f, volumeExposure = 1f, clumpiness = 0.7f;
        public float dustOpacity = 12f, dustScattering = 0.05f;
        public Color dustColor = new Color(0.23f, 0.11f, 0.045f, 0.8f);
        public float starFormationStrength = 0.4f;
        public Color starFormingRegionColor = new Color(1f, 0.12f, 0.2f, 0.8f);
        public Color youngStarColor = new Color(0.45f, 0.65f, 1f, 0.8f);
        public int starCount = 1500, seed = 17041, volumeSteps = 128, bridgeResolution = 128, starDustSamples = 4;
        public float minStarSize = 0.00025f, maxStarSize = 0.0008f, starBrightness = 1f;
        public float distortion1, distortion2, warp1, warp2, distortionStart = 0.4f;
        public float insideOpacityMultiplier = 1f, atmosphereOpacityMultiplier = 1f, atmosphereNightOpacityMultiplier = 1f;
        public bool enableDistantDots = true;
        public float distantDotStartPixels = 12f, distantDotEndPixels = 4f, distantDotSize = 3f, distantDotBrightness = 1f;
        public readonly List<MergerCurve> curves = new List<MergerCurve>();

        public static MergerConfig FromConfigNode(ConfigNode node)
        {
            if (node == null || node.name != NodeName) throw new ArgumentException("Expected " + NodeName);
            var c = new MergerConfig();
            foreach (FieldInfo field in typeof(MergerConfig).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.Name == "curves" || !node.HasValue(field.Name)) continue;
                if (field.FieldType == typeof(string)) field.SetValue(c, node.GetValue(field.Name).Trim());
                else
                {
                    object value;
                    if (!VolumeConfig.TryParse(field.FieldType, node.GetValue(field.Name), out value))
                        throw new ArgumentException("Invalid merger value: " + field.Name);
                    field.SetValue(c, value);
                }
            }
            if (!node.HasValue("atmosphereNightOpacityMultiplier")) c.atmosphereNightOpacityMultiplier = c.atmosphereOpacityMultiplier;
            c.Validate();
            if(c.rendererVersion==3)
            {
                if(node.GetNodes("PhysicalGalaxy").Length>1)throw new ArgumentException("A V3 merger accepts one PhysicalGalaxy settings/structure node.");
                if(node.GetNodes("Bridge").Length+node.GetNodes("TidalTail").Length>0)throw new ArgumentException("V3 mergers use PhysicalGalaxy spline arms and populations; legacy Bridge/TidalTail nodes require rendererVersion = 2.");
                if(node.GetNode("PhysicalGalaxy")!=null)c.physical=PhysicalGalaxyConfig.Read(node.GetNode("PhysicalGalaxy"),true);
                return c;
            }
            ConfigNode[] bridges = node.GetNodes("Bridge");
            if (bridges.Length > 1) throw new ArgumentException("Use one Bridge node, and TidalTail nodes for extra curves.");
            if (c.enableBridge)
                c.curves.Add(bridges.Length == 1 ? MergerCurve.Read(bridges[0], c, false) : MergerCurve.DefaultBridge(c));
            foreach (ConfigNode tail in node.GetNodes("TidalTail")) c.curves.Add(MergerCurve.Read(tail, c, true));
            if (c.curves.Count > 24) throw new ArgumentException("A merger supports at most 24 bridge/tail curves.");
            return c;
        }

        private void Validate()
        {
            if(rendererVersion!=2&&rendererVersion!=3)throw new ArgumentException("Merger rendererVersion must be 2 or 3.");
            if (string.IsNullOrEmpty(mergerBody1) || string.IsNullOrEmpty(mergerBody2) || mergerBody1 == mergerBody2)
                throw new ArgumentException("mergerBody1 and mergerBody2 must name two different bodies.");
            foreach (FieldInfo field in typeof(MergerConfig).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.FieldType == typeof(float)) Finite((float)field.GetValue(this), field.Name);
                if (field.FieldType == typeof(Color)) ValidateColor((Color)field.GetValue(this), field.Name);
            }
            Range(bridgeWidth, 0.001f, 1f, "bridgeWidth"); Range(bridgeThickness, 0.001f, 1f, "bridgeThickness");
            Range(bridgeDensity, 0, 20, "bridgeDensity"); Range(volumeIntensity, 0, 50, "volumeIntensity");
            Range(volumeExposure, 0.1f, 4, "volumeExposure"); Range(clumpiness, 0, 1, "clumpiness");
            Range(dustOpacity, 0, 80, "dustOpacity"); Range(dustScattering, 0, 1, "dustScattering");
            Range(starFormationStrength, 0, 8, "starFormationStrength"); Range(starCount, 0, 200000, "starCount");
            Range(volumeSteps, 32, 192, "volumeSteps"); Range(bridgeResolution, 32, 192, "bridgeResolution");
            Range(starDustSamples, 0, 12, "starDustSamples"); Range(minStarSize, 0.000001f, 0.05f, "minStarSize");
            Range(maxStarSize, minStarSize, 0.05f, "maxStarSize"); Range(starBrightness, 0, 8, "starBrightness");
            Range(distortion1, 0, 1.5f, "distortion1"); Range(distortion2, 0, 1.5f, "distortion2");
            Range(warp1, -0.5f, 0.5f, "warp1"); Range(warp2, -0.5f, 0.5f, "warp2");
            Range(distortionStart, 0.1f, 0.9f, "distortionStart");
            if (insideOpacityMultiplier < 0 || atmosphereOpacityMultiplier < 0 || atmosphereNightOpacityMultiplier < 0)
                throw new ArgumentException("Merger opacity multipliers must be nonnegative.");
            DistantGalaxy.Validate(DotConfig());
        }

        internal GalaxyConfig DotConfig()
        {
            return new GalaxyConfig { planet = name, galaxyRadius = 1, objectScale = 1, starCount = 0,
                renderMode = DiskRenderMode.Volumetric, colorBulge = color, colorArms = color, colorInterarm = color,
                enableDistantDots = enableDistantDots, distantDotStartPixels = distantDotStartPixels,
                distantDotEndPixels = distantDotEndPixels, distantDotSize = distantDotSize, distantDotBrightness = distantDotBrightness,
                insideOpacityMultiplier = 1, atmosphereOpacityMultiplier = atmosphereOpacityMultiplier,
                atmosphereNightOpacityMultiplier = atmosphereNightOpacityMultiplier };
        }
        internal static void Finite(float value, string name)
        { if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentException(name + " must be finite."); }
        internal static void Range(float value, float min, float max, string name)
        { Finite(value, name); if (value < min || value > max) throw new ArgumentException(name + " must be between " + min + " and " + max + "."); }
        internal static void ValidateColor(Color color, string name)
        { Range(color.r, 0, 8, name); Range(color.g, 0, 8, name); Range(color.b, 0, 8, name); Range(color.a, 0, 1, name + " alpha"); }
    }

    public sealed class MergerCurve
    {
        public Vector3[] points;
        public float width, thickness, density;
        public Color color;
        public int armBody, armIndex;
        public bool armBranch;
        public float armStartRadius = 0.45f, armEndRadius = 1f, armFollow = 0.6f, armOffset;
        public float endWidth, irregularity, envelopeDensity, envelopeWidth = 3f;
        public float dustMultiplier = 1f, starFormationMultiplier = 1f;
        private Vector3[] sampled;
        internal static MergerCurve DefaultBridge(MergerConfig c)
        { return new MergerCurve { points = new[] { new Vector3(0.2f,0,0), new Vector3(0.4f,0,0.12f), new Vector3(0.6f,0,-0.08f), new Vector3(0.8f,0,0) }, width = c.bridgeWidth, thickness = c.bridgeThickness, density = c.bridgeDensity, color = c.color }; }
        internal static MergerCurve Read(ConfigNode node, MergerConfig c, bool tail)
        {
            var result = DefaultBridge(c);
            foreach (string fieldName in new[] { "width", "thickness", "density", "color", "armBody", "armIndex", "armBranch", "armStartRadius", "armEndRadius", "armFollow", "armOffset", "endWidth", "irregularity", "envelopeDensity", "envelopeWidth", "dustMultiplier", "starFormationMultiplier" })
            {
                if (!node.HasValue(fieldName)) continue;
                var field = typeof(MergerCurve).GetField(fieldName); object value;
                if (!VolumeConfig.TryParse(field.FieldType, node.GetValue(fieldName), out value)) throw new ArgumentException("Invalid " + node.name + " " + fieldName);
                field.SetValue(result, value);
            }
            result.points = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                object value;
                // Attached curves derive their first two controls from the source arm.
                if (result.armBody != 0 && i < 2 && !node.HasValue("point" + i)) continue;
                if (!VolumeConfig.TryParse(typeof(Vector3), node.GetValue("point" + i), out value)) throw new ArgumentException(node.name + " requires point0 through point3 (three values each).");
                Vector3 p = (Vector3)value;
                MergerConfig.Range(p.x, -4, 5, "curve X"); MergerConfig.Range(p.y, -2, 2, "curve Y"); MergerConfig.Range(p.z, -4, 4, "curve Z");
                result.points[i] = p;
            }
            MergerConfig.Range(result.width, 0.001f, 1, "curve width"); MergerConfig.Range(result.thickness, 0.001f, 1, "curve thickness");
            MergerConfig.Range(result.density, 0, 20, "curve density"); MergerConfig.ValidateColor(result.color, "curve color");
            MergerConfig.Range(result.armBody, 0, 2, "armBody"); MergerConfig.Range(result.armIndex, 0, 11, "armIndex");
            MergerConfig.Range(result.armStartRadius, 0.1f, 1.5f, "armStartRadius"); MergerConfig.Range(result.armEndRadius, result.armStartRadius+0.01f, 2, "armEndRadius");
            MergerConfig.Range(result.armFollow, 0.15f, 0.85f, "armFollow"); MergerConfig.Range(result.armOffset, -1, 1, "armOffset");
            if(node.HasValue("endWidth")) MergerConfig.Range(result.endWidth, 0.001f, 1, "endWidth");
            MergerConfig.Range(result.irregularity, 0, 1, "irregularity"); MergerConfig.Range(result.envelopeDensity, 0, 2, "envelopeDensity");
            MergerConfig.Range(result.envelopeWidth, 1, 5, "envelopeWidth"); MergerConfig.Range(result.dustMultiplier, 0, 3, "dustMultiplier");
            MergerConfig.Range(result.starFormationMultiplier, 0, 3, "starFormationMultiplier");
            float length = 0; for (int i = 1; i < 4; i++) length += Vector3.Distance(result.points[i-1], result.points[i]);
            if (result.armBody==0 && length < 0.0001f) throw new ArgumentException("A merger curve must have nonzero length.");
            return result;
        }
        internal Vector3 Point(float t)
        {
            if(sampled!=null)
            {
                float index=Mathf.Clamp01(t)*(sampled.Length-1);int first=Mathf.Min(sampled.Length-2,Mathf.FloorToInt(index));
                return Vector3.LerpUnclamped(sampled[first],sampled[first+1],index-first);
            }
            float u = 1-t;
            return points[0]*(u*u*u)+points[1]*(3*u*u*t)+points[2]*(3*u*t*t)+points[3]*(t*t*t)-Vector3.right*0.5f;
        }
        internal float Width(float t)
        { return endWidth<=0 || endWidth==width ? width : Mathf.Lerp(width,endWidth,GalaxyStructureV2.Smooth(0.05f,0.95f,t)); }
        internal float Thickness(float t) { return endWidth<=0 || endWidth==width ? thickness : thickness*Mathf.Sqrt(Width(t)/width); }
        internal float MaxWidth {get{return Mathf.Max(width,endWidth);}}

        internal MergerCurve Resolve(GalaxySettings source, Matrix4x4 toGroup, Vector4 warp, MergerConfig config, int index)
        {
            if(armBody==0 && irregularity==0)return this;
            var result=(MergerCurve)MemberwiseClone();result.sampled=null;
            Func<float,Vector3> arm=null;
            Vector3 end=Vector3.zero,handle=Vector3.zero;
            if(armBody!=0)
            {
                if(source==null || source.armCount<=armIndex)throw new ArgumentException("armIndex must reference an existing arm on merger body "+armBody+".");
                arm=t=>
                {
                    float r=Mathf.LerpUnclamped(armStartRadius,armEndRadius,t)*source.galaxyRadius;
                    float angle=GalaxyStructureV2.Angle(source,r,armIndex,armBranch)+armOffset;
                    Vector3 p=new Vector3(Mathf.Cos(angle)*r,0,Mathf.Sin(angle)*r);
                    return toGroup.MultiplyPoint3x4(MergerGeometry.Warp(p,warp,source.galaxyRadius,config.distortionStart));
                };
                end=arm(1);
                // Match the derivative at the join, not just its position.
                Vector3 velocity=(end-arm(0.999f))/0.001f/armFollow;
                handle=end+velocity*(1-armFollow)/3;
            }
            Func<float,Vector3> spine=t=>
            {
                if(armBody==0)return Point(t);
                if(t<=armFollow)return arm(t/armFollow);
                float v=(t-armFollow)/(1-armFollow),u=1-v;
                return end*(u*u*u)+handle*(3*u*u*v)+(points[2]-Vector3.right*0.5f)*(3*u*v*v)+(points[3]-Vector3.right*0.5f)*(v*v*v);
            };
            result.sampled=new Vector3[321];
            float phase=(config.seed%997)*0.01337f+index*2.399963f;
            for(int i=0;i<result.sampled.Length;i++)
            {
                float t=i/(float)(result.sampled.Length-1);Vector3 p=spine(t);
                if(irregularity>0)
                {
                    Vector3 tangent=spine(Mathf.Min(1,t+0.001f))-spine(Mathf.Max(0,t-0.001f)),side,normal;
                    MergerGeometry.Frame(tangent,out side,out normal);
                    float blend=GalaxyStructureV2.Smooth(armBody==0?0:armFollow,0.95f,t)*GalaxyStructureV2.Smooth(1,0.85f,t);
                    float wiggle=Mathf.Sin(t*13+phase)+0.35f*Mathf.Sin(t*31+phase*1.7f);
                    p+=side*(wiggle*Width(t)*irregularity*blend)+normal*(Mathf.Sin(t*19+phase*0.7f)*Thickness(t)*irregularity*0.5f*blend);
                }
                result.sampled[i]=p;
            }
            return result;
        }
        internal float Taper(float t) { return GalaxyStructureV2.Smooth(0,0.12f,t)*(1-GalaxyStructureV2.Smooth(0.72f,1,t)); }
    }
}
