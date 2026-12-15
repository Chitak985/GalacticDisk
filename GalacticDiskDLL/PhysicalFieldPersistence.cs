using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GalacticDisk
{
    internal sealed partial class PhysicalGalaxyField
    {
        private sealed class BakeData
        {
            internal Color[] e,k,s,l;internal Vector3[] directions;
            internal double[] normalization,baseNormalization,associationNormalization;
            [NonSerialized] internal Dictionary<string,PhysicalDensityInput> imports;
            [NonSerialized] internal PhysicalGalaxyModel preparedModel;
            internal readonly List<LocalBakeData> locals=new List<LocalBakeData>();
        }
        private sealed class LocalBakeData {internal Color[] k,s,l;}
        private static int Cells(Vector3 size){return checked((int)size.x*(int)size.y*(int)size.z);}
        internal static BackgroundBakeReader.Parser BakeReader(PhysicalGalaxyConfig options,bool cold=false,SamplingBasis basis=null,PhysicalDensityInput.Sources inputs=null,bool prepareModel=false)
        {
            var c=options.Snapshot();bool lit=c.singleScattering&&c.dust.Count>0;int directions=lit?c.illuminationDirections:0;
            long pixels=(long)Cells(c.resolution)*2+Cells(c.EmissionResolution)+(lit?(long)Cells(c.illuminationResolution)*directions:1);
            foreach(var v in c.localVolumes){pixels+=(long)Cells(v.resolution)*2;if(lit&&v.illuminationResolution!=Vector3.zero)pixels+=(long)Cells(v.illuminationResolution)*directions;}
            long imported=0;if(cold)foreach(var d in c.dust)if(d.densityField!=null)imported+=PhysicalDensityInput.HeaderCount(d.densityField.path)*4;
            long bytes=checked(pixels*16+imported+c.populations.Count*128L+c.localVolumes.Count*256L+4096);
            var captured=(cold||prepareModel)?(inputs??PhysicalDensityInput.Sources.Capture(c)):null;
            return new BackgroundBakeReader.Parser(typeof(BakeData),bytes,r=>ReadBake(r,c),cold?(Func<Action,object>)(check=>{var f=new PhysicalGalaxyField(c,true,true,check,captured);var data=CaptureBake(f,true);if(prepareModel)data.preparedModel=f.model;return data;}):null,(w,value)=>WriteBake(w,(BakeData)value),(value,check)=>{
                var data=(BakeData)value;
                if(captured!=null&&data.imports==null&&c.dust.Exists(d=>d.densityField!=null))
                {
                    data.imports=new Dictionary<string,PhysicalDensityInput>(StringComparer.Ordinal);
                    foreach(var d in c.dust)if(d.densityField!=null){check();data.imports.Add(d.name,captured.Load(d.densityField,check));}
                }
                if(prepareModel&&data.preparedModel==null){data.preparedModel=new PhysicalGalaxyModel(c,false,d=>data.imports==null?null:data.imports[d.name],check);ApplyNormalizations(data.preparedModel,data);}
                basis?.Set(data);
            });
        }
        private static Func<PhysicalDust,PhysicalDensityInput> PreparedImports(string key)
        {
            var data=BackgroundBakeReader.Peek(PhysicalBakeStore.PathFor(1,key),typeof(BakeData)) as BakeData;
            return data?.imports==null?null:(Func<PhysicalDust,PhysicalDensityInput>)(d=>data.imports[d.name]);
        }
        private static PhysicalGalaxyModel PreparedModel(string key){return (BackgroundBakeReader.Peek(PhysicalBakeStore.PathFor(1,key),typeof(BakeData)) as BakeData)?.preparedModel;}
        private static void ApplyNormalizations(PhysicalGalaxyModel model,BakeData data)
        {for(int i=0;i<model.stars.Count;i++){var shape=model.stars[i];shape.normalization=data.normalization[i];shape.baseNormalization=data.baseNormalization[i];shape.associationNormalization=data.associationNormalization[i];}}

        internal sealed class SamplingBasis
        {
            // FIFO worker-owned metadata; never retains the large physical arrays.
            private double[] norm,baseNorm,associationNorm;
            private PhysicalGalaxyModel prepared;
            internal void Set(object value){var data=(BakeData)value;norm=(double[])data.normalization.Clone();baseNorm=(double[])data.baseNormalization.Clone();associationNorm=(double[])data.associationNormalization.Clone();prepared=data.preparedModel;}
            internal PhysicalGalaxyModel Model(PhysicalGalaxyConfig config,Action check)
            {
                if(norm==null)throw new BackgroundBakeReader.GenerationUnavailable();check();
                if(prepared!=null)return prepared;
                var model=new PhysicalGalaxyModel(config,false,d=>null,check);
                if(model.stars.Count!=norm.Length)throw new InvalidDataException("Sampling basis populations do not match.");
                for(int i=0;i<norm.Length;i++){var shape=model.stars[i];shape.normalization=norm[i];shape.baseNormalization=baseNorm[i];shape.associationNormalization=associationNorm[i];}return model;
            }
        }

        private static BakeData ReadBake(BinaryReader r,PhysicalGalaxyConfig config)
        {
            bool lit=config.singleScattering&&config.dust.Count>0;int directionCount=lit?config.illuminationDirections:0;
            var b=new BakeData();int n=config.populations.Count;PhysicalBakeStore.Count(r,n);b.normalization=new double[n];b.baseNormalization=new double[n];b.associationNormalization=new double[n];
            for(int i=0;i<n;i++){b.normalization[i]=Norm(r,true);b.baseNormalization[i]=Norm(r,true);b.associationNormalization[i]=Norm(r,config.populations[i].associationFraction>0);}
            int count=Cells(config.resolution);b.e=PhysicalBakeStore.Colors(r,Cells(config.EmissionResolution));b.k=PhysicalBakeStore.Colors(r,count);b.s=PhysicalBakeStore.Colors(r,count);
            PhysicalBakeStore.Count(r,directionCount);b.directions=new Vector3[directionCount];for(int i=0;i<directionCount;i++){b.directions[i]=PhysicalBakeStore.Vector(r);if(Math.Abs(b.directions[i].sqrMagnitude-1)>.00001)throw new InvalidDataException("Invalid cached direction.");}
            b.l=PhysicalBakeStore.Colors(r,lit?checked(Cells(config.illuminationResolution)*directionCount):1);PhysicalBakeStore.Count(r,config.localVolumes.Count);
            foreach(var v in config.localVolumes){int cells=Cells(v.resolution);var local=new LocalBakeData{k=PhysicalBakeStore.Colors(r,cells),s=PhysicalBakeStore.Colors(r,cells)};if(lit&&v.illuminationResolution!=Vector3.zero)local.l=PhysicalBakeStore.Colors(r,checked(Cells(v.illuminationResolution)*directionCount));b.locals.Add(local);}return b;
        }
        private bool RestoreBake(PhysicalGalaxyConfig config,string key)
        {
            bool lit=config.singleScattering&&model.dust.Count>0;int directionCount=lit?config.illuminationDirections:0;
            var data=PhysicalBakeStore.Read(1,key,r=>ReadBake(r,config));
            if(data==null)return false;
            emissionData=data.e;extinctionData=data.k;scatteringData=data.s;illuminationData=data.l;directions=data.directions;
            for(int i=0;i<model.stars.Count;i++){var s=model.stars[i];s.normalization=data.normalization[i];s.baseNormalization=data.baseNormalization[i];s.associationNormalization=data.associationNormalization[i];populationLuminosities.Add(((PhysicalPopulation)s.geometry).luminositySolar);}
            if(lit){illuminationGrid=new PhysicalGrid(model.bounds,config.illuminationResolution,config.midplaneGridScaleKpc);illumination=Texture(illuminationGrid.nx*directionCount,illuminationGrid.ny,illuminationGrid.nz,"GalacticDisk cached direct radiation",illuminationData);TextureBytes+=(long)illuminationData.Length*16;}
            else illumination=Texture(1,1,1,"GalacticDisk empty radiation",illuminationData);
            for(int i=0;i<config.localVolumes.Count;i++){var v=config.localVolumes[i];var dto=data.locals[i];var local=new PhysicalLocalVolume(v,model,false){extinctionData=dto.k,scatteringData=dto.s,illuminationData=dto.l};if(dto.l!=null)local.illuminationGrid=new PhysicalGrid(local.grid.bounds,v.illuminationResolution,v.midplaneGridScaleKpc);localVolumes.Add(local);}
            localVolumes.Sort((a,b)=>{int n=b.footprint.CompareTo(a.footprint);return n!=0?n:StringComparer.Ordinal.Compare(a.config.name,b.config.name);});
            foreach(var local in localVolumes)if(local.illuminationGrid!=null){var g=local.illuminationGrid;local.illumination=Texture(g.nx*directionCount,g.ny,g.nz,"GalacticDisk cached local radiation",local.illuminationData);local.TextureBytes+=(long)local.illuminationData.Length*16;}
            return true;
        }
        private static double Norm(BinaryReader r,bool positive){double v=r.ReadDouble();if(double.IsNaN(v)||double.IsInfinity(v)||(positive?v<=0:v<0))throw new InvalidDataException("Invalid cached population normalization.");return v;}
        private void SaveBake(string key)
        {
            PhysicalBakeStore.Write(1,key,w=>WriteBake(w,CaptureBake(this)));
        }
        private static BakeData CaptureBake(PhysicalGalaxyField field,bool includeImports=false)
        {
            int n=field.model.stars.Count;var data=new BakeData{e=field.emissionData,k=field.extinctionData,s=field.scatteringData,l=field.illuminationData,directions=field.directions,normalization=new double[n],baseNormalization=new double[n],associationNormalization=new double[n]};
            for(int i=0;i<n;i++){var shape=field.model.stars[i];data.normalization[i]=shape.normalization;data.baseNormalization[i]=shape.baseNormalization;data.associationNormalization[i]=shape.associationNormalization;}
            if(includeImports&&field.model.dust.Exists(d=>d.importedDensity!=null))
            {data.imports=new Dictionary<string,PhysicalDensityInput>(StringComparer.Ordinal);foreach(var d in field.model.dust)if(d.importedDensity!=null)data.imports.Add(d.geometry.name,d.importedDensity);}
            foreach(var v in field.model.config.localVolumes){var local=field.localVolumes.Find(l=>l.config.name==v.name);data.locals.Add(new LocalBakeData{k=local.extinctionData,s=local.scatteringData,l=local.illuminationGrid==null?null:local.illuminationData});}return data;
        }
        private static void WriteBake(BinaryWriter w,BakeData data)
        {
            w.Write(data.normalization.Length);for(int i=0;i<data.normalization.Length;i++){w.Write(data.normalization[i]);w.Write(data.baseNormalization[i]);w.Write(data.associationNormalization[i]);}
            PhysicalBakeStore.Colors(w,data.e);PhysicalBakeStore.Colors(w,data.k);PhysicalBakeStore.Colors(w,data.s);
            w.Write(data.directions.Length);foreach(var direction in data.directions)PhysicalBakeStore.Vector(w,direction);PhysicalBakeStore.Colors(w,data.l);
            w.Write(data.locals.Count);foreach(var local in data.locals){PhysicalBakeStore.Colors(w,local.k);PhysicalBakeStore.Colors(w,local.s);if(local.l!=null)PhysicalBakeStore.Colors(w,local.l);}
        }
    }
}
