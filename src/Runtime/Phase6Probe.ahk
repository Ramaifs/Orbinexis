#NoEnv
#SingleInstance Off
SetBatchLines, -1
FileDelete, %A_ScriptDir%\phase6-probe.txt
menu := {radius:30,pieAngle:0,studioRings:{enabled:true,radii:[160,360],transition:"nearest"},functions:[{label:"Center"},{label:"Inner",studioRing:0},{label:"Outer",studioRing:1},{label:"Inner2",studioRing:0}]}
Assert(P6Region(menu,160,20,0)=1,"native inner ring mapping")
menu.functions[2].Delete("studioRing")
Assert(P6Region(menu,160,20,0)=1,"unassigned legacy sector defaults to first ring")
Assert(P6Region(menu,360,20,0)=2,"native outer ring mapping")
Assert(P6Region(menu,10,20,0)=0,"native common center")
Assert(P6Region(menu,320,20,0,2)=1,"native DPI distance mapping")
menu.studioRings.transition := "gap"
Assert(P6Region(menu,260,20,0)=0,"native gap boundary")
sector := {label:"Base",function:"none",params:{},studioRing:1,studioDynamic:{enabled:true,variants:[{when:{kind:"exe",value:"editor.exe"},sector:{label:"First",function:"sendText",params:{text:["test"]},icon:{symbol:"openURL"}}},{when:{kind:"clipboardText"},sector:{label:"Second",function:"none",params:{}}}]}}
resolved := P6Resolve(sector,{exe:"EDITOR.EXE",clipboardText:true})
Assert(resolved.label="First" && resolved.studioRing=1,"native first-match snapshot preserves ring")
Assert(P6Resolve(sector,{exe:"other.exe",clipboardText:true}).label="Second","native clipboard condition")
Assert(P6Resolve(sector,{exe:"other.exe",clipboardText:false}).label="Base","native default fallback")
resolved.label := "Changed"
Assert(sector.label="Base" && sector.studioDynamic.variants[1].sector.label="First","native snapshot leaves source untouched")
sector.studioDynamic.variants[1].sector.visible := false
Assert(P6Resolve(sector,{exe:"editor.exe"}).function="none","native hidden state cannot execute action")
Assert(P6Recognize([{x:0,y:0},{x:0,y:-40},{x:40,y:-40}],30,20)="U,R","native cardinal gesture")
Assert(P6Recognize([{x:0,y:0},{x:40,y:-40}],30,20)="UR","native diagonal gesture")
Assert(P6Recognize([{x:0,y:0},{x:1,y:2}],30,20)="","native short gesture ignored")
Assert(P6Recognize([{x:0,y:0},{x:40,y:-17}],30,10)="","native ambiguous angle rejected")
Assert(P6Direction(0.41421356237,-1,22.5)="","native exactly ambiguous boundary rejected")
Assert(P6Recognize([{x:0,y:0},{x:0,y:-40},{x:0,y:-80}],30,20)="U","native straight samples collapsed")
Assert(P6Matches({kind:"title",value:"Report"},{title:"Monthly REPORT"}),"native title substring")
menu.functions[1] := {function:"sendText",params:{text:["center"]}}
Assert(P6Selected(menu,0,260,1).function="none","ring gap cannot accidentally execute center action")
Assert(P6Selected(menu,0,10,1).function="sendText","real center retains its action")
key := {studioGestures:{minDistance:30,tolerance:20,items:[{directions:"U,R",targetId:"target"}]},pieMenus:[{functions:[{studioSectorId:"target",function:"none",params:{}}]}]}
capture := {points:[],started:0,window:1,cancelled:false,active:true}
P6CaptureSample(capture,0,0,true,false,1,1)
P6CaptureSample(capture,0,-40,true,false,1,2)
Assert(P6CaptureSample(capture,40,-40,true,false,1,3),"capture stays active while held")
Assert(!P6CaptureSample(capture,40,-40,false,false,1,4),"release completes capture")
Assert(P6GestureResult(key,capture).state="executed","completed capture resolves assigned target")
capture.active := true
P6CaptureSample(capture,40,-40,false,true,1,5)
Assert(P6GestureResult(key,capture).state="cancelled","cancel takes precedence over simultaneous release")
capture := {points:[],started:0,window:1,cancelled:false,active:true}
Assert(!P6CaptureSample(capture,0,0,true,false,2,1) && capture.cancelled,"window change cancels capture")
capture := {points:[],started:0,window:1,cancelled:false,active:true}
Assert(!P6CaptureSample(capture,0,0,true,false,1,10001) && capture.cancelled,"gesture timeout cancels capture")
ExitApp, 0
Assert(condition,name) {
    FileAppend, % (condition ? "PASS " : "FAIL ") name "`n", %A_ScriptDir%\phase6-probe.txt
    if (!condition)
        ExitApp, 2
}
#Include %A_ScriptDir%\PieMenu.ahk
