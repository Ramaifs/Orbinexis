#NoEnv
#SingleInstance Off
SetBatchLines, -1
global C5 := {running:true,variables:{},lastResult:true,log:[],stack:[],steps:0,cancel:false,status:"probe",started:A_TickCount}
FileDelete, %A_ScriptDir%\combined-probe.txt
try {
    value := C5Sha256(A_ScriptFullPath)
    FileAppend, % "HASH " value "`n", %A_ScriptDir%\combined-probe.txt
    script := A_ScriptDir "\probe approved.ahk"
    file := FileOpen(script,"w","UTF-8")
    file.Write("#NoEnv`nSleep, 100`nExitApp, 0`n"), file.Close()
    params := {filePath:script,scriptHash:C5Sha256(script),interpreter:A_ScriptDir "\script-tools\AutoHotkey.exe",interpreterHash:C5Sha256(A_ScriptDir "\script-tools\AutoHotkey.exe")}
    FileAppend, % "SCRIPT HASH " params.scriptHash "`n", %A_ScriptDir%\combined-probe.txt
    C5RunScript(params)
    FileAppend, % "PASS approved script launch`n", %A_ScriptDir%\combined-probe.txt
    DllCall("WaitForSingleObject","Ptr",C5.scriptHandle,"UInt",2000)
    DllCall("CloseHandle","Ptr",C5.scriptHandle)
    global P4 := {selected:0,error:"",candidates:[]}, Settings := {global:{},appProfiles:[]}
    Gui, New, +HwndtestWindow, Combined controlled condition
    Gui, Show, NA x30 y30 w200 h100
    target := "ahk_id " testWindow
    P4.window := testWindow
    Phase4RunAction("conditional",{when:{op:"all",children:[{kind:"always",value:"true"},{op:"not",children:[{kind:"always",value:"false"}]}]},then:{function:"moveWindow",params:{target:target,x:123,y:145}},else:{function:"moveWindow",params:{target:target,x:300,y:300}}})
    WinGetPos, x,y,,, % target
    if (x!=123 || y!=145 || P4.error!="")
        throw Exception("Standalone conditional action selected wrong branch")
    FileAppend, % "PASS standalone conditional dispatch uses AND NOT`n", %A_ScriptDir%\combined-probe.txt
    Phase4RunAction("conditional",{when:{kind:"always",value:"false"},then:{function:"none",params:{}},else:{function:"moveWindow",params:{target:target,x:234,y:256}}})
    WinGetPos, x,y,,, % target
    if (x!=234 || y!=256 || P4.error!="")
        throw Exception("Standalone conditional else branch failed")
    FileAppend, % "PASS standalone conditional else dispatch`n", %A_ScriptDir%\combined-probe.txt
    Phase4RunAction("launchApplication",{filePath:A_ScriptDir "\not-installed.exe"})
    Phase4RunAction("conditional",{when:{kind:"lastResult",value:"false"},then:{function:"moveWindow",params:{target:target,x:345,y:123}},else:{function:"none",params:{}}})
    WinGetPos, x,y,,, % target
    if (x!=345 || y!=123)
        throw Exception("Standalone previous-result condition failed")
    FileAppend, % "PASS standalone condition uses previous action result`n", %A_ScriptDir%\combined-probe.txt
    Gui, Destroy
    Settings.global.studioAutomation := {actionsEnabled:true,chains:[{id:"dispatch",name:"Dispatch",entry:"t",timeoutMs:1000,maxSteps:20,nodes:[{id:"t",type:"Trigger",name:"Trigger",next:"v"},{id:"v",type:"Variable",name:"Variable",variable:"dispatched",operation:"set",value:"yes",next:"e"},{id:"e",type:"End",name:"End"}]}]}
    C5.running := false
    runPieFunction({function:"chain",params:{chainId:"dispatch"}})
    start := A_TickCount
    while (C5.running && A_TickCount-start<2000)
        Sleep, 10
    if (C5.status!="success" || C5.variables.dispatched!="yes")
        throw Exception("Menu dispatcher did not execute serialized chain")
    FileAppend, % "PASS menu dispatcher runs serialized chain`n", %A_ScriptDir%\combined-probe.txt
    Phase4RunAction("runScript",params)
    start := A_TickCount
    while (C5.running && A_TickCount-start<2000)
        Sleep, 10
    if (C5.status!="success" || C5.variables.dispatched!="yes")
        throw Exception("Standalone script or session variables failed")
    FileAppend, % "PASS standalone approved script preserves session variables`n", %A_ScriptDir%\combined-probe.txt
    ExitApp, 0
} catch e {
    FileAppend, % "ERROR " e.Message " | " e.What " | line " e.Line " | " e.Extra "`n", %A_ScriptDir%\combined-probe.txt
    ExitApp, 2
}
#Include %A_ScriptDir%\PieMenu.ahk
