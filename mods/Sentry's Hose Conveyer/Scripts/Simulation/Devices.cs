using Keen.VRage.Core.Input;
using Keen.VRage.Core;
using Keen.VRage.Library.Utils;
namespace SentryHose;
public sealed partial class HoseSystem{
    IInputDevice? keyboard;
    IInputDevice? Keyboard(){
        if(keyboard!=null)return keyboard;
        var input=Type.GetType("Keen.VRage.Input.EngineComponents.InputEngineComponent, VRage.Input",true)!;
        var component=Singleton<VRageCore>.Instance.Engine.Components.FirstOrDefault(input.IsInstanceOfType);
        var manager=input.GetProperty("DeviceManager")!.GetValue(component);
        var keys=manager?.GetType().GetProperty("Keyboard")?.GetValue(manager);
        keyboard=keys as IInputDevice;
        return keyboard;
    }
    static class Effects{
        static bool failed;
        internal static void Play(Port? port,string name,bool? run){
            if(failed || port==null)return;
            try{
                var emitter=port.Entity.Components.FirstOrDefault(c=>c.GetType().FullName=="Keen.VRage.Audio.Components.SpatialAudioComponent");
                if(emitter==null)return;
                var sound=new Keen.VRage.Core.Game.GameSystems.Audio.AudioEvent("event:/SFX/Block/"+name,true);
                var method=run==null?"PlayOneShot":run.Value?"Play":"Stop";
                emitter.GetType().GetMethod(method)!.Invoke(emitter,run==false?new object[]{sound,true}:new object[]{sound,1f,run==true});
            }catch(Exception e){failed=true;Log("Audio unavailable "+e);}
        }
    }
}
