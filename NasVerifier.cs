using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// Optional machine-local configuration. Never serialise credentials with camera profiles.
sealed class NasVerifier {
 readonly string root,pin,token;
 readonly Uri endpoint;
 int offline,verified;
 internal int Verified {get{return Volatile.Read(ref verified);}}
 internal bool Offline {get{return Volatile.Read(ref offline)!=0;}}
 internal string Failure {get;private set;}
 internal NasVerifier(string folder,string url,string fingerprint,string secret){
  root=Path.GetFullPath(folder).TrimEnd('\\')+"\\";
  endpoint=new Uri(url);
  pin=fingerprint.Replace(":","").ToUpperInvariant();
  token=secret;
  if(!root.StartsWith(@"\\")||endpoint.Scheme!="https"||endpoint.UserInfo!=""||
     !Regex.IsMatch(pin,"^[A-F0-9]{64}$")||string.IsNullOrWhiteSpace(token))
   throw new InvalidDataException("Invalid NAS settings.");
 }
 internal static NasVerifier Load(string state){
  var config=File.ReadAllLines(Path.Combine(state,"nas.txt"));
  var cipher=File.ReadAllText(Path.Combine(state,"nas-token.dpapi")).Trim();
  if(config.Length!=3||cipher.Length%2!=0)throw new InvalidDataException("Invalid NAS settings.");
  var bytes=new byte[cipher.Length/2];
  for(int i=0;i<bytes.Length;i++)bytes[i]=Convert.ToByte(cipher.Substring(i*2,2),16);
  var plain=ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser);
  try{return new NasVerifier(config[0],config[1],config[2],Encoding.Unicode.GetString(plain));}
  finally{Array.Clear(plain,0,plain.Length);}
 }
 internal string TryDigest(FileInfo file){
  if(Offline||!file.FullName.StartsWith(root,StringComparison.OrdinalIgnoreCase))return null;
  var relative=file.FullName.Substring(root.Length).Replace('\\','/');
  var length=file.Length;
  var modified=file.LastWriteTimeUtc;
  string response;
  try{
   if(ServicePointManager.SecurityProtocol!=0)
    ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   var req=(HttpWebRequest)WebRequest.Create(endpoint);
   req.Proxy=null;req.Method="POST";req.AllowAutoRedirect=false;
   req.KeepAlive=false;req.Timeout=30000;req.ReadWriteTimeout=30000;
   req.ServicePoint.Expect100Continue=false;
   req.ServerCertificateValidationCallback=(sender,cert,chain,errors)=>{
    if(cert==null)return false;
    using(var hash=SHA256.Create())
     return BitConverter.ToString(hash.ComputeHash(cert.GetRawCertData())).Replace("-","")==pin;
   };
   req.Headers[HttpRequestHeader.Authorization]="Bearer "+token;
   var data=Encoding.UTF8.GetBytes(relative);req.ContentLength=data.Length;
   using(var stream=req.GetRequestStream())stream.Write(data,0,data.Length);
   using(var reply=(HttpWebResponse)req.GetResponse()){
    if(reply.StatusCode!=HttpStatusCode.OK||reply.ContentLength<64||reply.ContentLength>128)
     throw new InvalidDataException("Unexpected NAS response.");
    using(var reader=new StreamReader(reply.GetResponseStream(),Encoding.ASCII))response=reader.ReadToEnd();
   }
  }catch(WebException error){
   Failure=error.Message;
   if(error.Response!=null)error.Response.Dispose();
   Interlocked.Exchange(ref offline,1);return null;
  }catch(IOException error){Failure=error.Message;Interlocked.Exchange(ref offline,1);return null;}
  var parts=response.Split(' ');
  long size,ticks;
  if(parts.Length!=3||!Regex.IsMatch(parts[0],"^[a-fA-F0-9]{64}$")||
     !long.TryParse(parts[1],out size)||!long.TryParse(parts[2],out ticks))
   throw new IOException("Invalid NAS checksum response.");
  file.Refresh();
  if(!file.Exists||size!=length||file.Length!=length||modified!=file.LastWriteTimeUtc||
     modified.Ticks-621355968000000000L!=ticks)
   throw new IOException("NAS and Windows file metadata differ. Check the NAS mapping for "+file.Name);
  Interlocked.Increment(ref verified);
  return parts[0].ToUpperInvariant();
 }
}
