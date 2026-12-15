using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GalacticDisk
{
    public enum PhysicalDensityCoverage { Synthetic, Measured, Extrapolated }
    public sealed class PhysicalDensityConfig
    {
        public string path="",coordinateFrame="ComponentXYZ_Kpc",provenance="";
        public PhysicalDensityCoverage coverage=PhysicalDensityCoverage.Synthetic;
        public Vector3 positionKpc=Vector3.zero,sizeKpc=Vector3.one,rotationDegrees=Vector3.zero;
        public float densityMultiplier=1,featherKpc=0.02f;
        internal void Validate()
        {
            if(string.IsNullOrWhiteSpace(path)||string.IsNullOrWhiteSpace(provenance))throw new ArgumentException("DensityField requires path and provenance.");
            if(coordinateFrame!="ComponentXYZ_Kpc")throw new ArgumentException("DensityField coordinateFrame must be ComponentXYZ_Kpc; convert other data explicitly.");
            PhysicalSchema.Positive(sizeKpc,"DensityField sizeKpc");PhysicalSchema.Range(Mathf.Max(sizeKpc.x,sizeKpc.y,sizeKpc.z),0.0001f,2000,"DensityField sizeKpc");
            PhysicalSchema.Range(densityMultiplier,0,100000,"densityMultiplier");PhysicalSchema.Range(featherKpc,0.000001f,Mathf.Min(sizeKpc.x,sizeKpc.y,sizeKpc.z)*0.49f,"DensityField featherKpc");
            PhysicalSchema.Finite(positionKpc,"DensityField positionKpc");PhysicalSchema.Finite(rotationDegrees,"DensityField rotationDegrees");
            for(int a=0;a<3;a++)if(positionKpc[a]+sizeKpc[a]/512==positionKpc[a])throw new ArgumentException("DensityField position exceeds its cell-coordinate precision.");
            PhysicalDensityInput.HeaderCount(path);
        }
    }
    public sealed class PhysicalLocalVolumeConfig
    {
        public bool refineStellarIllumination=false;
        public string name="local",provenance="Procedural refinement, not a measured reconstruction";
        public string association="";
        public int associationIndex=0;
        public Vector3 positionKpc=Vector3.zero,sizeKpc=Vector3.one,resolution=new Vector3(96,96,96);
        public float midplaneGridScaleKpc=0.05f,featherKpc=0.08f,rayStepKpc=0.005f;
        public Vector3 illuminationResolution=Vector3.zero;
        public int illuminationSteps=512;
        internal void Validate()
        {
            PhysicalSchema.Finite(positionKpc,"LocalVolume positionKpc");
            PhysicalSchema.Positive(sizeKpc,"LocalVolume sizeKpc");PhysicalSchema.Grid(resolution,16,192,"LocalVolume resolution");
            PhysicalSchema.Range(Mathf.Max(sizeKpc.x,sizeKpc.y,sizeKpc.z),0.001f,2000,"LocalVolume sizeKpc");
            PhysicalSchema.Range(midplaneGridScaleKpc,0.0001f,100,"LocalVolume midplaneGridScaleKpc");
            PhysicalSchema.Range(featherKpc,0.000001f,Mathf.Min(sizeKpc.x,sizeKpc.y,sizeKpc.z)*0.49f,"LocalVolume featherKpc");
            PhysicalSchema.Range(rayStepKpc,0.00001f,Mathf.Min(sizeKpc.x,sizeKpc.y,sizeKpc.z)*0.5f,"LocalVolume rayStepKpc");
            if(illuminationResolution!=Vector3.zero)PhysicalSchema.Grid(illuminationResolution,4,32,"LocalVolume illuminationResolution");
            PhysicalSchema.Range(illuminationSteps,32,4096,"LocalVolume illuminationSteps");
            PhysicalSchema.Range(associationIndex,-1,4095,"LocalVolume associationIndex");
            for(int a=0;a<3;a++)if(positionKpc[a]+sizeKpc[a]/resolution[a]==positionKpc[a])throw new ArgumentException("LocalVolume position exceeds its cell-coordinate precision.");
        }
    }
    internal sealed class PhysicalDensityInput
    {
        internal readonly PhysicalDensityConfig config;
        internal readonly float[] values;
        internal readonly int nx,ny,nz;
        internal readonly Matrix4x4 inverse;
        internal readonly int loadThreadId;
        internal int Count {get{return values.Length;}}
        internal PhysicalDensityInput(PhysicalDensityConfig config):this(config,Resolve(config.path),null,null) { }
        private PhysicalDensityInput(PhysicalDensityConfig config,string absolutePath,string expected,Action check)
        {
            loadThreadId=System.Threading.Thread.CurrentThread.ManagedThreadId;this.config=config;inverse=Matrix4x4.TRS(config.positionKpc,Quaternion.Euler(config.rotationDegrees),Vector3.one).inverse;
            check?.Invoke();using(var reader=new BinaryReader(File.OpenRead(absolutePath)))
            {
                if(reader.BaseStream.Length<16)throw new ArgumentException("DensityField GDD1 header is truncated.");
                if(reader.ReadUInt32()!=0x31444447)throw new ArgumentException("DensityField must use the GDD1 little-endian format.");
                nx=reader.ReadInt32();ny=reader.ReadInt32();nz=reader.ReadInt32();long cells=(long)nx*ny*nz;
                if(nx<2||ny<2||nz<2||nx>512||ny>512||nz>512||cells>16777216||cells<8||reader.BaseStream.Length!=16+cells*4)throw new ArgumentException("Invalid DensityField dimensions/length; use 2..512 per axis and at most 16,777,216 cells.");
                if(expected!=null)
                {
                    reader.BaseStream.Position=0;string actual=Convert.ToBase64String(CacheChecksum.Compute(new PhysicalBakeStore.CheckedReadStream(reader.BaseStream,check??(()=>{}))));
                    if(actual!=expected)throw new InvalidDataException("DensityField changed after its background request was captured.");reader.BaseStream.Position=16;
                }
                values=new float[(int)cells];for(int i=0;i<values.Length;i++){if((i&4095)==0)check?.Invoke();float value=reader.ReadSingle();if(float.IsNaN(value)||float.IsInfinity(value)||(value<0&&value!=-1)||value>100000)throw new ArgumentException("DensityField values must be finite 0..100000, or -1 for unknown coverage.");values[i]=value;}
            }
        }
        // Descriptors only: paths/identities are captured on main; no density arrays
        // are retained here and worker reads never resolve KSP application paths.
        internal sealed class Sources
        {
            private sealed class Source {internal string absolutePath,fingerprint;}
            private readonly Dictionary<string,Source> sources=new Dictionary<string,Source>(StringComparer.Ordinal);
            internal static Sources Capture(PhysicalGalaxyConfig config)
            {
                var result=new Sources();foreach(var d in config.dust)if(d.densityField!=null&&!result.sources.ContainsKey(d.densityField.path))
                {
                    string path=Resolve(d.densityField.path);string fingerprint;using(var stream=File.OpenRead(path))fingerprint=Convert.ToBase64String(CacheChecksum.Compute(stream));
                    result.sources.Add(d.densityField.path,new Source{absolutePath=path,fingerprint=fingerprint});
                }
                return result;
            }
            internal string Fingerprint(string path){return sources[path].fingerprint;}
            internal PhysicalDensityInput Load(PhysicalDensityConfig config,Action check){var s=sources[config.path];return new PhysicalDensityInput(config,s.absolutePath,s.fingerprint,check);}
        }
        internal float Blend(Vector3 componentPoint,float procedural)
        {
            Vector3 p=inverse.MultiplyPoint3x4(componentPoint),half=config.sizeKpc*0.5f;
            float edge=Mathf.Min(half.x-Mathf.Abs(p.x),half.y-Mathf.Abs(p.y),half.z-Mathf.Abs(p.z));if(edge<=0)return procedural;
            Vector3 uv=new Vector3(p.x/config.sizeKpc.x+0.5f,p.y/config.sizeKpc.y+0.5f,p.z/config.sizeKpc.z+0.5f);
            float fx=uv.x*nx-0.5f,fy=uv.y*ny-0.5f,fz=uv.z*nz-0.5f;
            int x=Mathf.FloorToInt(fx),y=Mathf.FloorToInt(fy),z=Mathf.FloorToInt(fz);float tx=fx-x,ty=fy-y,tz=fz-z;double density=0,known=0;
            for(int k=0;k<2;k++)for(int j=0;j<2;j++)for(int i=0;i<2;i++)
            {
                float v=values[Mathf.Clamp(x+i,0,nx-1)+nx*(Mathf.Clamp(y+j,0,ny-1)+ny*Mathf.Clamp(z+k,0,nz-1))];
                if(v<0)continue;double w=(i==0?1-tx:tx)*(j==0?1-ty:ty)*(k==0?1-tz:tz);known+=w;density+=w*v;
            }
            if(known<=1e-12)return procedural;
            float blend=GalaxyStructureV2.Smooth(0,config.featherKpc,edge)*(float)known;
            return Mathf.Lerp(procedural,(float)(density/known)*config.densityMultiplier,blend);
        }
        internal static string Resolve(string relative)
        {
            if(string.IsNullOrWhiteSpace(relative)||Path.IsPathRooted(relative))throw new ArgumentException("DensityField path must be relative to GameData.");
            string root=Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath,"GameData"));string result=Path.GetFullPath(Path.Combine(root,relative));
            if(!result.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("DensityField path must remain inside GameData.");return result;
        }
        internal static string Fingerprint(string relative)
        {using(var input=File.OpenRead(Resolve(relative)))return Convert.ToBase64String(CacheChecksum.Compute(input));}
        internal static long HeaderCount(string relative)
        {
            using(var r=new BinaryReader(File.OpenRead(Resolve(relative))))
            {
                if(r.BaseStream.Length<16||r.ReadUInt32()!=0x31444447)throw new ArgumentException("DensityField requires a complete GDD1 header.");
                int x=r.ReadInt32(),y=r.ReadInt32(),z=r.ReadInt32();long count=(long)x*y*z;
                if(x<2||y<2||z<2||x>512||y>512||z>512||count>16777216||count<8||r.BaseStream.Length!=16+count*4)throw new ArgumentException("Invalid DensityField dimensions/length.");
                return count;
            }
        }
    }
}
