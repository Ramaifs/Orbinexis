#NoEnv
#NoTrayIcon
#SingleInstance Off
SetBatchLines, -1
#Include %A_ScriptDir%\lib\Gdip_All.ahk
#Include %A_ScriptDir%\lib\GdipHelper.ahk
FileDelete, %A_ScriptDir%\position-probe.txt
; Exercise the actual presentation seam, without hotkeys or another app's window.
SetUpGDIP(10,10,120,100)
StartDrawGDIP()
ClearDrawGDIP()
brush := Gdip_BrushCreateSolid(0xff9bea42)
Gdip_FillRectangle(G,brush,0,0,120,100)
Gdip_DeleteBrush(brush)
EndDrawGDIP()
SetUpGDIP(400,200,120,100)
WinGetPos, oldX, oldY, , , ahk_id %hwnd1%
visible := DllCall("IsWindowVisible","Ptr",hwnd1)
FileAppend, Before next frame: visible=%visible% x=%oldX% y=%oldY% target=400/200`n, %A_ScriptDir%\position-probe.txt
if (visible && (oldX != 400 || oldY != 200))
    ExitApp, 2
StartDrawGDIP()
ClearDrawGDIP()
EndDrawGDIP()
WinGetPos, actualX, actualY, , , ahk_id %hwnd1%
if (actualX != 400 || actualY != 200)
    ExitApp, 3
; Returning to idle must hide, even though no further drawing is requested.
SetUpGDIP(0,0,0,0)
if (DllCall("IsWindowVisible","Ptr",hwnd1))
    ExitApp, 4
Loop, 100 {
    targetX := Mod(A_Index,2) ? 80 : 420
    targetY := Mod(A_Index,2) ? 90 : 230
    size := Mod(A_Index,2) ? 120 : 180
    SetUpGDIP(targetX,targetY,size,100)
    if (DllCall("IsWindowVisible","Ptr",hwnd1))
        ExitApp, 5
    StartDrawGDIP()
    ClearDrawGDIP()
    EndDrawGDIP()
    WinGetPos, actualX, actualY, actualW, actualH, ahk_id %hwnd1%
    if (actualX != targetX || actualY != targetY || actualW != size || actualH != 100)
        ExitApp, 6
    ; Same-position redraw should not hide or re-show an already placed surface.
    SetUpGDIP(targetX,targetY,size,100)
    if (!DllCall("IsWindowVisible","Ptr",hwnd1))
        ExitApp, 7
    SetUpGDIP(0,0,0,0)
    if (DllCall("IsWindowVisible","Ptr",hwnd1))
        ExitApp, 8
}
FileAppend, PASS old frame hidden during relocation; next frame at target; idle hidden`n, %A_ScriptDir%\position-probe.txt
SetUpGDIP(123.5,145.5,180.5,100.5)
StartDrawGDIP()
ClearDrawGDIP()
EndDrawGDIP()
WinGetPos, fractionX, fractionY, fractionW, fractionH, ahk_id %hwnd1%
if (fractionX != 124 || fractionY != 146 || fractionW != 181 || fractionH != 101)
    ExitApp, 9
FileAppend, PASS 100 alternating positions/sizes; same-position redraw stays visible`n, %A_ScriptDir%\position-probe.txt
FileAppend, PASS fractional DPI geometry rounds consistently`n, %A_ScriptDir%\position-probe.txt
ExitApp, 0
