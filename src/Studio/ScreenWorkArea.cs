using System.Runtime.InteropServices;

namespace Studio;

public readonly record struct PixelRect(int Left,int Top,int Right,int Bottom) {
 public int Width=>Math.Max(0,Right-Left);
 public int Height=>Math.Max(0,Bottom-Top);
}

public readonly record struct ClampedWindowPlacement(
 int X,
 int Y,
 int Width,
 int Height,
 bool PlacedAbove,
 double CaretLeftDip
);

internal static class ScreenWorkArea {
 internal static ClampedWindowPlacement ClampPopup(
  PixelRect workArea,
  PixelRect anchorPx,
  int popupWidthPx,
  int popupHeightPx,
  double dpiScaleX,
  bool preferAbove=true,
  int gapPx=6,
  int horizontalOffsetPx=-24) {
  double scaleX=dpiScaleX>0.25&&double.IsFinite(dpiScaleX)?dpiScaleX:1.0;
  int width=Math.Max(1,Math.Min(popupWidthPx,Math.Max(1,workArea.Width)));
  int height=Math.Max(1,Math.Min(popupHeightPx,Math.Max(1,workArea.Height)));
  int minX=workArea.Left;
  int maxX=Math.Max(minX,workArea.Right-width);
  int minY=workArea.Top;
  int maxY=Math.Max(minY,workArea.Bottom-height);

  bool hasAnchor=anchorPx.Width>0||anchorPx.Height>0;
  int targetX=anchorPx.Left+horizontalOffsetPx;
  int x=Math.Clamp(targetX,minX,maxX);

  bool fitsAbove=anchorPx.Top-height-gapPx>=workArea.Top;
  bool fitsBelow=anchorPx.Bottom+height+gapPx<=workArea.Bottom;
  bool placeAbove=preferAbove
   ?(fitsAbove||!fitsBelow)
   :(!fitsBelow&&fitsAbove);

  int rawY=placeAbove?anchorPx.Top-height-gapPx:anchorPx.Bottom+gapPx;
  int y=Math.Clamp(rawY,minY,maxY);

  int anchorCenterX=hasAnchor?anchorPx.Left+Math.Min(anchorPx.Width/2,64):anchorPx.Left;
  double widthDip=Math.Max(80,width/scaleX);
  double caretLeftDip=Math.Clamp((anchorCenterX-x)/scaleX-8.0,22.0,Math.Max(22.0,widthDip-38.0));
  return new(x,y,width,height,placeAbove,caretLeftDip);
 }

 internal static PixelRect ClampDragPosition(PixelRect workArea,int leftPx,int topPx,int widthPx,int heightPx) {
  int width=Math.Max(1,Math.Min(widthPx,Math.Max(1,workArea.Width)));
  int height=Math.Max(1,Math.Min(heightPx,Math.Max(1,workArea.Height)));
  int minX=workArea.Left;
  int maxX=Math.Max(minX,workArea.Right-width);
  int minY=workArea.Top;
  int maxY=Math.Max(minY,workArea.Bottom-height);
  int x=Math.Clamp(leftPx,minX,maxX);
  int y=Math.Clamp(topPx,minY,maxY);
  return new(x,y,x+width,y+height);
 }

 internal static bool TryGetWorkAreaForPoint(int screenX,int screenY,out PixelRect workArea,out double dpiScaleX) {
  workArea=default;
  dpiScaleX=1.0;
  var monitor=MonitorFromPoint(new NativePoint(screenX,screenY),2);
  if(monitor==IntPtr.Zero)return false;
  var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
  if(!GetMonitorInfo(monitor,ref info))return false;
  workArea=new PixelRect(info.Work.Left,info.Work.Top,info.Work.Right,info.Work.Bottom);
  try {
   if(GetDpiForMonitor(monitor,0,out uint dpiX,out _) == 0 && dpiX >= 48)
    dpiScaleX=dpiX/96.0;
  }catch(EntryPointNotFoundException){}
  return true;
 }

 [StructLayout(LayoutKind.Sequential)]readonly record struct NativePoint(int X,int Y);
 [StructLayout(LayoutKind.Sequential)]struct NativeRect{public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)]struct MonitorInfo{public int Size;public NativeRect Monitor,Work;public uint Flags;}
 [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(NativePoint point,uint flags);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
 [DllImport("shcore.dll")]static extern int GetDpiForMonitor(IntPtr monitor,int dpiType,out uint dpiX,out uint dpiY);
}
