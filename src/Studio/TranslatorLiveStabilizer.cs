using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace Studio;

internal readonly record struct LiveAdaptiveColors(Color Background,Color Foreground,Color Border);
internal sealed record LiveZoneNorm(double Rx,double Ry,double Rw,double Rh);

internal static class TranslatorLiveStabilizer {
 static readonly Regex Spaces=new(@"\s+",RegexOptions.Compiled);

 internal static string NormalizeText(string text)=>
  string.IsNullOrWhiteSpace(text)?"":Spaces.Replace(text.Trim().ToLowerInvariant()," ");

 internal static double Similarity(string a,string b) {
  string na=NormalizeText(a),nb=NormalizeText(b);
  if(na.Length==0&&nb.Length==0)return 1.0;
  if(na.Length==0||nb.Length==0)return 0.0;
  if(string.Equals(na,nb,StringComparison.Ordinal))return 1.0;
  if(na.Length>256)na=na[..256];
  if(nb.Length>256)nb=nb[..256];
  int m=na.Length,n=nb.Length;
  var prev=new int[n+1];
  var curr=new int[n+1];
  for(int j=0;j<=n;j++)prev[j]=j;
  for(int i=1;i<=m;i++) {
   curr[0]=i;
   char ca=na[i-1];
   for(int j=1;j<=n;j++) {
    int cost=ca==nb[j-1]?0:1;
    curr[j]=Math.Min(Math.Min(curr[j-1]+1,prev[j]+1),prev[j-1]+cost);
   }
   (prev,curr)=(curr,prev);
  }
  return 1.0-(double)prev[n]/Math.Max(m,n);
 }

 internal static double OverlapScore(TranslatorOcrBlock a,TranslatorOcrBlock b) {
  double ax2=a.X+Math.Max(1,a.Width),ay2=a.Y+Math.Max(1,a.Height);
  double bx2=b.X+Math.Max(1,b.Width),by2=b.Y+Math.Max(1,b.Height);
  double ix=Math.Max(0,Math.Min(ax2,bx2)-Math.Max(a.X,b.X));
  double iy=Math.Max(0,Math.Min(ay2,by2)-Math.Max(a.Y,b.Y));
  double inter=ix*iy;
  double areaA=Math.Max(1,a.Width)*Math.Max(1,a.Height);
  double areaB=Math.Max(1,b.Width)*Math.Max(1,b.Height);
  double union=Math.Max(1,areaA+areaB-inter);
  double iou=inter/union;
  double acx=a.X+a.Width*0.5,acy=a.Y+a.Height*0.5;
  double bcx=b.X+b.Width*0.5,bcy=b.Y+b.Height*0.5;
  double minH=Math.Max(16,Math.Min(a.Height,b.Height));
  if(Math.Abs(acy-bcy)<=minH*0.65&&Math.Abs(acx-bcx)<=Math.Max(a.Width,b.Width)*0.35&&ix>=Math.Min(a.Width,b.Width)*0.45)
   return Math.Max(iou,0.55);
  return iou;
 }

 internal static bool IsSamePosition(TranslatorOcrBlock a,TranslatorOcrBlock b)=>OverlapScore(a,b)>=0.38;

 internal static LiveAdaptiveColors SampleAdaptiveColors(byte[] bgraPixels,int width,int height,int stride,TranslatorOcrBlock block) {
  if(bgraPixels==null||width<=0||height<=0||stride<width*4)
   return new(Color.FromArgb(236,20,23,32),Color.FromRgb(247,248,252),Color.FromArgb(60,255,255,255));
  int x0=Math.Clamp((int)Math.Floor(block.X),0,width-1);
  int y0=Math.Clamp((int)Math.Floor(block.Y),0,height-1);
  int x1=Math.Clamp((int)Math.Ceiling(block.X+block.Width),x0+1,width);
  int y1=Math.Clamp((int)Math.Ceiling(block.Y+block.Height),y0+1,height);

  long sumR=0,sumG=0,sumB=0;
  int count=0;
  void SamplePixel(int px,int py) {
   if(px<0||px>=width||py<0||py>=height)return;
   int idx=py*stride+px*4;
   if(idx+2>=bgraPixels.Length)return;
   sumB+=bgraPixels[idx];
   sumG+=bgraPixels[idx+1];
   sumR+=bgraPixels[idx+2];
   count++;
  }

  int stepX=Math.Max(1,(x1-x0)/18);
  int stepY=Math.Max(1,(y1-y0)/10);
  int pad=4;
  for(int x=x0;x<x1;x+=stepX) {
   SamplePixel(x,Math.Max(0,y0-pad));
   SamplePixel(x,Math.Min(height-1,y1+pad));
  }
  for(int y=y0;y<y1;y+=stepY) {
   SamplePixel(Math.Max(0,x0-pad),y);
   SamplePixel(Math.Min(width-1,x1+pad),y);
  }
  if(count==0) {
   SamplePixel(x0,y0);
   SamplePixel(x1-1,y1-1);
  }
  if(count==0)
   return new(Color.FromArgb(236,20,23,32),Color.FromRgb(247,248,252),Color.FromArgb(60,255,255,255));

  double avgR=sumR/(double)count;
  double avgG=sumG/(double)count;
  double avgB=sumB/(double)count;
  double luma=0.2126*avgR+0.7152*avgG+0.0722*avgB;
  if(luma<132) {
   byte bgR=(byte)Math.Clamp(avgR*0.68,14,72);
   byte bgG=(byte)Math.Clamp(avgG*0.68,16,74);
   byte bgB=(byte)Math.Clamp(avgB*0.72,22,86);
   return new(Color.FromArgb(238,bgR,bgG,bgB),Color.FromRgb(247,248,252),Color.FromArgb(66,255,255,255));
  }else {
   byte bgR=(byte)Math.Clamp(avgR+(255-avgR)*0.24,205,252);
   byte bgG=(byte)Math.Clamp(avgG+(255-avgG)*0.24,205,252);
   byte bgB=(byte)Math.Clamp(avgB+(255-avgB)*0.24,205,252);
   return new(Color.FromArgb(244,bgR,bgG,bgB),Color.FromRgb(21,23,34),Color.FromArgb(56,22,26,40));
  }
 }

 internal static (Color Background,Color Foreground) SampleSeamlessColors(byte[] bgraPixels,int width,int height,int stride,TranslatorOcrBlock block) {
  if(bgraPixels==null||width<=0||height<=0||stride<width*4)
   return (Color.FromRgb(16,18,24),Color.FromRgb(245,246,250));
  int x0=Math.Clamp((int)Math.Floor(block.X),0,width-1);
  int y0=Math.Clamp((int)Math.Floor(block.Y),0,height-1);
  int x1=Math.Clamp((int)Math.Ceiling(block.X+block.Width),x0+1,width);
  int y1=Math.Clamp((int)Math.Ceiling(block.Y+block.Height),y0+1,height);

  var bgR=new List<byte>(64);var bgG=new List<byte>(64);var bgB=new List<byte>(64);
  void AddBg(int px,int py) {
   if(px<0||px>=width||py<0||py>=height)return;
   int idx=py*stride+px*4;
   if(idx+2>=bgraPixels.Length)return;
   bgB.Add(bgraPixels[idx]);bgG.Add(bgraPixels[idx+1]);bgR.Add(bgraPixels[idx+2]);
  }
  int stepX=Math.Max(1,(x1-x0)/20);
  int stepY=Math.Max(1,(y1-y0)/10);
  foreach(int pad in new[]{3,6}) {
   for(int x=x0;x<x1;x+=stepX){AddBg(x,Math.Max(0,y0-pad));AddBg(x,Math.Min(height-1,y1+pad));}
   for(int y=y0;y<y1;y+=stepY){AddBg(Math.Max(0,x0-pad),y);AddBg(Math.Min(width-1,x1+pad),y);}
  }
  if(bgR.Count==0){AddBg(x0,y0);AddBg(x1-1,y1-1);}
  bgR.Sort();bgG.Sort();bgB.Sort();
  byte medR=bgR.Count>0?bgR[bgR.Count/2]:(byte)18;
  byte medG=bgG.Count>0?bgG[bgG.Count/2]:(byte)20;
  byte medB=bgB.Count>0?bgB[bgB.Count/2]:(byte)26;
  var bg=Color.FromRgb(medR,medG,medB);
  double bgLuma=0.2126*medR+0.7152*medG+0.0722*medB;

  var fgR=new List<byte>(48);var fgG=new List<byte>(48);var fgB=new List<byte>(48);
  int inStepX=Math.Max(1,(x1-x0)/24);
  int inStepY=Math.Max(1,(y1-y0)/12);
  for(int y=y0;y<y1;y+=inStepY) {
   for(int x=x0;x<x1;x+=inStepX) {
    int idx=y*stride+x*4;
    if(idx+2>=bgraPixels.Length)continue;
    byte b=bgraPixels[idx],g=bgraPixels[idx+1],r=bgraPixels[idx+2];
    double l=0.2126*r+0.7152*g+0.0722*b;
    if(Math.Abs(l-bgLuma)>=62) {
     fgR.Add(r);fgG.Add(g);fgB.Add(b);
    }
   }
  }
  Color fallbackFg=bgLuma<132?Color.FromRgb(245,246,250):Color.FromRgb(20,22,31);
  if(fgR.Count>=4) {
   fgR.Sort();fgG.Sort();fgB.Sort();
   // Use upper-contrast quartile when bg is dark, lower quartile when bg is light so anti-aliased edges don't dim text
   int pick=bgLuma<132?(int)(fgR.Count*0.75):(int)(fgR.Count*0.25);
   pick=Math.Clamp(pick,0,fgR.Count-1);
   var sampled=Color.FromRgb(fgR[pick],fgG[pick],fgB[pick]);
   if(ContrastRatio(bg,sampled)>=5.5)return (bg,sampled);
  }
  return (bg,fallbackFg);
 }

 internal static double ContrastRatio(Color a,Color b) {
  static double Rel(Color c) {
   static double Ch(byte v) {
    double s=v/255.0;
    return s<=0.03928?s/12.92:Math.Pow((s+0.055)/1.055,2.4);
   }
   return 0.2126*Ch(c.R)+0.7152*Ch(c.G)+0.0722*Ch(c.B);
  }
  double la=Rel(a),lb=Rel(b);
  double hi=Math.Max(la,lb),lo=Math.Min(la,lb);
  return (hi+0.05)/(lo+0.05);
 }

 internal static Int32Rect ToPixelRect(LiveZoneNorm zone,int width,int height) {
  if(zone==null||width<=0||height<=0)return Int32Rect.Empty;
  int x=Math.Clamp((int)Math.Round(zone.Rx*width),0,Math.Max(0,width-1));
  int y=Math.Clamp((int)Math.Round(zone.Ry*height),0,Math.Max(0,height-1));
  int w=Math.Clamp((int)Math.Round(zone.Rw*width),24,Math.Max(1,width-x));
  int h=Math.Clamp((int)Math.Round(zone.Rh*height),16,Math.Max(1,height-y));
  return new(x,y,w,h);
 }

 internal static LiveZoneNorm FromPixelRect(Int32Rect rect,int width,int height) {
  if(width<=0||height<=0||rect.Width<=0||rect.Height<=0)return null;
  double rx=Math.Clamp(rect.X/(double)width,0,0.95);
  double ry=Math.Clamp(rect.Y/(double)height,0,0.95);
  double rw=Math.Clamp(rect.Width/(double)width,0.03,1.0-rx);
  double rh=Math.Clamp(rect.Height/(double)height,0.02,1.0-ry);
  return new(rx,ry,rw,rh);
 }
}

internal static class LiveZoneStore {
 static readonly JsonSerializerOptions JsonOptions=new(){WriteIndented=true};

 internal static string DefaultPath=>Path.Combine(TranslationModels.Root,"live-zones.json");

 static string Key(string processName)=>string.IsNullOrWhiteSpace(processName)?"default":processName.Trim().ToLowerInvariant();

 internal static Dictionary<string,LiveZoneNorm> LoadAll(string path=null) {
  string file=path??DefaultPath;
  if(!File.Exists(file))return new(StringComparer.OrdinalIgnoreCase);
  try {
   var map=JsonSerializer.Deserialize<Dictionary<string,LiveZoneNorm>>(File.ReadAllText(file));
   return map!=null?new(map,StringComparer.OrdinalIgnoreCase):new(StringComparer.OrdinalIgnoreCase);
  }catch {
   return new(StringComparer.OrdinalIgnoreCase);
  }
 }

 internal static LiveZoneNorm Load(string processName,string path=null)=>
  LoadAll(path).TryGetValue(Key(processName),out var zone)?zone:null;

 internal static void Save(string processName,LiveZoneNorm zone,string path=null) {
  if(zone==null)return;
  string file=path??DefaultPath;
  var map=LoadAll(file);
  map[Key(processName)]=zone;
  WriteAtomic(file,map);
 }

 internal static void Clear(string processName,string path=null) {
  string file=path??DefaultPath;
  var map=LoadAll(file);
  if(!map.Remove(Key(processName)))return;
  WriteAtomic(file,map);
 }

 static void WriteAtomic(string file,Dictionary<string,LiveZoneNorm> map) {
  Directory.CreateDirectory(Path.GetDirectoryName(file)!);
  string tmp=file+".tmp";
  File.WriteAllText(tmp,JsonSerializer.Serialize(map,JsonOptions));
  File.Move(tmp,file,true);
 }
}
