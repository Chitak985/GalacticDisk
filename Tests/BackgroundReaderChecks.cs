#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class BackgroundReaderChecks
{
    private static int checks;
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory("BackgroundLoadingVerification");KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);int main=Thread.CurrentThread.ManagedThreadId;
            var requests=new List<BackgroundBakeReader.Request>();var data=new byte[400*1024];new System.Random(1984).NextBytes(data);
            for(int kind=1;kind<=6;kind++){int k=kind;string key="background reader format "+kind;PhysicalBakeStore.Write(k,key,w=>{w.Write(data.Length);w.Write(data);});requests.Add(new BackgroundBakeReader.Request(k,key));}
            using(var reader=new BackgroundBakeReader(requests,1))
            {
                for(int kind=1;kind<=6;kind++)
                {
                    Wait(()=>reader.IsReady(requests[kind-1]));int observed=0;var actual=PhysicalBakeStore.Read(kind,"background reader format "+kind,r=>{observed=Thread.CurrentThread.ManagedThreadId;PhysicalBakeStore.Count(r,data.Length);return r.ReadBytes(data.Length);});
                    Require(actual!=null&&actual.Length==data.Length,"Every compressed/plain format restores");for(int i=0;i<data.Length;i++)Require(actual[i]==data[i],"Decoded bytes exact across chunk boundaries");Require(observed==main,"Typed record callbacks stay on main");
                }
                Require(reader.WorkerThreadId!=main&&reader.Restores==6,"All formats actually prepared off main");Require(reader.PeakBufferedBytes<=1048576&&reader.BufferedBytes==0,"Live prefetch buffers respect total cap and are released");
            }
            var large=new byte[2*1048576];new System.Random(813).NextBytes(large);PhysicalBakeStore.Write(6,"background oversized",w=>{w.Write(large.Length);w.Write(large);});var oversized=new BackgroundBakeReader.Request(6,"background oversized");
            using(var reader=new BackgroundBakeReader(new[]{oversized},1)){Wait(()=>reader.IsReady(oversized));Require(reader.PeakBufferedBytes<=1048576,"Oversized entries do not exceed prefetch budget");var actual=PhysicalBakeStore.Read(6,"background oversized",r=>{PhysicalBakeStore.Count(r,large.Length);return r.ReadBytes(large.Length);});Require(actual.Length==large.Length&&actual[51]==large[51]&&reader.Restores==0,"Oversized entry uses synchronous fallback");}
            var missing=new BackgroundBakeReader.Request(1,"background absent");if(File.Exists(missing.path))File.Delete(missing.path);var corrupt=new BackgroundBakeReader.Request(3,"background corrupt");Directory.CreateDirectory(PhysicalBakeStore.Root);File.WriteAllBytes(corrupt.path,new byte[]{1,2,3});
            using(var reader=new BackgroundBakeReader(new[]{missing,corrupt},1)){Wait(()=>reader.IsReady(corrupt));Require(PhysicalBakeStore.Read(1,"background absent",r=>new object())==null,"Missing prefetch is a normal miss");Require(PhysicalBakeStore.Read(3,"background corrupt",r=>new object())==null,"Corrupt prefetch is rejected on main");}
            // Later entries cannot deadlock when earlier data is shared/skipped.
            using(var reader=new BackgroundBakeReader(requests,1)){Wait(()=>reader.IsReady(requests[0]));reader.Discard(new[]{requests[0],requests[1],requests[2],requests[3],requests[4]});Wait(()=>reader.IsReady(requests[5]));Require(PhysicalBakeStore.Read(6,"background reader format 6",r=>{PhysicalBakeStore.Count(r,data.Length);return r.ReadBytes(data.Length);}).Length==data.Length,"Discarded earlier entries release budget for later records");}
            var cancelled=new BackgroundBakeReader(requests,1);Wait(()=>cancelled.IsReady(requests[0]));cancelled.Dispose();Require(cancelled.WaitForExit(2000)&&cancelled.BufferedBytes==0&&BackgroundBakeReader.Active==null,"Cancellation wakes a budget-blocked worker and releases all buffers");
            using(var reader=new BackgroundBakeReader(requests,0)){Require(reader.IsReady(requests[0]),"Zero budget disables prefetch");Require(PhysicalBakeStore.Read(1,"background reader format 1",r=>{PhysicalBakeStore.Count(r,data.Length);return r.ReadBytes(data.Length);}).Length==data.Length&&reader.Restores==0,"Zero-budget reads retain original path");}
            var bad=new ConfigNode(DiskCachePolicy.NodeName);bad.AddValue("backgroundLoading",true);bad.AddValue("prefetchMiB",-1);DiskCachePolicy.Configure(new[]{bad});Require(!DiskCachePolicy.Settings.backgroundLoading&&DiskCachePolicy.Settings.prefetchMiB==512,"Invalid prefetch settings fall back to safe defaults");bad=new ConfigNode(DiskCachePolicy.NodeName);bad.AddValue("uploadBudgetMilliseconds","NaN");DiskCachePolicy.Configure(new[]{bad});Require(DiskCachePolicy.Settings.uploadBudgetMilliseconds==4&&!DiskCachePolicy.Settings.backgroundLoading,"Nonfinite frame budget is rejected");
            File.WriteAllText("BackgroundLoadingVerification/Reader.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\nAll six formats restore exactly; worker identity and main-thread typed decoding verified. Chunk boundaries, bounded/recycled memory, oversized/disabled fallback, missing/corrupt data, skipped entries and blocked-worker cancellation passed.\n");Debug.Log("GALACTICDISK_BACKGROUND_READER_PASSED: "+checks);
        }
        catch(Exception error){BackgroundBakeReader.Active?.Dispose();Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static void Wait(Func<bool> condition){var watch=System.Diagnostics.Stopwatch.StartNew();while(!condition()){if(watch.Elapsed.TotalSeconds>10)throw new Exception("Background reader timed out.");Thread.Sleep(1);}}
    private static void Require(bool value,string text){checks++;if(!value)throw new Exception("Background reader check failed: "+text);}
}
#endif
