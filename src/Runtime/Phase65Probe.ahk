#NoEnv
#SingleInstance Off
SetBatchLines, -1
global P4 := {selected:0,manual:0,window:0,events:0,error:"",candidates:[]}
global C5 := {lastResult:true,variables:{}}
global ModernProbe := true, ModernHighlight := true, ModernImages := {}
global Mon := {pieDPIScale:1}
Width := 1000, Height := 800
FileDelete, %A_ScriptDir%\phase65-probe.txt
FileRead, jsonText, %A_ScriptDir%\phase65-renderer.json
global Settings := JSON.Load(jsonText)
try {
    folder := A_ScriptDir "\phase65 batch & space"
    FileCreateDir, % folder
    batch := folder "\controlled job.cmd"
    if (FileExist(batch))
        FileDelete, % batch
    if (FileExist(folder "\working.txt"))
        FileDelete, % folder "\working.txt"
    FileAppend, % "@echo off`r`ncd > ""%~dp0working.txt""`r`nexit /b 0`r`n", % batch
    Phase4RunAction("launchBatch",{filePath:batch})
    Assert(P4.error="","BAT/CMD dispatcher launches controlled batch with spaces and ampersand")
    Loop, 100 {
        if (FileExist(folder "\working.txt"))
            break
        Sleep, 20
    }
    FileRead, cwd, % folder "\working.txt"
    Assert(Trim(cwd,"`r`n`t ")=folder,"batch uses its own directory as working directory")
    Phase4RunAction("launchBatch",{filePath:folder "\missing.bat"})
    Assert(P4.error!="","missing batch produces visible action error")
    Phase4RunAction("launchBatch",{filePath:folder "\bad%PATH%.bat"})
    Assert(P4.error!="","batch rejects environment expansion in file path")
    global pToken := Gdip_Startup()
    global probeCanvas := Gdip_CreateBitmap(Width,Height), G := Gdip_GraphicsFromImage(probeCanvas)
    for _, dpi in [1,1.25,1.5,2] {
        text := "Управление музыкой"
        size := ModernLabelSize(G,text,"Segoe UI",18*dpi,dpi,1000*dpi,800*dpi,54,24)
        Assert(size.characters=StrLen(text),"full Cyrillic label fits at DPI " dpi)
        text := "Очень длинная подпись управления музыкой и окнами без обрезания"
        wrapped := ModernLabelSize(G,text,"Segoe UI",18*dpi,dpi,230*dpi,800*dpi,54,24)
        Assert(wrapped.characters=StrLen(text) && wrapped.h>54*dpi,"long label wraps fully at DPI " dpi)
    }
    menu := Settings.appProfiles[1].pieKeys[1].pieMenus[1]
    for _, index in [1,2,5] {
        menu := Settings.appProfiles[1].pieKeys[1].pieMenus[index]
        result := ModernDrawPie({},menu,500,400,300,90,menu.pieAngle)
        Assert(Width=1000 && Height=800,"image loading preserves canvas dimensions " index)
        Assert(result>0,"native themed menu renders selected card " index)
        Assert(ModernImages.Count()>0,"native renderer loads cached PNG icons " index)
        Gdip_SaveBitmapToFile(probeCanvas,A_ScriptDir "\phase65-native-" index ".png")
    }
    count := ModernImages.Count()
    ModernDrawPie({},menu,500,400,300,90,menu.pieAngle)
    Assert(ModernImages.Count()=count,"repeated frame reuses icon cache")
    Assert(!ModernBitmap("..\external.png"),"native icon lookup refuses traversal")
    menu.studioAppearance.radius := 0, menu.studioAppearance.height := 40
    Assert(ModernDrawPie({},menu,500,400,300,90,menu.pieAngle)>0,"square compact native cards render")
    cfg := menu.studioAppearance
    cfg.radius := 8, cfg.highlightAlpha := 0, cfg.lineEnabled := false
    cfg.line := cfg.accent, cfg.lineWidth := 2, cfg.lineGlow := false
    region := ModernDrawPie({},menu,500,400,300,90,menu.pieAngle)
    for _, card in ModernCards
        if (card.index=region)
            break
    ringRadius := menu.radius+menu.thickness
    connector := ModernConnector(500,400,ringRadius,card)
    Assert(IsObject(connector),"connector finds visible selected card")
    startDistance := Sqrt((connector.x1-500)**2+(connector.y1-400)**2)
    edge := Min(Abs(connector.x2-card.x),Abs(connector.x2-card.x-card.w),Abs(connector.y2-card.y),Abs(connector.y2-card.y-card.h))
    Assert(Abs(startDistance-ringRadius)<0.001 && edge<0.001,"connector endpoints touch ring and anchored card")
    x := Round((connector.x1+connector.x2)/2), y := Round((connector.y1+connector.y2)/2)
    Assert(Gdip_GetPixel(probeCanvas,x,y)=0 && Gdip_GetPixel(probeCanvas,0,0)=0,"disabled connector and empty directions remain transparent")
    base := Gdip_GetPixel(probeCanvas,Round(card.x+card.w-12),Round(card.y+card.h-8))
    cfg.lineEnabled := true
    ModernDrawPie({},menu,500,400,300,90,menu.pieAngle)
    Assert(Gdip_GetPixel(probeCanvas,x,y)!=0 && Gdip_GetPixel(probeCanvas,Round(card.x+card.w-12),Round(card.y+card.h-8))=base,"zero emphasis preserves card fill while connector renders independently")
    haloX := Round(card.x+card.w+4), haloY := Round(card.y+card.h/2)
    Assert(Gdip_GetPixel(probeCanvas,haloX,haloY)=0,"zero percent leaves the background outside the selected card transparent")
    cfg.highlightAlpha := 31
    ModernDrawPie({},menu,500,400,300,90,menu.pieAngle)
    Assert((Gdip_GetPixel(probeCanvas,haloX,haloY)>>24)>0,"12 percent produces a visible halo behind the selected card")
    cfg.highlightAlpha := 160, cfg.lineGlow := true, cfg.selectedFill := 0xff345b3e
    ModernDrawPie({},menu,500,400,300,90,menu.pieAngle)
    Assert(Gdip_GetPixel(probeCanvas,Round(card.x+card.w-12),Round(card.y+card.h-8))!=base,"positive emphasis changes the selected card")
    if (A_Args.Length()) {
        orbitSource := A_Args[1]
        previous := Settings
        FileRead, orbitSettings, %orbitSource%
        Settings := JSON.Load(orbitSettings)
        orbit := Settings.appProfiles[1].pieKeys[1].pieMenus[1]
        theta := 180/(orbit.functions.Length()-1)+orbit.pieAngle
        Assert(ModernDrawPie({},orbit,500,400,300,theta,orbit.pieAngle)=1,"shared Studio fixture renders the same first sector")
        csv := "Index,X,Y,Width,Height" Chr(10)
        for _, placement in ModernCards
            csv .= placement.index "," (placement.x-500) "," (placement.y-400) "," placement.w "," placement.h Chr(10)
        geometry := FileOpen(A_ScriptDir "\phase73-native-geometry.csv","w")
        geometry.Write(csv)
        geometry.Close()
        Gdip_SaveBitmapToFile(probeCanvas,A_ScriptDir "\phase73-orbit-native.png")
        Settings := previous
    }
    ModernClearImages()
    Assert(ModernImages.Count()=0,"native bitmap cache is released")
    Gdip_DeleteGraphics(G), Gdip_DisposeImage(probeCanvas), Gdip_Shutdown(pToken)
} catch e {
    FileAppend, % "ERROR " e.Message " at " e.Line "`n", %A_ScriptDir%\phase65-probe.txt
    ExitApp, 2
}
ExitApp, 0
Assert(condition,name){
    FileAppend, % (condition ? "PASS " : "FAIL ") name "`n", %A_ScriptDir%\phase65-probe.txt
    if (!condition)
        ExitApp,2
}
#Include %A_ScriptDir%\PieMenu.ahk
