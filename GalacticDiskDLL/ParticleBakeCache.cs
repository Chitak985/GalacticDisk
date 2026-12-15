using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace GalacticDisk
{
    // Classic galaxies depend on Unity's global RNG. A compatible hit must reproduce
    // both the particle records and the exact outgoing RNG state. Seeded mode is opt-in.
    internal static class ParticleBakeCache
    {
        internal const int Kind=6;
        internal static int Hits;
        private sealed class Data { internal ParticleSystem.Particle[] particles;internal UnityEngine.Random.State after; }
        private static readonly string[] fields={"starCount","particleDistributionFix","galaxyRadius","diskThickness","minStarSize","maxStarSize","armCount","armTightness","armWidth","armConcentration","interarmFraction","bulgeFraction","bulgeScaleX","bulgeScaleY","bulgeScaleZ","colorBulge","colorArms","colorInterarm","armHighlightColor","armHighlightChance","diskScaleLengthFraction","renderScale"};
        internal static string Key(GalaxyConfig c,UnityEngine.Random.State before)
        {
            if(c.isRing)return "Classic ring particles|"+LegacyBakeCache.StarKey(VolumeConfig.SettingsFor(c),null)+"|renderScale="+VolumeConfig.Format(c.renderScale);
            var key=new StringBuilder("Classic galaxy particles|");foreach(string name in fields)key.Append(name).Append('=').Append(VolumeConfig.Format(typeof(GalaxyConfig).GetField(name).GetValue(c))).Append('|');
            return key.Append(c.useParticleSeed?"seed="+c.volume.seed.ToString(System.Globalization.CultureInfo.InvariantCulture):"unity-state="+StateText(before)).ToString();
        }
        internal static string StateText(UnityEngine.Random.State state)
        {
            string text=JsonUtility.ToJson(state);if(text.Length<=2||text.Length>512)throw new NotSupportedException("This Unity build cannot serialize its random state.");return text;
        }
        internal static ParticleSystem.Particle[] Generate(ParticleSystem ps,GalaxyConfig c,out string meshKey)
        {
            meshKey=null;
            if(!c.cacheToDisk&&(!c.useParticleSeed||c.isRing))return GalacticDiskGenerator.GenerateGalaxyUncached(ps,c);
            var before=UnityEngine.Random.state;bool isolated=c.useParticleSeed&&!c.isRing;bool stateful=!isolated&&!c.isRing;
            try
            {
                string key=null;
                if(c.cacheToDisk)
                {
                    try { key=Key(c,before); }
                    catch(NotSupportedException error){Debug.LogWarning("[GalacticDisk] Particle persistence unavailable: "+error.Message);}
                    if(key!=null)
                    {
                        var cached=PhysicalBakeStore.Read(Kind,key,r=>ReadData(r,c.starCount,stateful));
                        if(cached!=null)
                        {
                            ps.SetParticles(cached.particles,cached.particles.Length);if(stateful)UnityEngine.Random.state=cached.after;
                            Hits++;meshKey="Classic particle meshes|"+key;return cached.particles;
                        }
                    }
                }
                if(isolated)UnityEngine.Random.InitState(c.volume.seed);
                var particles=GalacticDiskGenerator.GenerateGalaxyUncached(ps,c);
                if(key!=null)
                {
                    string after=stateful?StateText(UnityEngine.Random.state):null;
                    PhysicalBakeStore.Write(Kind,key,w=>{w.Write(stateful);if(stateful)WriteState(w,after);WriteRows(w,particles);});
                    meshKey="Classic particle meshes|"+key;
                }
                return particles;
            }
            finally {if(isolated)UnityEngine.Random.state=before;}
        }
        internal static BackgroundBakeReader.Parser Reader(GalaxyConfig c)
        {
            if(!c.isRing&&!c.useParticleSeed)return null;int count=c.starCount;
            return new BackgroundBakeReader.Parser(typeof(Data),(long)count*192+2048,r=>ReadData(r,count,false));
        }
        private static Data ReadData(BinaryReader r,int count,bool stateful)
        {
            if(r.ReadBoolean()!=stateful)throw new InvalidDataException("Particle RNG mode does not match.");var data=new Data();if(stateful)data.after=ReadState(r);data.particles=ReadRows(r,count);return data;
        }
        private static void WriteState(BinaryWriter writer,string text){byte[] bytes=Encoding.UTF8.GetBytes(text);writer.Write(bytes.Length);writer.Write(bytes);}
        private static UnityEngine.Random.State ReadState(BinaryReader reader)
        {
            int length=reader.ReadInt32();if(length<3||length>512)throw new InvalidDataException("Invalid particle RNG record length.");
            byte[] bytes=reader.ReadBytes(length);if(bytes.Length!=length)throw new EndOfStreamException();string text=Encoding.UTF8.GetString(bytes);
            var state=JsonUtility.FromJson<UnityEngine.Random.State>(text);
            if(StateText(state)!=text||text==StateText(default(UnityEngine.Random.State)))throw new InvalidDataException("Invalid particle RNG record.");return state;
        }
        private static void WriteRows(BinaryWriter writer,ParticleSystem.Particle[] rows)
        {
            writer.Write(rows.Length);const int chunk=4096;var floats=new float[chunk*4];var bytes=new byte[chunk*16];var colors=new byte[chunk*4];
            for(int first=0;first<rows.Length;first+=chunk)
            {
                int count=Math.Min(chunk,rows.Length-first);for(int i=0;i<count;i++)
                {
                    var p=rows[first+i];int j=i*4;floats[j]=p.position.x;floats[j+1]=p.position.y;floats[j+2]=p.position.z;floats[j+3]=p.startSize;
                    colors[j]=p.startColor.r;colors[j+1]=p.startColor.g;colors[j+2]=p.startColor.b;colors[j+3]=p.startColor.a;
                }
                Buffer.BlockCopy(floats,0,bytes,0,count*16);if(!BitConverter.IsLittleEndian)Swap(bytes,count*16);writer.Write(bytes,0,count*16);writer.Write(colors,0,count*4);
            }
        }
        private static ParticleSystem.Particle[] ReadRows(BinaryReader reader,int expected)
        {
            PhysicalBakeStore.Count(reader,expected);var rows=new ParticleSystem.Particle[expected];const int chunk=4096;var floats=new float[chunk*4];var bytes=new byte[chunk*16];var colors=new byte[chunk*4];
            for(int first=0;first<rows.Length;first+=chunk)
            {
                int count=Math.Min(chunk,rows.Length-first);ReadExact(reader,bytes,count*16);ReadExact(reader,colors,count*4);if(!BitConverter.IsLittleEndian)Swap(bytes,count*16);Buffer.BlockCopy(bytes,0,floats,0,count*16);
                for(int i=0;i<count;i++)
                {
                    int j=i*4;for(int k=0;k<4;k++)if(!PhysicalBakeStore.Finite(floats[j+k]))throw new InvalidDataException("Nonfinite particle record.");if(floats[j+3]<0)throw new InvalidDataException("Negative particle size.");
                    rows[first+i].position=new Vector3(floats[j],floats[j+1],floats[j+2]);rows[first+i].startSize=floats[j+3];rows[first+i].startColor=new Color32(colors[j],colors[j+1],colors[j+2],colors[j+3]);
                    rows[first+i].remainingLifetime=rows[first+i].startLifetime=float.MaxValue;
                }
            }
            return rows;
        }
        private static void ReadExact(BinaryReader reader,byte[] data,int count){int read=0;while(read<count){int n=reader.Read(data,read,count-read);if(n==0)throw new EndOfStreamException();read+=n;}}
        private static void Swap(byte[] data,int length){for(int i=0;i<length;i+=4){byte a=data[i],b=data[i+1];data[i]=data[i+3];data[i+1]=data[i+2];data[i+2]=b;data[i+3]=a;}}
    }
}
