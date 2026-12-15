#if UNITY_EDITOR
using System;
using System.IO;
using System.Threading;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class OverlapLoadingChecks
{
    private static int checks;
    public static void Run()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);Require(!DiskCachePolicy.Settings.overlapCacheWrites,"Overlap default off");
            OverlapAndDiscard();BudgetProgress();CancelBoth();RapidHandoff();FailuresAndDisabled();
            Directory.CreateDirectory("BackgroundLoadingVerification");File.WriteAllText("BackgroundLoadingVerification/OverlapLoading.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\nControlled events prove numeric generation proceeds while encoding is blocked on a distinct writer. Shared budget, queued discard, dependent-writer readiness, progress after parent consumption, simultaneous cancellation, rapid handoff, isolated writer failure, disabled fallback and complete worker exit passed. KSP APIs are substitutes.\n");Debug.Log("GALACTICDISK_OVERLAP_LOADING_PASSED: "+checks);
        }
        catch(Exception error){BackgroundBakeReader.Active?.Dispose();Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static BackgroundBakeReader.Request Request(string key,int value,long bytes=128,Action<BinaryWriter> writing=null,Action<Action> generating=null)
    {
        var request=new BackgroundBakeReader.Request(5,key,new BackgroundBakeReader.Parser(typeof(int[]),bytes,r=>new[]{r.ReadInt32()},check=>{check();generating?.Invoke(check);return new[]{value};},(w,data)=>{w.Write(((int[])data)[0]);writing?.Invoke(w);}));
        if(File.Exists(request.path))File.Delete(request.path);return request;
    }
    private static int Read(BackgroundBakeReader.Request request){return PhysicalBakeStore.Read(5,request.key,r=>new[]{r.ReadInt32()})[0];}
    private static void OverlapAndDiscard()
    {
        using(var writing=new ManualResetEvent(false))using(var release=new ManualResetEvent(false))using(var generated=new ManualResetEvent(false))
        {
            int produced=0,encoded=0;var a=Request("overlap first",11,128,w=>{encoded=Thread.CurrentThread.ManagedThreadId;writing.Set();while(!release.WaitOne(1))w.Flush();});var b=Request("overlap discarded",22,128,null,check=>{produced=Thread.CurrentThread.ManagedThreadId;generated.Set();});
            using(var reader=new BackgroundBakeReader(new[]{a,b},1,true,1048576,true))
            {
                Require(writing.WaitOne(10000)&&generated.WaitOne(10000),"Generation progresses before blocked encoding is released");Require(produced==reader.WorkerThreadId&&encoded==reader.WriterThreadId&&encoded!=produced&&encoded!=Thread.CurrentThread.ManagedThreadId,"Distinct numeric/file/main identities");Require(!reader.IsReady(a)&&!reader.IsReady(b)&&!File.Exists(a.path),"Incomplete files and queued results stay unavailable");
                reader.Discard(new[]{b});Require(reader.BufferedBytes==128,"Discard releases a queued result while writer owns another");release.Set();Wait(()=>reader.IsReady(a));Require(Read(a)==11&&reader.PreparedWrites==1,"Completed first result publishes normally");Require(reader.WaitForExit(2000)&&reader.BufferedBytes==0&&!File.Exists(b.path)&&Temps(a)==0&&Temps(b)==0,"Queued discard neither encodes nor leaks");
            }
        }
    }
    private static void BudgetProgress()
    {
        using(var writing=new ManualResetEvent(false))using(var release=new ManualResetEvent(false))
        {
            var a=Request("overlap budget first",1,150000);var b=Request("overlap budget second",2,500000,w=>{writing.Set();while(!release.WaitOne(1))w.Flush();});var c=Request("overlap budget third",3,500000);
            using(var reader=new BackgroundBakeReader(new[]{a,b,c},1,true,1048576,true))
            {
                Require(writing.WaitOne(10000),"Dependent writer fixture starts");Wait(()=>reader.IsReadyFor(new[]{a,c},true));Require(!reader.IsReadyFor(new[]{a,b},true),"Active writer dependency is awaited despite numeric budget pressure");Require(reader.PeakBufferedBytes<=1048576,"Shared record budget bounds both stages");release.Set();Wait(()=>reader.IsReadyFor(new[]{a,b},true));Require(Read(a)==1&&Read(b)==2,"Ready parent results release budget");Wait(()=>reader.IsReady(c));Require(Read(c)==3&&reader.WaitForExit(2000)&&reader.BufferedBytes==0,"Budget-blocked generation and encoding resume");
            }
        }
    }
    private static void CancelBoth()
    {
        using(var writing=new ManualResetEvent(false))using(var generating=new ManualResetEvent(false))
        {
            var a=Request("overlap cancel writer",1,128,w=>{writing.Set();while(true){w.Flush();Thread.Sleep(1);}});var b=Request("overlap cancel queued",2);var c=Request("overlap cancel generation",3,128,null,check=>{generating.Set();while(true){check();Thread.Sleep(1);}});
            var reader=new BackgroundBakeReader(new[]{a,b,c},1,true,1048576,true);Require(writing.WaitOne(10000)&&generating.WaitOne(10000),"Both stages are active for cancellation");reader.Dispose();Require(reader.WaitForExit(2000)&&reader.BufferedBytes==0&&BackgroundBakeReader.Active==null,"Both workers stop under one join deadline");foreach(var request in new[]{a,b,c})Require(!File.Exists(request.path)&&Temps(request)==0,"Cancellation removes partial and queued files");
        }
        using(var started=new ManualResetEvent(false))
        {
            var request=Request("overlap idle writer cancellation",4,128,null,check=>{started.Set();while(true){check();Thread.Sleep(1);}});var reader=new BackgroundBakeReader(new[]{request},1,true,1048576,true);Require(started.WaitOne(10000),"Numeric stage starts with idle writer");reader.Dispose();Require(reader.WaitForExit(2000)&&reader.BufferedBytes==0,"Cancellation wakes an idle writer too");
        }
    }
    private static void RapidHandoff()
    {
        var requests=new BackgroundBakeReader.Request[64];for(int i=0;i<requests.Length;i++)requests[i]=Request("overlap rapid "+i,i,8192);
        using(var reader=new BackgroundBakeReader(requests,1,true,1048576,true))
        {
            for(int i=0;i<requests.Length;i++){Wait(()=>reader.IsReady(requests[i]));Require(Read(requests[i])==i,"Rapid produced/written/consumed handoff exact");Require(Temps(requests[i])==0,"Published handoff leaves no private file");}
            Require(reader.WaitForExit(2000)&&reader.PreparedWrites==64&&reader.GeneratedRestores==64&&reader.BufferedBytes==0&&reader.PeakBufferedBytes<=1048576,"No state overwrite or double release during rapid handoff");
        }
    }
    private static void FailuresAndDisabled()
    {
        var bad=Request("overlap unexpected writer failure",1,128,w=>{throw new InvalidOperationException("injected unexpected failure");});var good=Request("overlap after writer failure",2);
        using(var reader=new BackgroundBakeReader(new[]{bad,good},1,true,1048576,true))
        {
            Wait(()=>reader.IsReady(good));Stream payload;object typed;IDisposable lease;Exception error;Action publish;
            Require(BackgroundBakeReader.Take(bad.path,typeof(int[]),out payload,out typed,out lease,out error,out publish)==BackgroundBakeReader.Result.Failed&&error is InvalidOperationException,"Unexpected writer failure remains isolated to its result");Require(Read(good)==2&&reader.WaitForExit(2000)&&reader.BufferedBytes==0&&Temps(bad)==0,"Writer continues after isolated failure");
        }
        int thread=0;var disabled=Request("overlap requires writer setting",7,128,w=>thread=Thread.CurrentThread.ManagedThreadId);
        using(var reader=new BackgroundBakeReader(new[]{disabled},1,false,1048576,true)){Wait(()=>reader.IsReady(disabled));Require(reader.WriterThreadId==0&&Read(disabled)==7&&thread==Thread.CurrentThread.ManagedThreadId,"Overlap alone retains ordinary main publication");}
        using(var reader=new BackgroundBakeReader(new[]{disabled},0,true,1048576,true))Require(reader.WriterThreadId==0&&reader.WorkerThreadId==0&&reader.IsReady(disabled),"Zero budget starts no workers");
    }
    private static int Temps(BackgroundBakeReader.Request request){return Directory.Exists(Path.GetDirectoryName(request.path))?Directory.GetFiles(Path.GetDirectoryName(request.path),Path.GetFileName(request.path)+".*.tmp").Length:0;}
    private static void Wait(Func<bool> condition){var clock=System.Diagnostics.Stopwatch.StartNew();while(!condition()){if(clock.Elapsed.TotalSeconds>20)throw new Exception("Overlap worker timed out");Thread.Sleep(1);}}
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("Overlap loading check failed: "+message);}
}
#endif
