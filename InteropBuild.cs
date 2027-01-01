using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Reflection.Emit;
class InteropBuild : ITypeLibImporterNotifySink {
 [DllImport("oleaut32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
 static extern void LoadTypeLibEx(string file,int kind,[MarshalAs(UnmanagedType.Interface)]out object lib);
 public void ReportEvent(ImporterEventKind k,int code,string message){if(k==ImporterEventKind.ERROR_REFTOINVALIDTYPELIB)Console.WriteLine(message);}
 public Assembly ResolveRef(object lib){return ConvertLib(lib);}
 Assembly ConvertLib(object lib){
 string file=Marshal.GetTypeLibName((System.Runtime.InteropServices.ComTypes.ITypeLib)lib)+".dll";
 foreach(Assembly a in AppDomain.CurrentDomain.GetAssemblies())if(a.GetName().Name+".dll"==file)return a;
 var a1=new TypeLibConverter().ConvertTypeLibToAssembly(lib,file,TypeLibImporterFlags.None,this,null,null,null,null);
 a1.Save(file); Console.WriteLine(file);return a1;
 }
 static void Main(){object lib;LoadTypeLibEx(Environment.SystemDirectory+@"\PortableDeviceApi.dll",2,out lib);new InteropBuild().ConvertLib(lib);}
}
