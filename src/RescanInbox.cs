using System;
using System.Threading;
using System.Threading.Tasks;

namespace Orbita;

internal sealed record RescanRequest(int Id,string SessionKey,string WorldKey,long Revision);
internal sealed record ArchiveRemoval(int Id,string SessionKey,string WorldKey,long LastSeen){
    internal bool Matches(string session,string world)=>Id>0&&LastSeen>0&&
        !string.IsNullOrEmpty(session)&&!string.IsNullOrEmpty(world)&&SessionKey==session&&WorldKey==world;
}

// Only the update thread may accept a request. Once taken, a background
// write can finish independently of the next game tick or HTTP disconnect.
internal sealed class MapInbox<T> where T:class{
    readonly object gate=new();
    T pending;
    long deadline;
    TaskCompletionSource<Task<string>> reply;
    internal async Task<string> Submit(T request,CancellationToken token){
        TaskCompletionSource<Task<string>> job=new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock(gate){
            if(pending!=null)return "Дождитесь ответа на предыдущий запрос.";
            pending=request;reply=job;deadline=Environment.TickCount64+2400;
        }
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(2400);
        using var registration=timeout.Token.Register(()=>{
            lock(gate)if(reply==job)Cancel();
        });
        return await job.Task.Unwrap().WaitAsync(token).ConfigureAwait(false);
    }
    internal void Cancel(){
        lock(gate){
            reply?.TrySetResult(Task.FromResult("Запрос отменён. Проверьте текущий мир и режим."));
            reply=null;pending=null;
        }
    }
    internal bool Take(Func<T,Task<string>> accept){
        lock(gate){
            if(pending==null)return false;
            try{
                if(Environment.TickCount64<deadline)reply.TrySetResult(accept(pending));
                return true;
            }finally{Cancel();}
        }
    }
}
