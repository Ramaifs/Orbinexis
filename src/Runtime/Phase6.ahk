; Optional features: work only at menu opening or during an explicitly held gesture.
P6Clone(value) {
    if (!IsObject(value))
        return value
    result := value.Clone()
    for key, child in value
        result[key] := P6Clone(child)
    return result
}
P6Observe(region,distance,angle,scale) {
    global P4
    button := GetKeyState("LButton","P")
    if (P4.phase6Selection.region=region && P4.phase6Selection.button=button)
        return
    P4.phase6Selection := {region:region,distance:distance,angle:angle,scale:scale,button:button}
    P6Diagnostics()
}
P6Selected(menu,region,distance,scale) {
    if (region=0 && distance>menu.radius*scale && menu.studioRings.enabled)
        return {function:"none",params:{},label:""}
    sector := menu.functions[region+1]
    if ((sector.HasKey("enabled") && !sector.enabled) || (sector.HasKey("visible") && !sector.visible))
        return {function:"none",params:{},label:sector.label}
    return sector
}
P6MenuDestination(current,selected,parents,centerBack) {
    if (centerBack || (selected.params.isBack && parents.Length())) {
        return parents.Pop()
    }
    destination := selected.params.pieMenuNumber+1
    if (destination != current && !selected.params.isBack)
        parents.Push(current)
    return destination
}
global P6CenterBack := {armed:false,pending:0,radius:0}

P6CenterButton(isDown) {
    global P6CenterBack, SubPieLocX, SubPieLocY, Mon
    if (!P6CenterBack.radius)
        return
    MouseGetPos, x, y
    dx := x-SubPieLocX, dy := y-SubPieLocY
    radius := P6CenterBack.radius*Mon.pieDPIScale
    inside := dx*dx+dy*dy <= radius*radius
    if (isDown) {
        P6CenterBack.armed := inside
    } else {
        if (P6CenterBack.armed && inside)
            P6CenterBack.pending++
        P6CenterBack.armed := false
    }
}

P6TakeCenterBack() {
    global P6CenterBack
    if (!P6CenterBack.pending)
        return false
    P6CenterBack.pending--
    return true
}

P6ObserveMenu(menuNumber,menu,centerBack:=false) {
    global P4, P6CenterBack
    if (!centerBack || !menu.studioCenterBack)
        P6CenterBack := {armed:false,pending:0,radius:0}
    P6CenterBack.radius := menu.studioCenterBack ? menu.radius : 0
    P4.phase6MenuIndex := menuNumber-1
    P6Diagnostics()
}
P6Ring(sector) {
    return sector.studioRing ? sector.studioRing : 0
}
P6Context(needClipboard:=false) {
    global P4
    P4.window := DllCall("GetForegroundWindow","Ptr")
    target := "ahk_id " P4.window
    WinGet, exe, ProcessName, % target
    WinGetClass, class, % target
    WinGetTitle, title, % target
    text := needClipboard && DllCall("IsClipboardFormatAvailable","UInt",13) ? Clipboard : ""
    return {exe:exe,class:class,title:title,clipboardText:text!="",clipboard:text}
}
P6Matches(condition,context) {
    if (IsFunc("C5Condition"))
        return Func("C5Condition").Call(condition,context)
    kind := condition.kind, value := condition.value
    if (kind = "exe")
        return context.exe = value
    if (kind = "class")
        return context.class = value
    if (kind = "title")
        return InStr(context.title,value,false) > 0
    if (kind = "clipboardText")
        return context.clipboardText
    if (kind = "appRunning") {
        Process, Exist, % value
        return ErrorLevel != 0
    }
    if (kind = "fileExists")
        return FileExist(value) != ""
    return false
}
P6Resolve(sector,context) {
    if (sector.studioDynamic.enabled)
        for _, variant in sector.studioDynamic.variants
            if (P6Matches(variant.when,context)) {
                result := P6Clone(variant.sector)
                result.studioRing := P6Ring(sector)
                result.studioSectorId := sector.studioSectorId
                if (result.HasKey("visible") && !result.visible)
                    result.function := "none", result.params := {}
                return result
            }
    result := P6Clone(sector)
    result.studioRing := P6Ring(sector)
    if (result.HasKey("visible") && !result.visible)
        result.function := "none", result.params := {}
    return result
}
P6Snapshot(profile) {
    global P4
    needClipboard := false
    for _, key in profile.pieKeys
        for _, menu in key.pieMenus
            for _, sector in menu.functions
                if (sector.studioDynamic.enabled)
                    for _, variant in sector.studioDynamic.variants
                        if (variant.when.kind="clipboardText" || IsFunc("C5UsesClipboard") && Func("C5UsesClipboard").Call(variant.when))
                            needClipboard := true
    result := P6Clone(profile), context := P6Context(needClipboard)
    for _, key in result.pieKeys
        for _, menu in key.pieMenus
            for index, sector in menu.functions
                menu.functions[index] := P6Resolve(sector,context)
    P4.phase6Snapshot := []
    for _, key in result.pieKeys
        for _, menu in key.pieMenus
            for _, sector in menu.functions
                if (P4.phase6Snapshot.Length()<128)
                    P4.phase6Snapshot.Push({label:sector.label,action:sector.function,ring:sector.studioRing ? sector.studioRing : 0,visible:!sector.HasKey("visible") || sector.visible})
    P4.phase6Openings += 1
    P6Diagnostics()
    return result
}
P6Region(menu,dist,theta,offset,scale:=1) {
    if (!menu.studioRings.enabled)
        return ModernRegion(menu.functions.Length()-1,menu.radius*scale,dist,theta,offset,false)
    if (dist <= menu.radius*scale)
        return 0
    ring := 0, indices := []
    for index, radius in menu.studioRings.radii {
        if (index = 1)
            continue
        boundary := (menu.studioRings.radii[index-1]+radius)*scale/2
        if (menu.studioRings.transition = "gap" && Abs(dist-boundary) < 10*scale)
            return 0
        if (dist >= boundary)
            ring := index-1
    }
    for index, sector in menu.functions
        if (index > 1 && P6Ring(sector) = ring)
            indices.Push(index-1)
    if (!indices.Length())
        return 0
    return indices[Floor(cycleRange(theta-offset)/(360/indices.Length()))+1]
}
P6GestureContext() {
    global P4, Settings, PieLaunchedState, P6Capturing
    if (P4.trayPaused || P4.capturePaused || PieLaunchedState || P6Capturing)
        return false
    if (IsFunc("Phase4CheckRules"))
        Func("Phase4CheckRules").Call()
    if (!P4.selected)
        return false
    profile := Settings.appProfiles[P4.selected]
    if (profile.pieEnableKey.useEnableKey && !P4.enabled[P4.selected])
        return false
    for _, key in profile.pieKeys
        if (key.enable && key.studioGestures.enabled && key.studioGestures.hotkey = A_ThisHotkey)
            return true
    return false
}
P6RegisterGestures() {
    global P4, Settings
    registered := {}, condition := Func("P6GestureContext")
    Hotkey, If, % condition
    for _, profile in Settings.appProfiles
        if (profile.enable)
            for _, key in profile.pieKeys {
                gesture := key.studioGestures
                if (!key.enable || !gesture.enabled || registered.HasKey(gesture.hotkey))
                    continue
                Hotkey, % gesture.hotkey, P6GestureStart, UseErrorLevel
                if (ErrorLevel)
                    P4.error := "Cannot register gesture: " gesture.hotkey
                else
                    registered[gesture.hotkey] := true
            }
    Hotkey, If
}
P6Direction(dx,dy,tolerance) {
    angle := cycleRange(DllCall("msvcrt\atan2","Double",dx,"Double",-dy,"Cdecl Double")*57.2957795131)
    direction := Mod(Round(angle/45),8)
    delta := Abs(Mod(angle-direction*45+540,360)-180)
    return delta <= tolerance && delta < 22.49999 ? ["U","UR","R","DR","D","DL","L","UL"][direction+1] : ""
}
P6Recognize(points,step,tolerance) {
    if (points.Length()<2 || points.Length()>4096)
        return ""
    anchor := points[1], path := "", last := "", count := 0
    for index, point in points {
        if (index=1)
            continue
        dx := point.x-anchor.x, dy := point.y-anchor.y
        if (dx*dx+dy*dy < step*step)
            continue
        token := P6Direction(dx,dy,tolerance)
        if (token="")
            return ""
        if (token!=last) {
            path .= (path="" ? "" : ",") token, last := token, count += 1
            if (count>32)
                return ""
        }
        anchor := point
    }
    return path
}
P6GestureStart() {
    global P4, Settings, P6Capturing, P6Cancelled, PieLaunchedState, PieOpenLocX, PieOpenLocY, Mon
    if (!P6GestureContext())
        return
    source := Settings.appProfiles[P4.selected], profile := P6Snapshot(source)
    for _, key in profile.pieKeys
        if (key.enable && key.studioGestures.enabled && key.studioGestures.hotkey=A_ThisHotkey)
            break
    gesture := key.studioGestures
    base := RegExReplace(gesture.hotkey,"[!^+#]")
    P6Capturing := true, P6Cancelled := false, capture := {points:[],started:A_TickCount,window:P4.window,cancelled:false,active:true}
    P4.gestureState := "capturing", P4.gesturePath := ""
    P6Diagnostics()
    CoordMode, Mouse, Screen
    MouseGetPos, PieOpenLocX, PieOpenLocY
    getActiveMonitorDPI()
    Loop {
        MouseGetPos, x,y
        if (!P6CaptureSample(capture,x,y,P6Held(gesture.hotkey,base),P6Cancelled || GetKeyState("Esc","P"),WinActive("A"),A_TickCount))
            break
        Sleep, 10
    }
    P6Capturing := false
    result := P6GestureResult(key,capture,Mon.pieDPIScale)
    P4.gestureState := result.state, P4.gesturePath := result.path
    P6Diagnostics()
    if (IsObject(result.sector)) {
        runPieFunction(result.sector)
        P6Diagnostics()
    }
}
P6CaptureSample(state,x,y,held,cancelled,window,now) {
    state.points.Push({x:x,y:y})
    if (cancelled || window!=state.window || now-state.started>10000 || state.points.Length()>=4096)
        state.cancelled := true, state.active := false
    else if (!held)
        state.active := false
    return state.active
}
P6GestureResult(key,capture,scale:=1) {
    gesture := key.studioGestures
    path := capture.cancelled ? "" : P6Recognize(capture.points,gesture.minDistance*scale,gesture.tolerance)
    result := {state:capture.cancelled ? "cancelled" : (path="" ? "unrecognized" : "unmatched"),path:path}
    for _, item in gesture.items
        if (path!="" && item.directions=path)
            for _, menu in key.pieMenus
                for _, sector in menu.functions
                    if (sector.studioSectorId=item.targetId && sector.function!="submenu" && (!sector.HasKey("enabled") || sector.enabled) && (!sector.HasKey("visible") || sector.visible)) {
                        result.state := "executed", result.sector := sector
                        return result
                    }
    return result
}
P6Held(hotkey,base) {
    if (!GetKeyState(base,"P"))
        return false
    for symbol, modifier in {"^":"Ctrl","!":"Alt","+":"Shift","#":"LWin"}
        if (InStr(hotkey,symbol) && !GetKeyState(modifier,"P") && !(symbol="#" && GetKeyState("RWin","P")))
            return false
    return true
}

P6Diagnostics() {
    if (IsFunc("Phase4WriteDiagnostics"))
        Func("Phase4WriteDiagnostics").Call()
}
