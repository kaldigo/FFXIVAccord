from pathlib import Path
import os, subprocess, tempfile, unittest

ROOT = Path(__file__).resolve().parents[1]

def method(source, signature):
    start=source.index(signature); end=source.index('{',start)+1; depth=1
    while depth:
        depth+=(source[end]=='{')-(source[end]=='}');end+=1
    return source[start:end]

class ExternalAutomationBridgeTests(unittest.TestCase):
    def test_real_endpoint_and_engine_adapter(self):
        engine = Path(os.environ.get('EngineSourceRoot', ROOT / '.engine'))
        files = [ROOT/'Accord.Plugin/ExternalAutomationControl.cs', ROOT/'Accord.Plugin/ExternalAutomationPolicy.cs',
                 engine/'WrathCombo/Engine/AccordAutomationRequests.cs']
        harness = r'''
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Accord;
using RotationInterop;
class Program {
 static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }
 static void Main() {
  AutomaticRunner selected=AutomaticRunner.Wrath; bool enabled=false; int saves=0; bool fail=false;
  using var server=new ExternalAutomationControl(()=>selected,()=>enabled,command=>{
   if(fail) throw new Exception("save failed"); enabled=command=="on"; saves++; return "accepted";
  });
  Check(AccordAutomationRequests.Send("Wrath","set","BOCCHI",true)==null,"Standalone behavior intercepted");
  server.Register();
  JObject Send(string e,string s,bool on)=>AccordAutomationRequests.Send(e,"set",s,on)!;
  Check(Send("Rsr","RSR IPC",true).Value<bool>("Accepted")==false && !enabled && saves==0,"Peer enabled or switched engine");
  Check(Send("Wrath","BOCCHI",true).Value<bool>("Accepted") && enabled && saves==1,"BOCCHI start not routed");
  Send("Rsr","AutoDuty",false); Check(enabled && saves==1,"AutoDuty peer stop disabled selected engine");
  enabled=false; // User deliberately disables automation.
  Send("Wrath","BOCCHI",true); Check(!enabled && saves==1,"Heartbeat undid manual toggle");
  Send("Wrath","BOCCHI",false); Send("Wrath","BOCCHI",true);
  Check(enabled && saves==2,"New start could not re-enable automation");
  selected=AutomaticRunner.Rsr;
  Send("Wrath","AutoDuty",false); Check(enabled && selected==AutomaticRunner.Rsr,"Inactive stop changed engine or state");
  Send("Rsr","RSR IPC",false); Check(!enabled && saves==3,"Selected RSR stop lost");
  fail=true; Check(!Send("Rsr","RSR IPC",true).Value<bool>("Success") && !enabled,"Failed save accepted");
  fail=false; Send("Rsr","RSR IPC",true); Check(enabled && saves==4,"Failed request could not retry");
  var wrong=JObject.Parse(ECommons.DalamudServices.Svc.Bus.Handler!("{\"Engine\":\"Rsr\",\"Command\":\"set\",\"Source\":\"bad\",\"Enabled\":\"false\"}"));
  Check(!wrong.Value<bool>("Success") && enabled,"Invalid boolean mutated state");
  ECommons.DalamudServices.Svc.Framework.IsInFrameworkUpdateThread=false;
  Check(Send("Rsr","worker",false).Value<bool>("Queued") && enabled,"Worker request executed off-thread");
  ECommons.DalamudServices.Svc.Framework.IsInFrameworkUpdateThread=true;
  ECommons.DalamudServices.Svc.Framework.Drain(); Check(!enabled && saves==5,"Queued request not delivered");
  server.Dispose(); Check(!AccordAutomationRequests.Available,"Unloaded controller still intercepted");
  Check(Send("Wrath","BOCCHI",true)==null,"Standalone fallback lost after unload");
  Console.WriteLine("Actual Accord endpoint and engine adapter: selection filtering, stop routing, manual override, failed saves, worker dispatch and standalone fallback passed.");
 }
}
namespace Accord { internal enum AutomaticRunner { Off, Wrath, Rsr } }
namespace Dalamud.Plugin.Ipc {
 public interface ICallGateProvider<T,R> { void RegisterFunc(Func<T,R> f); void UnregisterFunc(); }
 public interface ICallGateSubscriber<T,R> { bool HasFunction {get;} R InvokeFunc(T input); }
}
namespace ECommons.DalamudServices {
 public static class Svc { public static Framework Framework=new(); public static PI PluginInterface=new(); public static Bus Bus=new(); }
 public class Bus : Dalamud.Plugin.Ipc.ICallGateProvider<string,string>, Dalamud.Plugin.Ipc.ICallGateSubscriber<string,string> {
  public Func<string,string>? Handler; public bool HasFunction=>Handler!=null;
  public void RegisterFunc(Func<string,string> f)=>Handler=f; public void UnregisterFunc()=>Handler=null;
  public string InvokeFunc(string s)=>Handler!(s);
 }
 public class PI {
  public Dalamud.Plugin.Ipc.ICallGateProvider<string,string> GetIpcProvider<T,R>(string n)=>Svc.Bus;
  public Dalamud.Plugin.Ipc.ICallGateSubscriber<string,string> GetIpcSubscriber<T,R>(string n)=>Svc.Bus;
 }
 public class Framework {
  public bool IsInFrameworkUpdateThread=true; readonly Queue<Action> queue=new();
  public System.Threading.Tasks.Task RunOnTick(Action action) {queue.Enqueue(action);return System.Threading.Tasks.Task.CompletedTask;}
  public void Drain() {while(queue.Count>0)queue.Dequeue()();}
 }
}
namespace AccordDiagnostics { static class DiagnosticLog { public static void Event(string kind,Func<object> data,string? key=null) {} } }
'''
        provider=(engine/'WrathCombo/Services/IPC/Provider.cs').read_text(encoding='utf-8-sig')
        helper=(engine/'WrathCombo/Services/IPC/Helper.cs').read_text(encoding='utf-8-sig')
        harness += r'''
namespace WrathProbe {
 enum SetResult { Okay, OkayWorking, IGNORED, InvalidLease, IPCDisabled, BlacklistedLease }
 static class Logging { public static void Warn(string s) {} public static void Log(string s) {} }
 static class EZ { public static bool Throttle(string k,TimeSpan t)=>true; }
 static class P { public static Search IPCSearch=new(); } class Search { public string ConfigFilePath="missing"; }
 class Message { public string Description=""; }
 static class BailMessage { public static Message LiveDisabled=new(),InvalidLease=new(),BlacklistedLease=new(); }
 class Lease { public string InternalPluginName="AutoDuty"; }
 class Leasing {
  public Dictionary<Guid,Lease> Registrations=new(); public int Writes; public DateTime? CombosUpdated;
  public bool CheckLeaseExists(Guid id)=>Registrations.ContainsKey(id);
  public bool CheckBlacklist(Guid id)=>false;
  public SetResult AddRegistrationForAutoRotation(Guid id,bool on) {Writes++;return SetResult.Okay;}
  public SetResult AddRegistrationForCurrentJob(Guid id) {Writes++;return SetResult.Okay;}
 }
 class Helper {
  public bool IPCEnabled=true; readonly Leasing _leasing;
  public Helper(Leasing l)=>_leasing=l;
  __HELPER__
 }
 class Provider {
  public Leasing Leasing=new(); public Helper Helper;
  public Provider()=>Helper=new(Leasing);
  __SET_STATE__
  __SET_READY__
  __IS_READY__
  DateTime _lastJobReadyCheck=DateTime.MinValue; bool _lastJobReady;
  public Dictionary<string,int?> IsCurrentJobConfiguredOn()=>new();
  Dictionary<string,int?> InternalIsCurrentJobAutoModeOn(Dictionary<string,int?> x)=>x;
 }
 static class WrathEntryTests {
  public static void Run() {
   var p=new Provider();var lease=Guid.NewGuid();p.Leasing.Registrations[lease]=new();
   if(p.SetAutoRotationState(Guid.NewGuid())!=SetResult.InvalidLease)throw new Exception("Invalid lease forwarded");
   int applied=0; Accord.AutomaticRunner selected=Accord.AutomaticRunner.Wrath;
   using var control=new Accord.ExternalAutomationControl(()=>selected,()=>false,c=>{applied++;return "ok";});control.Register();
   if(p.SetAutoRotationState(lease)!=SetResult.Okay || applied!=1 || p.Leasing.Writes!=0)throw new Exception("Wrath setter bypassed controller");
   if(!p.IsCurrentJobAutoRotationReady())throw new Exception("Selected Wrath readiness was hidden");
   selected=Accord.AutomaticRunner.Rsr;
   if(p.IsCurrentJobAutoRotationReady())throw new Exception("AutoDuty All would select the inactive Wrath peer");
   if(p.SetAutoRotationState(lease)!=SetResult.IGNORED || applied!=1 || p.Leasing.Writes!=0)throw new Exception("Inactive setter executed");
   if(p.SetCurrentJobAutoRotationReady(lease)!=SetResult.IGNORED || p.Leasing.Writes!=0)throw new Exception("Inactive readiness setup executed");
   if(!p.Helper.CheckForBailConditionsAtSetTime(out var result,lease) || result!=SetResult.Okay)throw new Exception("Managed settings were not acknowledged and protected");
   control.Dispose();
   if(p.SetAutoRotationState(lease)!=SetResult.Okay || p.Leasing.Writes!=1)throw new Exception("Standalone lease mutation lost");
  }
 }
}
'''.replace('__HELPER__',method(helper,'    internal bool CheckForBailConditionsAtSetTime')).replace('__SET_STATE__',method(provider,'    public SetResult SetAutoRotationState')).replace('__SET_READY__',method(provider,'    public SetResult SetCurrentJobAutoRotationReady')).replace('__IS_READY__',method(provider,'    public bool IsCurrentJobAutoRotationReady'))
        harness=harness.replace('using System;','using System;\nusing WrathProbe;\nusing Newtonsoft.Json.Linq;\nusing Newtonsoft.Json;\nusing System.IO;\nusing System.Linq;\nusing TS=System.TimeSpan;',1).replace('  Console.WriteLine(', '  WrathEntryTests.Run();\n  Console.WriteLine(')
        with tempfile.TemporaryDirectory() as temp:
            p=Path(temp)
            includes=''.join(f'<Compile Include="{f}" />' for f in files)
            (p/'Test.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup><ItemGroup>'+includes+'<PackageReference Include="Newtonsoft.Json" Version="13.0.3" /></ItemGroup></Project>')
            (p/'Program.cs').write_text(harness)
            r=subprocess.run(['dotnet','run','--project',str(p/'Test.csproj'),'-c','Release','-p:UseSharedCompilation=false'],capture_output=True,text=True)
            self.assertEqual(r.returncode,0,r.stdout+r.stderr)

if __name__=='__main__': unittest.main()
