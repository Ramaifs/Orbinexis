using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Studio;

internal static class TranslatorCredentials {
 const uint Generic=1,LocalMachine=2;
 const int NotFound=1168,MaxKeyLength=1280;

 static string Target(string provider,string endpoint) {
  string scope=StudioPreferences.DefaultPath.ToUpperInvariant();
  if(provider=="cloud-llm") {
   if(!Uri.TryCreate(endpoint,UriKind.Absolute,out var address)||address.Scheme!="https"||address.UserInfo.Length!=0)
    throw new InvalidDataException("Укажите адрес HTTPS для модели API.");
   scope+="\n"+address.GetLeftPart(UriPartial.Authority);
  }
  string fingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scope)));
  return "Orbinexis/Translator/"+provider+"/"+fingerprint;
 }
 internal static bool Has(string provider,string endpoint)=>Read(provider,endpoint,readKey:false)!=null;
 internal static string Get(string provider,string endpoint)=>Read(provider,endpoint,readKey:true);
 static string Read(string provider,string endpoint,bool readKey) {
  if(!CredRead(Target(provider,endpoint),Generic,0,out var pointer)) {
   int error=Marshal.GetLastWin32Error();
   if(error==NotFound)return null;
   throw StorageError(error);
  }
  try {
   var credential=Marshal.PtrToStructure<Credential>(pointer);
   if(credential.BlobSize==0)return null;
   return readKey?Marshal.PtrToStringUni(credential.Blob,checked((int)credential.BlobSize/2)):"";
  }finally{CredFree(pointer);}
 }
 internal static void Save(string provider,string endpoint,string key) {
  key=key.Trim();
  if(key.Length==0||key.Length>MaxKeyLength||key.Any(character=>char.IsWhiteSpace(character)||char.IsControl(character)))
   throw new InvalidDataException("Вставьте API-ключ без пробелов и переносов строки.");
  string target=Target(provider,endpoint);
  var pointer=Marshal.StringToCoTaskMemUni(key);
  try {
   var credential=new Credential{Type=Generic,Target=target,Blob=pointer,BlobSize=(uint)key.Length*2,Persist=LocalMachine};
   if(!CredWrite(ref credential,0))throw StorageError(Marshal.GetLastWin32Error());
  }finally{Marshal.ZeroFreeCoTaskMemUnicode(pointer);}
 }
 internal static void Remove(string provider,string endpoint) {
  if(!CredDelete(Target(provider,endpoint),Generic,0)) {
   int error=Marshal.GetLastWin32Error();
   if(error!=NotFound)throw StorageError(error);
  }
 }
 static IOException StorageError(int code)=>new("Диспетчер учётных данных Windows недоступен.",new Win32Exception(code));

 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct Credential {
  public uint Flags,Type;
  public string Target,Comment;
  public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
  public uint BlobSize;
  public IntPtr Blob;
  public uint Persist,AttributeCount;
  public IntPtr Attributes;
  public string TargetAlias,UserName;
 }
 [DllImport("advapi32.dll",EntryPoint="CredReadW",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern bool CredRead(string target,uint type,uint flags,out IntPtr credential);
 [DllImport("advapi32.dll",EntryPoint="CredWriteW",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern bool CredWrite(ref Credential credential,uint flags);
 [DllImport("advapi32.dll",EntryPoint="CredDeleteW",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern bool CredDelete(string target,uint type,uint flags);
 [DllImport("advapi32.dll")]static extern void CredFree(IntPtr buffer);
}
