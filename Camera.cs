using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Linq;
using System.IO;
using PortableDeviceApiLib;
using Key=PortableDeviceApiLib._tagpropertykey;

[ComImport, Guid("a1567595-4c2f-4574-a6fa-ecef917b9a40"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface DeviceList {
 void GetDevices(IntPtr ptr, ref uint n);
 void Refresh();
 void Friendly([MarshalAs(UnmanagedType.LPWStr)]string id,[Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name,ref uint len);
}
[StructLayout(LayoutKind.Explicit,Size=24)]
struct CameraValue {
 [FieldOffset(0)] public ushort Type;
 [FieldOffset(8)] public long Value;
}
[ComImport, Guid("6848f6f2-3155-4f86-b6f5-263eeeab3143"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface CameraValues {
 void GetCount(out uint count);
 void GetAt(uint index,out Key key,out CameraValue value);
 void SetValue(ref Key key,ref CameraValue value);
 void GetValue(ref Key key,out CameraValue value);
}
class Entry {
 public string Id,Name,Path,Slot;
 public string Revision="";
 public long Size;
 public volatile string Media,Hash,Capture;
 public bool Previous;
 public DateTime Date {
  get {
   DateTime date;
   if(DateTime.TryParseExact(Capture,"yyyy-MM-dd-HH'h'mm'm'ss",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out date))return date;
   foreach(var field in (Revision??"").Split('|').Take(2)){
    long n;
    if(field.StartsWith("7:")&&long.TryParse(field.Substring(2),out n))return DateTime.FromOADate(BitConverter.Int64BitsToDouble(n));
    if(field.StartsWith("64:")&&long.TryParse(field.Substring(3),out n))return DateTime.FromFileTime(n);
   }
   return DateTime.MinValue;
  }
 }
 public string Identity {get{return Path+"|"+Size+"|"+Id+(string.IsNullOrEmpty(Revision)?"":"|"+Revision);}}
}
partial class Camera:IDisposable {
 IPortableDeviceKeyCollection fields;
 IPortableDevice device;
 IPortableDeviceContent content;
 IPortableDeviceProperties props;
 IPortableDeviceResources data;
 static Key K(uint n,string guid="ef6b490d-5cd8-437a-affc-da8b60ee4a3c"){return new Key{fmtid=new Guid(guid),pid=n};}
 static void Free(object o){if(o!=null)Marshal.ReleaseComObject(o);}
 public static bool IsXT(string name){
 return name.Trim().Equals("X-T6",StringComparison.OrdinalIgnoreCase)||name.Trim().Equals("FUJIFILM X-T6",StringComparison.OrdinalIgnoreCase);
 }
 public static string Find(){Profile p;return Find(out p);}
 public static string Find(out Profile selected){
 var profiles=Profile.Load();selected=profiles[0];string found=null;
 foreach(var device in Devices()){
  var key=Profile.DeviceKey(device.Key);
  var p=profiles.Find(x=>x.Key==key);
  if(p==null&&IsXT(device.Value))p=profiles[0];
  if(p==null)continue;
  if(found!=null)throw new IOException("Connect one configured camera at a time.");
  found=device.Key;selected=p;
 }
 return found;
 }
 public static Dictionary<string,string> Devices(){
 var devices=new Dictionary<string,string>();
 var manager=(DeviceList)(object)new PortableDeviceManagerClass();
 IntPtr arr=IntPtr.Zero;
 try{
 uint n=0;manager.GetDevices(IntPtr.Zero,ref n);if(n==0)return devices;
 arr=Marshal.AllocHGlobal(checked((int)n*IntPtr.Size));
 manager.GetDevices(arr,ref n);var ids=new List<string>();
 for(int i=0;i<n;i++){var p=Marshal.ReadIntPtr(arr,i*IntPtr.Size);if(p!=IntPtr.Zero){ids.Add(Marshal.PtrToStringUni(p));Marshal.FreeCoTaskMem(p);}}
 foreach(string id in ids){
 var name=new StringBuilder(512);uint len=512;
 try{manager.Friendly(id,name,ref len);devices[id]=name.ToString().Trim();}catch(COMException){}
 }
 return devices;
 }finally{if(arr!=IntPtr.Zero)Marshal.FreeHGlobal(arr);Free(manager);}
 }
 public Camera(string id):this(id,false){}
 private Camera(string id,bool writable){
 device=new PortableDeviceFTMClass();
 var v=(IPortableDeviceValues)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("0c15d503-d017-47ce-9016-7b3f978721cc")));
 try{var k=K(9,"204d9f0c-2292-4080-9f42-40664e70f859");v.SetUnsignedIntegerValue(ref k,writable?0xc0000000u:0x80000000u);
 device.Open(id,v);device.Content(out content);content.Properties(out props);content.Transfer(out data);
 fields=(IPortableDeviceKeyCollection)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("de2d022d-2480-43be-97f0-d1fa2cf98f4f")));foreach(uint p in new uint[]{4,5,7,11,12,18,19}){var key=K(p);fields.Add(ref key);}}
 catch{Dispose();throw;}finally{Free(v);}
 }
 public bool FormatAdvertised(){
 IPortableDeviceCapabilities caps;device.Capabilities(out caps);IPortableDeviceKeyCollection keys=null;
 try{caps.GetSupportedCommands(out keys);uint n=0;keys.GetCount(ref n);
 for(uint i=0;i<n;i++){Key k=new Key();keys.GetAt(i,ref k);if(k.Equals(K(2,"d8f907a6-34cc-45fa-97fb-d007fa47ec94")))return true;}return false;
 }finally{Free(keys);Free(caps);}
 }
 static string Text(IPortableDeviceValues v,uint id){var k=K(id);string s;try{v.GetStringValue(ref k,out s);return s;}catch(COMException){return null;}}
 [DllImport("ole32.dll")]static extern int PropVariantClear(ref CameraValue value);
 // WPD dates are VT_DATE or VT_FILETIME. Keep the raw value independent of locale.
 internal static string DateKey(IPortableDeviceValues props,uint id){
  var key=K(id);CameraValue v;
  try{((CameraValues)props).GetValue(ref key,out v);}catch(COMException){return "";}
  try{
   if(v.Type==7){
    var day=BitConverter.Int64BitsToDouble(v.Value);
    if(!(day>=36526 && day<109575))return "";
   }else if(v.Type!=64||v.Value<125911584000000000L||v.Value>157469184000000000L)return "";
   return v.Type+":"+v.Value;
  }finally{PropVariantClear(ref v);}
 }
 public IEnumerable<Entry> Scan(string parent="DEVICE",string prefix="",string slot="",int depth=0){
 if(depth>24)throw new IOException("Unexpected camera folder depth.");
 IEnumPortableDeviceObjectIDs it;content.EnumObjects(0,parent,null,out it);
 try{
 while(true){
 uint got=0;string id;it.Next(1,out id,ref got);if(got==0)break;
 IPortableDeviceValues v;props.GetValues(id,fields,out v);string name,revision="";bool folder;long size=-1;
 try{
 var key=K(7);Guid type;try{v.GetGuidValue(ref key,out type);}catch(COMException){type=Guid.Empty;}
 folder=type==new Guid("99ed0160-17ff-4c44-9d98-1d7a6f941921")||type==new Guid("27e2e392-a111-48e0-ab0c-e17705a05f85");
 name=Text(v,12)??Text(v,4);if(string.IsNullOrWhiteSpace(name))name="unknown-"+id;
 if(!folder){
  key=K(11);ulong bytes;try{v.GetUnsignedLargeIntegerValue(ref key,out bytes);size=checked((long)bytes);}catch(COMException){}
  var modified=DateKey(v,19);var created=DateKey(v,18);
  if(modified!=""||created!="")revision=modified+"|"+created+"|"+Text(v,5);
 }
 }finally{Free(v);}
 string path=prefix+"/"+name;
 if(folder){
 string s=name.ToUpperInvariant().Replace(" ","");
 if(s=="SLOT1"||s=="SLOT2")s="Slot "+s[4];else s=slot;
 if(Trace!=null)Trace(path);
 foreach(var item in Scan(id,path,s,depth+1))yield return item;
 }else yield return new Entry{Path=path,Name=name,Slot=slot,Size=size,Id=id,Revision=revision};
 }
 }finally{Free(it);}
 }
 public Action<string> Trace;
 public Action Stalled;
 public void Read(Entry item,Action<byte[],int> write){
 long last=DateTime.UtcNow.Ticks;
 using(var timer=new System.Threading.Timer(_=>{
 if(DateTime.UtcNow.Ticks-System.Threading.Interlocked.Read(ref last)<TimeSpan.TicksPerSecond*60)return;
 if(Stalled!=null)Stalled();
 try{device.Cancel();}catch(COMException){}catch(InvalidComObjectException){}
 },null,60000,30000)){
 ReadStream(item,(buffer,n)=>{System.Threading.Interlocked.Exchange(ref last,DateTime.UtcNow.Ticks);write(buffer,n);});
 }}
 void ReadStream(Entry item,Action<byte[],int> write){
 var k=K(0,"e81e79be-34f0-41bf-b53f-f1a06ae87842");uint optimal=0;PortableDeviceApiLib.IStream stream;
 data.GetStream(item.Id,ref k,0,ref optimal,out stream);
 var ptr=Marshal.AllocHGlobal(4);
 try{var reader=(System.Runtime.InteropServices.ComTypes.IStream)stream;
 int chunk=optimal>0&&optimal<=4194304?(int)optimal:262144;
 byte[] buffer=new byte[chunk];
 long remaining=item.Size;
 while(remaining>0){
 int request=(int)Math.Min(remaining,chunk);
 Marshal.WriteInt32(ptr,0);reader.Read(buffer,request,ptr);
 int count=Marshal.ReadInt32(ptr);
 if(count<=0||count>request)throw new IOException("Invalid camera read at byte "+(item.Size-remaining)+" of "+item.Size);
 write(buffer,count);remaining-=count;
 }
 }finally{Marshal.FreeHGlobal(ptr);Free(stream);}
 }
 public void Dispose(){Free(fields);Free(data);Free(props);Free(content);if(device!=null){try{device.Close();}catch(COMException){} Free(device);}}
}
