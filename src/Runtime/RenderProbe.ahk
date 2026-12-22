#NoEnv
#NoTrayIcon
#SingleInstance Off
SetBatchLines, -1
ListLines, Off
#Include %A_ScriptDir%\lib\Gdip_All.ahk
#Include %A_ScriptDir%\lib\GdipHelper.ahk
#Include %A_ScriptDir%\lib\BGFunks.ahk
#Include %A_ScriptDir%\lib\PieFunctions.ahk
#Include %A_ScriptDir%\lib\Json.ahk
#Include %A_ScriptDir%\lib\ModernRadial.ahk
global ModernProbe := true
global ModernHighlight := true
global Mon := {pieDPIScale:1}
global G, Width, Height, Settings, BitmapPadding
FileEncoding, UTF-8
FileRead, jsonText, %A_ScriptDir%\AHPSettings.json
Settings := Json.Load(jsonText)
pToken := Gdip_Startup()
menu := Settings.appProfiles[1].pieKeys[1].pieMenus[1]
if (ModernRegion(4,20,0,45,0,false) != 0 || ModernRegion(4,20,60,45,0,true) != 1)
    ExitApp, 2
for _, scale in [1,1.5] {
    Mon.pieDPIScale := scale
    Width := Ceil(920*scale)
    Height := Ceil(640*scale)
    bitmap := Gdip_CreateBitmap(Width,Height)
    G := Gdip_GraphicsFromImage(bitmap)
    ModernDrawPie({},menu,Width/2,Height/2,60*scale,45,0)
    ; The center and outer corner must remain transparent.
    if (Gdip_GetPixel(bitmap,0,0) != 0 || Gdip_GetPixel(bitmap,Width//2,Height//2) != 0)
        ExitApp, 3
    output := A_ScriptDir . "\render-" scale ".png"
    Gdip_SaveBitmapToFile(bitmap,output)
    Loop, 100
        ModernDrawPie({},menu,Width/2,Height/2,60*scale,45,0)
    ModernHighlight := false
    ModernDrawPie({},menu,Width/2,Height/2,60*scale,45,0)
    Gdip_SaveBitmapToFile(bitmap,A_ScriptDir . "\render-no-highlight-" scale ".png")
    ModernHighlight := true
    Gdip_DeleteGraphics(G)
    Gdip_DisposeImage(bitmap)
    G := 0
}
card := ModernCard(400,300,90,100,200,54,{left:0,top:0,right:900,bottom:600})
line := ModernConnector(400,300,30,card)
if (Abs(line.x1-430)>0.01 || Abs(line.x2-card.x)>0.01)
    ExitApp, 4
for _, scale in [1,1.5,2] {
    bounds := {left:0,top:0,right:1920*scale,bottom:1080*scale}
    for _, corner in [[0,0],[1920*scale,0],[0,1080*scale],[1920*scale,1080*scale]] {
        card := ModernCard(corner[1],corner[2],45,120*scale,240*scale,54*scale,bounds)
        if (card.x<0 || card.y<0 || card.x+card.w>bounds.right || card.y+card.h>bounds.bottom)
            ExitApp, 5
    }
}
Width := 400
Height := 300
StartDrawGDIP()
ClearDrawGDIP()
before := DllCall("GetGuiResources","Ptr",DllCall("GetCurrentProcess","Ptr"),"UInt",0)
Loop, 100 {
    StartDrawGDIP()
    ClearDrawGDIP()
}
after := DllCall("GetGuiResources","Ptr",DllCall("GetCurrentProcess","Ptr"),"UInt",0)
FileAppend, GDI before=%before% after=%after%`n, %A_ScriptDir%\buffer-probe.txt
if (after != before)
    ExitApp, 6
ModernReleaseBuffer()
Gdip_Shutdown(pToken)
FileAppend, PASS transparent center/corner; selection; connector boundaries; 100 draws; 100/150pct render; card bounds 100/150/200pct`n, %A_ScriptDir%\render-probe.txt
ExitApp, 0
