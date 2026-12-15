using System;
using System.Threading;

namespace GalacticDisk
{
    internal static class StartupBakePolicy
    {
        [ThreadStatic] internal static int WorkerLimit;
        internal static BackgroundBakeReader.Parser Throttle(BackgroundBakeReader.Parser parser,int workers)
        {
            return new BackgroundBakeReader.Parser(parser.type,parser.bytes,parser.read,
                parser.generate==null?null:(Func<Action,object>)(check=>Run(parser.generate,check,workers)),parser.write,
                parser.prepared==null?null:(Action<object,Action>)((value,check)=>Run(scoped=>{parser.prepared(value,scoped);return true;},check,workers)));
        }
        private static T Run<T>(Func<Action,T> work,Action check,int workers)
        {
            int before=WorkerLimit;WorkerLimit=workers;
            var timers=new ThreadLocal<System.Diagnostics.Stopwatch>(()=>System.Diagnostics.Stopwatch.StartNew());
            try{return work(()=>{check();var timer=timers.Value;if(timer.ElapsedMilliseconds>=12){Thread.Sleep(1);timer.Restart();}});}
            finally{WorkerLimit=before;timers.Dispose();}
        }
    }
}
