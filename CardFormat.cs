using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PortableDeviceApiLib;

// Session only. Never restore permission to format from a report or recovery queue.
sealed class CardFormat {
 internal sealed class Saved {
  readonly string path;
  readonly long size;
  readonly DateTime verifiedTime;
  internal Saved(string path,long size,DateTime time){this.path=path;this.size=size;verifiedTime=time;}
  internal bool Unchanged(){
   var info=new FileInfo(path);
   return info.Exists && info.Length==size && size>0 && info.LastWriteTimeUtc==verifiedTime;
  }
 }
 internal readonly string Device;
 internal readonly int First,Second;
 readonly HashSet<string> inventory;
 readonly Saved[] destinations;
 int consumed;
 internal bool Sent {get;private set;}
 static string Key(Entry e){return e.Slot+"\n"+e.Identity;}
 CardFormat(string device,List<Entry> entries,IEnumerable<Saved> files){
  Device=device;
  First=entries.Count(e=>e.Slot=="Slot 1");
  Second=entries.Count(e=>e.Slot=="Slot 2");
  inventory=new HashSet<string>(entries.Select(Key),StringComparer.Ordinal);
  destinations=files.ToArray();
 }
 internal static CardFormat Create(string device,List<Entry> entries,IEnumerable<Saved> files){
  var plan=new CardFormat(device,entries,files);
  if(string.IsNullOrEmpty(device)||plan.First==0||plan.Second==0||
     plan.First+plan.Second!=entries.Count||plan.inventory.Count!=entries.Count||
     plan.destinations.Length==0||entries.Any(e=>e.Size<=0))return null;
  return plan;
 }
 internal void Execute(string current,Func<List<Entry>> scan,Func<bool> confirm,Action send){
  if(Interlocked.Exchange(ref consumed,1)!=0)throw new InvalidOperationException("Rescan before another attempt.");
  if(!string.Equals(current,Device,StringComparison.Ordinal))
   throw new IOException("The original camera is no longer connected.");
  if(!confirm())return;
  if(destinations.Any(d=>!d.Unchanged()))throw new IOException("A verified destination changed or is unavailable.");
  var now=scan();
  if(now.Count!=inventory.Count||!inventory.SetEquals(now.Select(Key)))
   throw new IOException("The card contents have changed. Import again.");
  Sent=true;
  send();
 }
}

partial class Camera {
 const string StorageCategory="d8f907a6-34cc-45fa-97fb-d007fa47ec94";
 string FormatTarget(){
  if(!FormatAdvertised())throw new IOException("The camera does not advertise USB formatting.");
  var storage=new Guid("23F05BBC-15DE-4C2A-A55B-A9AF5CE412EF");
  IPortableDeviceCapabilities caps;device.Capabilities(out caps);
  IPortableDevicePropVariantCollection stores=null;
  try{
   caps.GetFunctionalObjects(ref storage,out stores);
   uint count=0;stores.GetCount(ref count);
   if(count!=1)throw new IOException("Expected one combined camera storage target.");
  }finally{Free(stores);Free(caps);}
  var keys=(IPortableDeviceKeyCollection)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("de2d022d-2480-43be-97f0-d1fa2cf98f4f")));
  IEnumPortableDeviceObjectIDs it=null;
  string target=null;
  try{
   var key=K(2,"8F052D93-ABCA-4FC5-A5AC-B01DF4DBE598");keys.Add(ref key);
   content.EnumObjects(0,"DEVICE",null,out it);
   while(true){
    string id;uint got=0;it.Next(1,out id,ref got);if(got==0)break;
    IPortableDeviceValues v;props.GetValues(id,keys,out v);
    try{
     Guid type;
     try{v.GetGuidValue(ref key,out type);}catch(COMException){continue;}
     if(type!=storage)continue;
     if(target!=null)throw new IOException("Ambiguous camera storage.");
     target=id;
    }finally{Free(v);}
   }
  }finally{Free(it);Free(keys);}
  if(string.IsNullOrEmpty(target))throw new IOException("No camera storage target.");
  return target;
 }
 void SendFormat(string target){
  const string common="F0422A9C-5DC8-4440-B5BD-5DF28835658A";
  var cmd=(IPortableDeviceValues)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("0c15d503-d017-47ce-9016-7b3f978721cc")));
  IPortableDeviceValues reply=null;
  try{
   var cat=new Guid(StorageCategory);
   var key=K(1001,common);cmd.SetGuidValue(ref key,ref cat);
   key=K(1002,common);cmd.SetUnsignedIntegerValue(ref key,2);
   key=K(1001,StorageCategory);cmd.SetStringValue(ref key,target);
   device.SendCommand(0,cmd,out reply);
   int hr;key=K(1003,common);reply.GetErrorValue(ref key,out hr);
   if(hr!=0)throw new IOException("Camera returned 0x"+hr.ToString("X8")+".");
  }finally{Free(reply);Free(cmd);}
 }
 internal static string FormatCards(CardFormat plan,Func<bool> confirm,Func<bool> cancelled){
  var id=Find();
  string model;
  if(id!=plan.Device||!Devices().TryGetValue(id,out model)||!IsXT(model))
   throw new IOException("Reconnect the verified X-T6 and rescan.");
  using(var camera=new Camera(id,true)){
   var target=camera.FormatTarget();
   plan.Execute(id,()=>camera.Scan().ToList(),confirm,()=>{
    if(cancelled()||camera.FormatTarget()!=target)throw new IOException("Camera session changed.");
    camera.SendFormat(target);
   });
   if(!plan.Sent)return "Cancelled. No format command sent. Rescan to unlock formatting.";
   System.Threading.Thread.Sleep(1500);
   var remaining=camera.Scan().Count();
   return remaining==0?"Format accepted. No USB-visible files remain. Check both slots on the camera.":
    "Format accepted but "+remaining+" files still visible. Check both slots. No retry sent.";
  }
 }
}
