; Compile alongside the prepared entry. No user windows or files are targeted.
#NoEnv
#SingleInstance Off
SetBatchLines, -1
SetWinDelay, 0
global P4 := {selected:0,manual:0,window:0,events:0,error:"",candidates:[]}
global C5 := {lastResult:true,variables:{}}
global Settings := {global:{},appProfiles:[]}
FileDelete, %A_ScriptDir%\profile-probe.txt
Gui, New, +HwndtestWindow, Phase4 controlled action probe
Gui, Show, x50 y50 w300 h200
P4.window := testWindow
target := "ahk_id " testWindow
Phase4RunAction("moveWindow",{target:target,x:123,y:145})
WinGetPos, x,y,w,h, % "ahk_id " testWindow
Assert(x=123 && y=145 && P4.error="","move window to explicit screen coordinates")
Phase4RunAction("resizeWindow",{target:target,width:500,height:350})
WinGetPos, x,y,w,h, % "ahk_id " testWindow
Assert(w=500 && h=350 && P4.error="","resize window to explicit outer dimensions")
Gui, Hide
Phase4RunAction("activateApplication",{target:target})
; Hidden windows are deliberately not eligible for activation.
Assert(P4.error!="","missing eligible activation target is diagnosed")
Gui, Show
Phase4RunAction("activateApplication",{target:target})
WinWaitActive, % "ahk_id " testWindow,, 2
Assert(!ErrorLevel && P4.error="","activate existing test window")
Phase4RunAction("activateApplication",{target:"ahk_exe phase4-does-not-exist.exe"})
Assert(P4.error!="","missing application reports action error")
Phase4RunAction("launchApplication",{filePath:A_ScriptDir "\missing.exe"})
Assert(P4.error!="","missing executable reports launch error")
; Legacy zero-parameter moveWindow uses the menu invocation point.
WinActivate, % target
WinWaitActive, % target,, 2
Assert(!ErrorLevel,"controlled window owns foreground before legacy move")
PieOpenLocX := 400, PieOpenLocY := 400
Phase4RunAction("moveWindow",{})
WinGetPos, x,y,w,h, % "ahk_id " testWindow
Assert(x=150 && Abs(y-(400-500/3))<=1,"legacy moveWindow semantics preserved")
; Exercise dispatch used by both renderers, not only the action helper.
runPieFunction({function:"moveWindow",params:{target:target,x:222,y:233}})
WinGetPos, x,y,w,h, % "ahk_id " testWindow
Assert(x=222 && y=233,"menu command dispatcher invokes window action")
WinActivate, % target
WinWaitActive, % target,, 2
Assert(!ErrorLevel,"controlled window owns foreground before legacy resize")
WinGetPos, x,y,w,h, % target
PieOpenLocX := x+450, PieOpenLocY := y+300
Phase4RunAction("resizeWindow",{})
WinGetPos, x,y,w,h, % "ahk_id " testWindow
Assert(w=450 && h=300,"legacy resizeWindow semantics preserved (actual " w "x" h ")")
helper := A_ScriptDir "\Action helper.exe"
Phase4RunAction("launchApplication",{filePath:helper})
WinWait, Phase4 launch helper,,3
Assert(!ErrorLevel && P4.error="","launch executable with spaces in path")
WinGet, helperPid, PID, Phase4 launch helper
Phase4RunAction("switchApplication",{filePath:helper,multipleInstanceApplication:false})
WinWaitActive, Phase4 launch helper,,2
Assert(!ErrorLevel,"original switchApplication activates existing instance")
WinClose, Phase4 launch helper
Process, WaitClose, % helperPid, 3
Assert(!ErrorLevel,"test helper closes cleanly")
Gui, Destroy
ExitApp, 0
Assert(condition,name) {
    FileAppend, % (condition ? "PASS " : "FAIL ") name "`n", %A_ScriptDir%\profile-probe.txt
    if (!condition)
        ExitApp, 2
}
#Include %A_ScriptDir%\PieMenu.ahk
