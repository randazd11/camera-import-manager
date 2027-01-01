using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Serialization;
using System.Security.Cryptography;

public sealed class Profile {
 public const string DefaultPattern="{yyyy}-{MM}-{dd}-{HH}h{mm}m{ss}";
 public static readonly string[] Labels={"JPEG","RAW","Video","Missing metadata","Unknown files"};
 public string Key="XT6", Name="X-T6";
 public bool TwoSlots=true;
 public bool LocalStaging=true;
 public bool Incremental;
 public string[] Folders;
 public string[] Patterns;
 public static Profile Default(string root){
  return new Profile{Folders=new[]{"JPEG","RAW","VIDEO",@"REVIEW\Missing Metadata",@"REVIEW\Unknown File Types"}.Select(d=>Path.Combine(root,d)).ToArray(),
   Patterns=new[]{DefaultPattern,DefaultPattern,DefaultPattern,"{original}","{original}"}};
 }
 public static string DeviceKey(string id){
  using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(id.ToUpperInvariant()))).Replace("-","");
 }
 public override string ToString(){return Name+(Key=="XT6"?"  (default)":"  ·  "+Key.Substring(0,8));}
 public static string Clean(string value){
  foreach(char c in Path.GetInvalidFileNameChars())value=value.Replace(c,'_');
  return value.Trim().TrimEnd('.');
 }
 public string Stem(int i,string time,string original){
  var pattern=Patterns[i];
  if(string.IsNullOrWhiteSpace(pattern)||pattern.Length>120)throw new ArgumentException("Enter a pattern of 1–120 characters.");
  var literal=Regex.Replace(pattern,@"\{(original|camera|yyyy|yy|MM|dd|HH|mm|ss)\}","");
  if(literal.IndexOfAny(new[]{'{','}'})>=0)throw new ArgumentException("Unknown token. Check spelling and case.");
  if(i>=3&&Regex.IsMatch(pattern,@"\{(?!camera|original)"))throw new ArgumentException("Review files can use {camera} and {original} only.");
  if(!Regex.IsMatch(pattern,@"\{(original|yyyy|yy|MM|dd|HH|mm|ss)\}"))throw new ArgumentException("Include {original} or a date/time token.");
  DateTime stamp=default(DateTime);
  if(Regex.IsMatch(pattern,@"\{(yyyy|yy|MM|dd|HH|mm|ss)\}")&&!DateTime.TryParseExact(time,"yyyy-MM-dd-HH'h'mm'm'ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp))return null;
  string result=Regex.Replace(pattern,@"\{(\w+)\}",m=>{
   string t=m.Groups[1].Value;
   return t=="camera"?Name:t=="original"?Clean(original):stamp.ToString(t,CultureInfo.InvariantCulture);
  });
  if(result.Length==0||result!=Clean(result)||Regex.IsMatch(result,@"^(CON|NUL|PRN|AUX|COM\d|LPT\d)(\.|$)",RegexOptions.IgnoreCase))throw new ArgumentException("Invalid Windows filename.");
  if(result.Length>160||Folders[i].Length+result.Length>240)throw new ArgumentException("Shorten this name or folder path.");
  return result;
 }
 public void Validate(){
  if(string.IsNullOrWhiteSpace(Name)||Name.Length>45||Clean(Name)!=Name)throw new ArgumentException("Use a valid camera name, up to 45 characters.");
  if(Folders==null||Patterns==null||Folders.Length!=5||Patterns.Length!=5)throw new ArgumentException("Incomplete camera profile.");
  for(int i=0;i<5;i++){
   string dir=Folders[i].Trim().Replace('/','\\');
   if(!Regex.IsMatch(dir,@"^(?:[a-zA-Z]:\\|\\\\[^\\?\.][^\\]*\\[^\\]+)")||dir.Contains("..")||dir.IndexOfAny(new[]{'*','?','"','<','>','|'})>=0||dir.Substring(2).Contains(":"))throw new ArgumentException(Labels[i]+": choose a full drive or network folder.");
   dir=Path.GetFullPath(dir).TrimEnd('\\');
   if(dir.Length<4||dir.Length>196||dir.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XT6Import"),StringComparison.OrdinalIgnoreCase))throw new ArgumentException(Labels[i]+": choose a dedicated destination folder.");
   Folders[i]=dir;
   Stem(i,"2027-01-01-14h32m05","DSCF0123");
  }
 }
 public string Pack(){
  using(var m=new MemoryStream()){new XmlSerializer(typeof(Profile)).Serialize(m,this);return Convert.ToBase64String(m.ToArray());}
 }
 public static Profile Unpack(string data){
  using(var m=new MemoryStream(Convert.FromBase64String(data))){
   var p=(Profile)new XmlSerializer(typeof(Profile)).Deserialize(m);p.Validate();return p;}
 }
 public static readonly string FilePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XT6Import","profiles.xml");
 public static List<Profile> Load(){
  if(!File.Exists(FilePath))return new List<Profile>{Default(Import.Share)};
  using(var f=new FileStream(FilePath,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
   var profiles=(List<Profile>)new XmlSerializer(typeof(List<Profile>)).Deserialize(f);
   foreach(var p in profiles)p.Validate();
   return profiles;
  }
 }
 public static void Save(List<Profile> profiles){
  foreach(var p in profiles)p.Validate();
  Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
  using(var f=File.Create(FilePath+".new")){new XmlSerializer(typeof(List<Profile>)).Serialize(f,profiles);f.Flush(true);}
  if(File.Exists(FilePath))File.Replace(FilePath+".new",FilePath,null);else File.Move(FilePath+".new",FilePath);
 }
}
