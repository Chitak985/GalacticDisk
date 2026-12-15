using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    // Main-thread work only. Individual native calls remain atomic.
    internal sealed class DeferredGpuUploads:IDisposable
    {
        private sealed class Work {internal UnityEngine.Object target;internal Action apply;}
        private static DeferredGpuUploads recording,pending;
        private readonly Queue<Work> tasks=new Queue<Work>();
        private bool flushing;private readonly bool split;
        internal DeferredGpuUploads(bool split=false){this.split=split;}
        internal Exception Error {get;private set;}
        internal int Count {get{return tasks.Count;}}
        internal int Completed {get;private set;}
        internal IDisposable Capture(){return new Scope(this);}
        internal static void Apply(UnityEngine.Object target,Action action)
        {
            if(recording!=null){recording.tasks.Enqueue(new Work{target=target,apply=action});pending=recording;return;}
            EnsureExternalReady();action();
        }
        internal static void Stages(UnityEngine.Object target,params Action[] steps)
        {
            if(recording!=null&&recording.split){foreach(var step in steps)Apply(target,step);}
            else Apply(target,()=>{foreach(var step in steps)step();});
        }
        internal static void EnsureExternalReady()
        {
            if(recording!=null||pending==null||pending.flushing)return;var queue=pending;queue.flushing=true;
            try{while(queue.Count>0)queue.ExecuteOne();}finally{queue.flushing=false;}
        }
        internal void ExecuteOne()
        {
            if(tasks.Count==0)return;var task=tasks.Dequeue();
            try{if(task.target!=null){task.apply();Completed++;}}
            catch(Exception error){Error=error;tasks.Clear();throw;}
        }
        public void Dispose(){tasks.Clear();if(ReferenceEquals(pending,this))pending=null;if(ReferenceEquals(recording,this))recording=null;}
        private sealed class Scope:IDisposable
        {
            private readonly DeferredGpuUploads previous;private bool disposed;
            internal Scope(DeferredGpuUploads value){previous=recording;recording=value;}
            public void Dispose(){if(!disposed){recording=previous;disposed=true;}}
        }
    }
}
