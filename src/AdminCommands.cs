using System;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;

namespace Orbita;

internal record AdminRequest(string Action,int Id,long Revision,string SessionKey,string WorldKey,
    string Ticket=null,bool Confirm=false,string Owner=null,int? Container=null,Guid? Item=null,decimal? Amount=null,
    int ToId=0,string From=null,string To=null,int Stack=-1,decimal? Available=null,
    string Ids=null,double? X=null,double? Y=null,double? Z=null,int MaxBlocks=0,double Distance=0,int ExpectedBlocks=0){
    internal bool Move=>Action is "pilot" or "jump";
    internal bool RemoveShip=>Action=="removeShip";
    internal bool Extended=>Move||RemoveShip||Action is "charge" or "refuel" or "oxygen" or "restore" or "finish" or "cleanup";
    internal bool Accepts(int id,string kind,int blocks,bool piloted,bool archived)=>id==Id&&
        (Action=="pilot"?kind=="player":RemoveShip?kind=="ship"&&!piloted&&!archived&&blocks==ExpectedBlocks:
        kind is "ship" or "building" or "grid");
    internal int[] Selection()=>Ids==null?[Id]:Ids.Split(',').Select(s=>int.TryParse(s,out int id)?id:0).ToArray();
    bool ValidBatch(){
        if(RemoveShip)return Id>1&&Ids==null&&ExpectedBlocks is >0 and <=100000&&MaxBlocks==0&&Distance==0;
        if(Move)return Ids==null&&(Action!="pilot"||Id==1)&&new[]{X,Y,Z}.All(v=>v is >=-1e10 and <=1e10);
        var all=Selection();
        return all.Length is >0 and <=32&&all[0]==Id&&all.All(i=>i>1)&&all.Distinct().Count()==all.Length
            &&(Action!="cleanup"||MaxBlocks is >=1 and <=100&&Distance is >0 and <=1e10);
    }
    internal bool TransferValid=>ToId>0&&From?.Length==32&&To?.Length==32&&From!=To&&Stack>=0&&Item!=null
        &&Amount>0&&Amount<=Available&&Amount<=1000000000m;
    internal bool Matches(string session,string world)=>Id>0 && !string.IsNullOrEmpty(session) && !string.IsNullOrEmpty(world)
        && SessionKey==session && WorldKey==world && (Action is "stop" or "owner" or "cargo"||Action=="transfer"&&TransferValid||Extended&&ValidBatch())
        && (Confirm?Ticket?.Length==32:Ticket==null);
    internal bool SameTarget(AdminRequest r)=>Action==r.Action&&Id==r.Id&&Revision==r.Revision
        && SessionKey==r.SessionKey&&WorldKey==r.WorldKey
        && ((!Extended&&Action!="transfer")||(this with {Ticket=r.Ticket,Confirm=r.Confirm})==r);
}
internal record AdminResult(bool Ok,string Message,object Panel=null,string Ticket=null,long CompletedAt=0){
    internal static AdminResult Error(string text)=>new(false,text);
}
internal sealed class AdminError(string message):Exception(message);
internal record AdminPlan(object Panel,Func<AdminRequest,string> Apply);
internal sealed class AdminJob(AdminRequest request){
    internal readonly AdminRequest Request=request;
    internal readonly long Deadline=Environment.TickCount64+2500;
    internal readonly TaskCompletionSource<AdminResult> Done=new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Taken;
}

// One outstanding command and one short-lived preview. Serialize the final
// permission check + write with mode changes. Never wait for DCS under the lock.
internal sealed class AdminCommands{
    readonly object gate=new();
    AdminJob pending;
    record Preview(AdminRequest Request,string Key,long Until,object Target,AdminPlan Plan);
    Preview preview;
    internal object Gate=>gate;
    internal void DiscardPreview(){
        lock(gate)preview=null;
    }
    internal void Reset(){
        lock(gate){
            preview=null;
            pending?.Done.TrySetResult(AdminResult.Error("Режим или мир изменился."));
            pending=null;
        }
    }
    internal async Task<AdminResult> Submit(AdminRequest r,CancellationToken token){
        var job=new AdminJob(r);
        lock(gate){
            if(pending!=null)return AdminResult.Error("Другая команда ещё выполняется.");
            pending=job;
        }
        using var timer=CancellationTokenSource.CreateLinkedTokenSource(token);
        timer.CancelAfter(2500);
        using var registration=timer.Token.Register(()=>{
            lock(gate)if(pending==job){
                pending=null;
                job.Done.TrySetResult(AdminResult.Error("Игра не ответила вовремя. Откройте команду заново."));
            }
        });
        return await job.Done.Task.ConfigureAwait(false);
    }
    internal AdminJob Take(){
        lock(gate){
            if(preview!=null&&Environment.TickCount64>=preview.Until)preview=null;
            if(pending==null||pending.Taken)return null;
            pending.Taken=true;
            return pending;
        }
    }
    internal void Execute(AdminJob job,object target,Func<bool> valid,Func<AdminPlan> inspect,Action<Exception> log){
        lock(gate){
            if(pending!=job)return;
            var r=job.Request;
            try{
                void Check(){
                    if(Environment.TickCount64>=job.Deadline||target==null||!valid())
                        throw new AdminError("Команда устарела или объект недоступен.");
                }
                Check();
                if(!r.Confirm){
                    var plan=inspect();
                    Check();
                    preview=new(r,Guid.NewGuid().ToString("N"),Environment.TickCount64+60000,target,plan);
                    job.Done.TrySetResult(new(true,"",plan.Panel,preview.Key));
                }else{
                    var p=preview;
                    if(p==null||p.Key!=r.Ticket||!p.Request.SameTarget(r)||!ReferenceEquals(p.Target,target)||Environment.TickCount64>=p.Until)
                        throw new AdminError("Предпросмотр устарел. Обновите данные.");
                    preview=null;
                    var message=p.Plan.Apply(r);
                    job.Done.TrySetResult(new(true,message,CompletedAt:DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                }
            }catch(AdminError ex){job.Done.TrySetResult(AdminResult.Error(ex.Message));}
            catch(Exception ex){
                job.Done.TrySetResult(AdminResult.Error("Ошибка SE2. Проверьте состояние объекта и map.log."));
                log(ex);
            }finally{pending=null;}
        }
    }
    internal static decimal Delta(decimal before,decimal? after,bool divisible){
        if(after is not decimal amount||amount<0||amount>1000000000m||decimal.Round(amount,divisible?6:0)!=amount)
            throw new AdminError("Недопустимое количество предметов.");
        if(amount==before)throw new AdminError("Количество не изменилось.");
        return amount-before;
    }
}
