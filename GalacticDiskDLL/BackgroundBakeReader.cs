using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace GalacticDisk
{
    // FIFO numeric production with an optional FIFO file writer. Both share the
    // retained-record budget; neither creates Unity objects.
    internal sealed class BackgroundBakeReader:IDisposable
    {
        internal sealed class Parser
        {
            internal readonly Type type;internal readonly long bytes;internal readonly Func<BinaryReader,object> read;
            internal readonly Func<Action,object> generate;internal readonly Action<BinaryWriter,object> write;
            internal readonly Action<object,Action> prepared;
            internal Parser(Type type,long bytes,Func<BinaryReader,object> read,Func<Action,object> generate=null,Action<BinaryWriter,object> write=null,Action<object,Action> prepared=null){this.type=type;this.bytes=bytes;this.read=read;this.generate=generate;this.write=write;this.prepared=prepared;}
        }
        internal sealed class Request
        {
            internal readonly string path;
            internal readonly int kind;
            internal readonly byte[] digest;
            internal readonly Parser parser;
            internal readonly string key;
            internal Request(int kind,string key,Parser parser=null){this.kind=kind;this.key=key;path=PhysicalBakeStore.PathFor(kind,key);digest=PhysicalBakeStore.Digest(key);this.parser=parser;}
        }
        internal enum Result { None,Ready,Missing,Failed }
        private enum State { Pending,Reading,WritePending,Writing,Ready,Missing,Failed,Bypassed,Taken }
        private sealed class Job
        {
            internal Request request;internal State state;internal bool cancelled;
            internal List<byte[]> chunks=new List<byte[]>();internal long length,reserved;internal Exception error;
            internal object typed;
            internal bool generated;
            internal PhysicalBakeStore.PreparedWrite pendingWrite;internal Exception writeError;
        }
        private sealed class TooLarge:Exception { }
        internal sealed class GenerationUnavailable:Exception { }
        private const int ChunkSize=65536;
        internal static BackgroundBakeReader Active {get;private set;}
        private readonly object gate=new object();
        private readonly Dictionary<string,Job> jobs=new Dictionary<string,Job>(StringComparer.Ordinal);
        private readonly List<Job> ordered=new List<Job>();
        private readonly Stack<byte[]> reusable=new Stack<byte[]>();
        private readonly long budget,fileLimit;private readonly bool prepareWrites,overlapWrites;
        private readonly Queue<Job> writeQueue=new Queue<Job>();
        private readonly Thread worker,writer;
        private bool cancelled,waitingForBudget,readerFinished;
        private long buffered,peak;
        internal int WorkerThreadId {get;private set;}
        internal int WriterThreadId {get;private set;}
        internal int Restores {get;private set;}
        internal int TypedRestores {get;private set;}
        internal int GeneratedRestores {get;private set;}
        internal int PreparedWrites {get;private set;}
        internal int Bypassed {get;private set;}
        internal long BufferedBytes {get{lock(gate)return buffered;}}
        internal long PeakBufferedBytes {get{lock(gate)return peak;}}
        internal BackgroundBakeReader(IEnumerable<Request> requests,int budgetMiB,bool prepareWrites=false,long fileLimit=0,bool overlapWrites=false)
        {
            if(Active!=null)throw new InvalidOperationException("Another background cache reader is active.");
            this.prepareWrites=prepareWrites;this.overlapWrites=prepareWrites&&overlapWrites;this.fileLimit=fileLimit;budget=(long)budgetMiB*1048576;
            foreach(var request in requests)if(!jobs.ContainsKey(request.path)){var job=new Job{request=request,state=budget>0?State.Pending:State.Bypassed};jobs.Add(request.path,job);ordered.Add(job);}
            Active=this;
            if(budget>0&&ordered.Count>0)
            {
                worker=new Thread(Run){IsBackground=true,Name="GalacticDisk cache reader"};
                if(this.overlapWrites)writer=new Thread(WriteLoop){IsBackground=true,Name="GalacticDisk cache writer"};
                try{writer?.Start();worker.Start();}catch{Dispose();throw;}
            }
            else readerFinished=true;
        }
        internal bool IsReady(Request request)
        {
            lock(gate){Job job;return cancelled||!jobs.TryGetValue(request.path,out job)||(job.state!=State.Pending&&job.state!=State.Reading&&job.state!=State.WritePending&&job.state!=State.Writing);}
        }
        internal bool HasPrepared(Request request)
        {lock(gate){Job job;return !cancelled&&jobs.TryGetValue(request.path,out job)&&job.state==State.Ready&&job.typed!=null;}}
        internal bool IsReadyFor(IList<Request> requests,bool dependencies)
        {
            lock(gate)
            {
                if(requests.Count==0)return true;if(!IsReady(requests[0]))return false;
                if(!dependencies)return true;
                foreach(var request in requests)if(!IsReady(request))
                {
                    Job job;jobs.TryGetValue(request.path,out job);
                    // The writer needs no further record reservation. Let it finish
                    // queued dependencies even if numeric production is budget-blocked.
                    if(job!=null&&(job.state==State.WritePending||job.state==State.Writing))return false;
                    return waitingForBudget;
                }
                return true;
            }
        }
        internal void Discard(IEnumerable<Request> requests)
        {
            lock(gate)
            {
                foreach(var request in requests){Job job;if(!jobs.TryGetValue(request.path,out job))continue;job.cancelled=true;if(job.state!=State.Reading&&job.state!=State.Writing){Release(job);job.state=State.Bypassed;}}
                Monitor.PulseAll(gate);
            }
        }
        internal static object Peek(string path,Type type)
        {
            var reader=Active;if(reader==null)return null;lock(reader.gate){Job job;return !reader.cancelled&&reader.jobs.TryGetValue(path,out job)&&job.state==State.Ready&&type.IsInstanceOfType(job.typed)?job.typed:null;}
        }
        internal static Result Take(string path,Type expectedType,out Stream payload,out object typed,out IDisposable lease,out Exception error,out Action publish)
        {
            payload=null;typed=null;lease=null;error=null;publish=null;var reader=Active;if(reader==null)return Result.None;
            lock(reader.gate)
            {
                Job job;if(reader.cancelled||!reader.jobs.TryGetValue(path,out job))return Result.None;
                switch(job.state)
                {
                    case State.Ready:
                        if(job.typed!=null)
                        {
                            if(!expectedType.IsInstanceOfType(job.typed)){reader.Release(job);job.state=State.Bypassed;reader.Bypassed++;return Result.None;}
                            typed=job.typed;job.typed=null;lease=new TypedLease(reader,job.reserved);job.reserved=0;job.state=State.Taken;reader.Restores++;reader.TypedRestores++;
                            if(job.generated)
                            {
                                reader.GeneratedRestores++;var value=typed;var request=job.request;var staged=job.pendingWrite;var failure=job.writeError;job.pendingWrite=null;
                                if(staged!=null){reader.PreparedWrites++;publish=()=>PhysicalBakeStore.Publish(staged);}
                                else if(failure!=null)publish=()=>PhysicalBakeStore.WarnWrite(failure);
                                else publish=()=>PhysicalBakeStore.Write(request.kind,request.key,w=>request.parser.write(w,value));
                            }return Result.Ready;
                        }
                        payload=new Payload(reader,job.chunks,job.length,job.reserved);job.chunks=null;job.reserved=0;job.state=State.Taken;reader.Restores++;return Result.Ready;
                    case State.Missing:job.state=State.Taken;return Result.Missing;
                    case State.Failed:error=job.error;job.state=State.Taken;return Result.Failed;
                    case State.Pending:case State.Reading:case State.WritePending:case State.Writing:
                        // A renderer can skip an earlier shared resource. Do not block
                        // its main thread waiting for a later request: fall back normally.
                        job.cancelled=true;if(job.state==State.Pending||job.state==State.WritePending){reader.Release(job);job.state=State.Bypassed;}reader.Bypassed++;Monitor.PulseAll(reader.gate);return Result.None;
                    default:return Result.None;
                }
            }
        }
        private void Run()
        {
            WorkerThreadId=Thread.CurrentThread.ManagedThreadId;
            try{foreach(var job in ordered)
            {
                lock(gate){if(cancelled)return;if(job.cancelled||job.state!=State.Pending)continue;job.state=State.Reading;}
                State finished=State.Ready;Exception error=null;bool delegated=false;
                try
                {
                    Check(job);
                    if(job.request.parser!=null){lock(gate)reusable.Clear();Reserve(job,job.request.parser.bytes);}
                    try{PhysicalBakeStore.Decode(job.request.path,job.request.kind,job.request.digest,stream=>
                    {
                        if(job.request.parser!=null)
                        {
                            using(var input=new BinaryReader(stream,System.Text.Encoding.UTF8,true))
                            {
                                object value=job.request.parser.read(input);if(value==null||!job.request.parser.type.IsInstanceOfType(value)||stream.ReadByte()!=-1)throw new InvalidDataException("Invalid typed cache payload.");
                                lock(gate){CheckLocked(job);job.typed=value;}return;
                            }
                        }
                        while(true)
                        {
                            Check(job);int first=stream.ReadByte();if(first<0)break;Reserve(job,ChunkSize);
                            byte[] buffer;lock(gate)buffer=reusable.Count>0?reusable.Pop():new byte[ChunkSize];buffer[0]=(byte)first;int count=1;
                            while(count<buffer.Length){Check(job);int n=stream.Read(buffer,count,buffer.Length-count);if(n==0)break;count+=n;}
                            lock(gate){CheckLocked(job);job.chunks.Add(buffer);job.length+=count;}
                            if(count<buffer.Length)break;
                        }
                    },()=>Check(job));}
                    catch(Exception failure)
                    {
                        var parser=job.request.parser;
                        if(parser==null||parser.generate==null||parser.write==null||!(failure is IOException||failure is InvalidDataException||failure is UnauthorizedAccessException||failure is System.Security.SecurityException))throw;
                        Check(job);object value=parser.generate(()=>Check(job));
                        if(value==null||!parser.type.IsInstanceOfType(value))throw new InvalidDataException("Invalid generated numeric payload.");
                        lock(gate){CheckLocked(job);job.typed=value;job.generated=true;}
                    }
                    Check(job);job.request.parser?.prepared?.Invoke(job.typed,()=>Check(job));
                    if(job.generated&&prepareWrites)
                    {
                        if(overlapWrites)
                        {
                            lock(gate){CheckLocked(job);job.state=State.WritePending;writeQueue.Enqueue(job);delegated=true;Monitor.PulseAll(gate);}
                        }
                        else PrepareFile(job);
                    }
                }
                catch(FileNotFoundException){finished=State.Missing;}
                catch(DirectoryNotFoundException){finished=State.Missing;}
                catch(TooLarge){finished=State.Bypassed;}
                catch(GenerationUnavailable){finished=State.Bypassed;}
                catch(OperationCanceledException){finished=State.Bypassed;}
                catch(Exception e){finished=State.Failed;error=e;}
                lock(gate)
                {
                    // Once queued, only the writer/discard/consumer owns the result.
                    // It may already be ready or consumed before this lock is reached.
                    if(!delegated)FinishLocked(job,finished,error);
                    if(cancelled)return;
                }
            }}
            finally{lock(gate){readerFinished=true;Monitor.PulseAll(gate);}}
        }
        private void PrepareFile(Job job)
        {
            try{job.pendingWrite=PhysicalBakeStore.PrepareWrite(job.request.path,job.request.kind,job.request.digest,fileLimit,w=>job.request.parser.write(w,job.typed),()=>Check(job));}
            catch(Exception failure){if(!PhysicalBakeStore.Expected(failure))throw;job.writeError=failure;}
        }
        private void WriteLoop()
        {
            WriterThreadId=Thread.CurrentThread.ManagedThreadId;
            while(true)
            {
                Job job;
                lock(gate)
                {
                    while(!cancelled&&writeQueue.Count==0&&!readerFinished)Monitor.Wait(gate);
                    if(cancelled||(writeQueue.Count==0&&readerFinished))return;
                    job=writeQueue.Dequeue();if(job.cancelled||job.state!=State.WritePending)continue;job.state=State.Writing;
                }
                State finished=State.Ready;Exception error=null;
                try{Check(job);PrepareFile(job);Check(job);}
                catch(OperationCanceledException){finished=State.Bypassed;}
                catch(Exception failure){finished=State.Failed;error=failure;}
                lock(gate)FinishLocked(job,finished,error);
            }
        }
        private void FinishLocked(Job job,State finished,Exception error)
        {
            if(cancelled||job.cancelled||finished!=State.Ready){Release(job);if(finished==State.Bypassed)Bypassed++;}
            job.state=cancelled||job.cancelled?State.Bypassed:finished;job.error=error;Monitor.PulseAll(gate);
        }
        private void Reserve(Job job,long bytes)
        {
            lock(gate)
            {
                CheckLocked(job);if(bytes<0||job.reserved+bytes>budget)throw new TooLarge();
                try{while(buffered+bytes>budget){waitingForBudget=true;Monitor.Wait(gate);CheckLocked(job);}}
                finally{waitingForBudget=false;}
                buffered+=bytes;job.reserved+=bytes;if(buffered>peak)peak=buffered;
            }
        }
        private void Check(Job job){lock(gate)CheckLocked(job);}
        private void CheckLocked(Job job){if(cancelled||job.cancelled)throw new OperationCanceledException();}
        private void Release(Job job){job.pendingWrite?.Dispose();job.pendingWrite=null;job.writeError=null;if(job.chunks!=null){if(!cancelled)foreach(var chunk in job.chunks)reusable.Push(chunk);job.chunks.Clear();}job.typed=null;buffered-=job.reserved;job.reserved=0;job.length=0;}
        private void ReleasePayload(List<byte[]> chunks,long bytes){lock(gate){if(chunks!=null){if(!cancelled)foreach(var chunk in chunks)reusable.Push(chunk);chunks.Clear();}buffered-=bytes;Monitor.PulseAll(gate);}}
        public void Dispose()
        {
            lock(gate)
            {
                if(cancelled)return;cancelled=true;
                foreach(var job in ordered){job.cancelled=true;if(job.state!=State.Reading&&job.state!=State.Writing)Release(job);}
                reusable.Clear();writeQueue.Clear();
                if(ReferenceEquals(Active,this))Active=null;Monitor.PulseAll(gate);
            }
        }
        internal bool WaitForExit(int milliseconds)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            if(worker!=null&&(worker.ThreadState&ThreadState.Unstarted)==0&&!worker.Join(milliseconds))return false;
            int remaining=milliseconds<0?milliseconds:Math.Max(0,milliseconds-(int)Math.Min(int.MaxValue,clock.ElapsedMilliseconds));
            return writer==null||(writer.ThreadState&ThreadState.Unstarted)!=0||writer.Join(remaining);
        }
        private sealed class TypedLease:IDisposable
        {
            private BackgroundBakeReader owner;private readonly long bytes;
            internal TypedLease(BackgroundBakeReader owner,long bytes){this.owner=owner;this.bytes=bytes;}
            public void Dispose(){if(owner!=null){owner.ReleasePayload(null,bytes);owner=null;}}
        }
        private sealed class Payload:Stream
        {
            private BackgroundBakeReader owner;private List<byte[]> chunks;private readonly long length,reserved;private long position;
            internal Payload(BackgroundBakeReader owner,List<byte[]> chunks,long length,long reserved){this.owner=owner;this.chunks=chunks;this.length=length;this.reserved=reserved;}
            public override int Read(byte[] buffer,int offset,int count)
            {
                if(chunks==null)throw new ObjectDisposedException("Background cache payload");if(buffer==null)throw new ArgumentNullException("buffer");if(offset<0||count<0||offset>buffer.Length-count)throw new ArgumentOutOfRangeException();
                int total=0;while(count>0&&position<length){int block=(int)(position/ChunkSize),start=(int)(position%ChunkSize);int n=(int)Math.Min(Math.Min(count,ChunkSize-start),length-position);Buffer.BlockCopy(chunks[block],start,buffer,offset,n);position+=n;offset+=n;count-=n;total+=n;}return total;
            }
            public override int ReadByte(){if(chunks==null)throw new ObjectDisposedException("Background cache payload");if(position>=length)return -1;int value=chunks[(int)(position/ChunkSize)][(int)(position%ChunkSize)];position++;return value;}
            protected override void Dispose(bool disposing){if(chunks!=null){owner.ReleasePayload(chunks,reserved);chunks=null;owner=null;}base.Dispose(disposing);}
            public override bool CanRead{get{return chunks!=null;}}public override bool CanSeek{get{return false;}}public override bool CanWrite{get{return false;}}
            public override long Length{get{return length;}}public override long Position{get{return position;}set{throw new NotSupportedException();}}
            public override void Flush(){}public override long Seek(long offset,SeekOrigin origin){throw new NotSupportedException();}public override void SetLength(long value){throw new NotSupportedException();}public override void Write(byte[] buffer,int offset,int count){throw new NotSupportedException();}
        }
    }
}
