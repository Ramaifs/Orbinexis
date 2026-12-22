#NoEnv
#SingleInstance Off
SetBatchLines, -1
global P4 := {selected:0,manual:0,window:0,events:0,error:"",candidates:[]}
global C5 := {lastResult:true,variables:{}}
global Settings := {global:{studioPlayer:{filePath:A_ScriptFullPath}},appProfiles:[]}
global received := 0, acknowledge := true
FileDelete, %A_ScriptDir%\media-probe.txt
Gui, New, +HwndmediaWindow, Controlled media receiver
Gui, Show, w200 h100
OnMessage(0x319,"MediaReceived")
WinGet, before, ID, A
for command,expected in {next:11,previous:12,playPause:14,stop:13} {
    Sleep, 30
    received := 0
    Phase4RunAction("mediaControl",{command:command})
    Assert(received=expected && P4.error="","selected player receives " command " (received=" received ", error=" P4.error ")")
}
WinGet, after, ID, A
Assert(before=after,"media command does not change foreground")
Settings.global.studioPlayer.filePath := A_ScriptDir "\missing-player.exe"
received := 0
Phase4RunAction("mediaControl",{command:"next"})
Assert(P4.error!="" && received=0,"missing selected player reports error without broadcasting")
Sleep, 30
Phase4RunAction("mediaControl",{command:"playPause",playerExe:A_ScriptFullPath})
Assert(received=14 && P4.error="","per-action player overrides project setting")
acknowledge := false
Sleep, 30
Phase4RunAction("mediaControl",{command:"next",playerExe:A_ScriptFullPath})
Assert(P4.error!="","unhandled targeted media command is diagnosed")
Phase4RunAction("mediaControl",{command:"unknown",playerExe:A_ScriptFullPath})
Assert(P4.error!="","unknown media command rejected")
Phase4RunAction("mediaControl",{command:"open",playerExe:A_ScriptDir "\Action helper.exe"})
WinWait, Phase4 launch helper,,3
Assert(!ErrorLevel && P4.error="","open selected player launches controlled helper")
WinGet, helperPid, PID, Phase4 launch helper
WinClose, Phase4 launch helper
Process, WaitClose, % helperPid,3
Assert(!ErrorLevel,"owned player helper closes cleanly")
Gui, Destroy
ExitApp, 0
MediaReceived(wParam,lParam){
    global received,acknowledge
    received := (lParam>>16)&0xFFF
    return acknowledge ? 1 : 0
}
Assert(condition,name){
    FileAppend, % (condition ? "PASS " : "FAIL ") name "`n", %A_ScriptDir%\media-probe.txt
    if (!condition)
        ExitApp,2
}
#Include %A_ScriptDir%\PieMenu.ahk
