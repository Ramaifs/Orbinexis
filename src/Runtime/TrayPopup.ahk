; The popup owns its window and input. Phase4 and C5 own the command states.
global TrayPopup := {window:0}
global TrayPopupBaseHeight := 435

TrayPopupInit() {
    if (A_IsCompiled)
        Menu, Tray, Icon, % A_ScriptFullPath, 1, 1
    Menu, Tray, Add, Автозагрузка, TrayPopupToggleStartup
    TrayPopupSyncStartup()
    Menu, Tray, Add, Современный вид трея, TrayPopupModern
    OnMessage(0x404,"TrayPopupNotify") ; AutoHotkey's notification-area callback.
    OnMessage(0x06,"TrayPopupActivate")
    OnMessage(0x100,"TrayPopupKey")
    OnMessage(0x200,"TrayPopupPointer")
    OnMessage(0x202,"TrayPopupPointer")
    OnMessage(0x20A,"TrayPopupWheel")
}

TrayPopupNotify(icon,event,message,window) {
    global TrayPopup, PieLaunchedState, P6Capturing
    event &= 0xffff
    if (window!=A_ScriptHwnd || (event!=0x205 && event!=0x7B))
        return
    if (PieLaunchedState || P6Capturing)
        return 0
    if (TrayPopup.window)
        return 0
    TrayPopupSyncStartup()
    if (TrayPopupOpen(icon,event=0x205))
        return 0
}

TrayPopupOpen(icon,mouseClick:=false) {
    global TrayPopup, P4
    MouseGetPos, x, y
    ; Query the shell's icon rectangle. Its cursor position is the fallback
    ; when Explorer owns a hidden overflow icon.
    VarSetCapacity(identifier, A_PtrSize=8 ? 40 : 28, 0)
    NumPut(VarSetCapacity(identifier), identifier, 0, "UInt")
    NumPut(A_ScriptHwnd, identifier, A_PtrSize, "Ptr")
    NumPut(icon, identifier, A_PtrSize*2, "UInt")
    VarSetCapacity(rect,16,0)
    found := DllCall("shell32\Shell_NotifyIconGetRect","Ptr",&identifier,"Ptr",&rect,"Int")=0
    ; Explorer can report the overflow button when its flyout has just closed.
    nearIcon := x>=NumGet(rect,0,"Int")-8 && x<=NumGet(rect,8,"Int")+8
        && y>=NumGet(rect,4,"Int")-8 && y<=NumGet(rect,12,"Int")+8
    if (found && (!mouseClick || nearIcon)) {
        x := (NumGet(rect,0,"Int")+NumGet(rect,8,"Int"))//2
        y := (NumGet(rect,4,"Int")+NumGet(rect,12,"Int"))//2
    }
    monitor := DllCall("MonitorFromPoint","Int64",(x&0xffffffff)|(y<<32),"UInt",2,"Ptr")
    VarSetCapacity(info,40,0), NumPut(40,info,0,"UInt")
    if (!DllCall("GetMonitorInfoW","Ptr",monitor,"Ptr",&info))
        return false
    DllCall("shcore\GetDpiForMonitor","Ptr",monitor,"Int",0,"UInt*",dpi,"UInt*",dpiY)
    scale := dpi ? dpi/96 : 1
    ; Keep the last application profile while the popup itself has focus.
    profile := P4.selected
    light := 0
    RegRead, light, HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize, AppsUseLightTheme
    Gui, OrbitTray: New, -Caption +AlwaysOnTop +ToolWindow +E0x80000 -DPIScale +Hwndpopup, Orbinexis Runtime
    if (!popup)
        return false
    TrayPopup := {window:popup, anchorX:x, anchorY:y, scale:scale, selected:0, profile:profile, light:light=1
        , workLeft:NumGet(info,20,"Int"),workTop:NumGet(info,24,"Int"),workRight:NumGet(info,28,"Int"),workBottom:NumGet(info,32,"Int")
        , profiles:false,first:1}
    TrayPopup.rows := TrayPopupRows()
    if (!TrayPopupDraw()) {
        TrayPopupClose()
        return false
    }
    x := TrayPopup.x, y := TrayPopup.y, w := TrayPopup.w, h := TrayPopup.h
    Gui, OrbitTray: Show, x%x% y%y% w%w% h%h%
    WinActivate, ahk_id %popup%
    if (DllCall("GetForegroundWindow","Ptr")!=popup) {
        TrayPopupClose()
        return false
    }
    SetTimer, TrayPopupUpdate, 55
    return true
}

TrayPopupClose() {
    global TrayPopup
    if (!TrayPopup.window)
        return
    TrayPopup := {window:0}
    SetTimer, TrayPopupUpdate, Off
    ToolTip
    Gui, OrbitTray: Destroy
}

TrayPopupModern() {
    TrayPopupOpen(0x404)
}

TrayPopupActivate(state,other,message,window) {
    global TrayPopup
    if (window=TrayPopup.window && (state&0xffff)=0)
        SetTimer, TrayPopupCheckFocus, -1
}

TrayPopupCheckFocus() {
    global TrayPopup
    if (TrayPopup.window && DllCall("GetForegroundWindow","Ptr")!=TrayPopup.window)
        TrayPopupClose()
}

TrayPopupUpdate() {
    global TrayPopup, P4, C5
    TrayPopupCheckFocus()
    if (!TrayPopup.window)
        return
    MouseGetPos, x, y
    outside := x<TrayPopup.x || y<TrayPopup.y || x>=TrayPopup.x+TrayPopup.w || y>=TrayPopup.y+TrayPopup.h
    if (outside && (GetKeyState("LButton","P") || GetKeyState("RButton","P"))) {
        TrayPopupClose()
        return
    }
    state := P4.trayPaused "|" C5.running "|" P4.manual "|" P4.error
    if (state!=TrayPopup.state) {
        TrayPopup.state := state
        TrayPopup.rows := TrayPopupRows()
        TrayPopupDraw()
    }
}

TrayPopupStartupState() {
    global Settings
    try RegRead, command, HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run, Orbinexis Studio
    catch
        command := ""
    bridge := Settings.global.studioBridge
    checked := command!=""
    available := FileExist(bridge.editorPath) && (checked || FileExist(bridge.projectFile))
    return {checked:checked, available:available}
}

TrayPopupSyncStartup() {
    state := TrayPopupStartupState()
    check := state.checked ? "Check" : "Uncheck"
    availability := state.available ? "Enable" : "Disable"
    Menu, Tray, % check, Автозагрузка
    Menu, Tray, % availability, Автозагрузка
}

TrayPopupToggleStartup() {
    global Settings
    state := TrayPopupStartupState()
    if (!state.available)
        return
    bridge := Settings.global.studioBridge
    command := """" bridge.editorPath """ --set-startup"
    command .= state.checked ? " off" : " on --project """ bridge.projectFile """"
    RunWait, % command,, Hide UseErrorLevel
    if (ErrorLevel="ERROR")
        TrayTip, Orbinexis, Не удалось открыть Studio для изменения автозагрузки., 4, 3
    TrayPopupSyncStartup()
}

TrayPopupRows() {
    global TrayPopup, TrayPopupBaseHeight, P4, C5, Settings
    connected := P4.trayActions.studioEnabled
    name := TrayPopup.profile ? Settings.appProfiles[TrayPopup.profile].name : "Нет активного профиля"
    rows := [{id:"studio",text:"Открыть Studio",enabled:connected,reason:"Studio не подключена к этому Runtime.",y:63,h:36}
        ,{id:"profiles",text:"Активный профиль",detail:name,tail:TrayPopup.profiles ? "⌄" : "›",enabled:true,y:101,h:50}]
    TrayPopup.profileCount := 0
    if (TrayPopup.profiles) {
        for index, profile in Settings.appProfiles {
            if (!profile.enable)
                continue
            TrayPopup.profileCount += 1
            rows.Push({id:"profile",index:index,slot:TrayPopup.profileCount,text:profile.name,enabled:true,h:34,tail:index=TrayPopup.profile ? "✓" : ""})
        }
    }
    baseOverhead := C5.running ? 480 : 442
    TrayPopup.visible := Min(6,Max(1,Floor(((TrayPopup.workBottom-TrayPopup.workTop)/TrayPopup.scale-baseOverhead)/34)))
    extra := Min(TrayPopup.visible,TrayPopup.profileCount)*34
    rows.Push({id:"auto",text:"Автовыбор профиля",tail:P4.manual ? "Выкл." : "Вкл.",index:P4.manual ? 0 : TrayPopup.profile,enabled:!!(P4.manual || TrayPopup.profile),reason:"Нет доступного профиля для автоматического выбора.",y:153+extra,h:36})
    rows.Push({id:"gestures",text:"Жесты мыши",tail:"›",enabled:connected,reason:"Studio не подключена к этому Runtime.",y:191+extra,h:36})
    TrayPopup.sep1Y := 231+extra
    curY := 236+extra
    rows.Push({id:P4.trayPaused ? "resume" : "pause",text:P4.trayPaused ? "Возобновить меню" : "Приостановить меню",enabled:true,y:curY,h:36})
    curY += 38
    if (C5.running) {
        rows.Push({id:"cancel",text:"Отменить цепочку действий",enabled:true,y:curY,h:36})
        curY += 38
    }
    rows.Push({id:"restart",text:"Перезапустить Runtime…",enabled:true,y:curY,h:36})
    curY += 38
    TrayPopup.sep2Y := curY+2
    curY += 7
    startup := TrayPopupStartupState()
    rows.Push({id:"startup",text:"Автозагрузка",tail:startup.checked ? "✓" : "",enabled:startup.available,reason:"Для изменения автозагрузки нужен доступ к Studio и сохранённому проекту.",y:curY,h:36})
    curY += 38
    rows.Push({id:"settings",text:"Настройки",enabled:connected,reason:"Studio не подключена к этому Runtime.",y:curY,h:36})
    curY += 38
    rows.Push({id:"exit",text:"Завершить Orbinexis",enabled:true,y:curY,h:36})
    TrayPopup.totalHeight := curY+44
    return rows
}

TrayPopupKey(key,flags,message,window) {
    global TrayPopup
    if (window!=TrayPopup.window)
        return
    if (key=32 && (GetKeyState("Ctrl") || GetKeyState("Alt") || GetKeyState("LWin") || GetKeyState("RWin"))) {
        if (GetKeyState("Ctrl") && !GetKeyState("Shift") && !GetKeyState("Alt")
            && !GetKeyState("LWin") && !GetKeyState("RWin") && Phase4ContextFunc("^space")) {
            runMenu := Func("Phase4RunHotkey").Bind("^space")
            SetTimer, % runMenu, -1
        }
        return 0
    }
    if (key=27)
        TrayPopupClose()
    else if (key=37 && TrayPopup.profiles)
        TrayPopupSubmenu(false)
    else if (key=38 || key=40 || key=9)
        TrayPopupMove(key=38 || (key=9 && GetKeyState("Shift")) ? -1 : 1)
    else if (key=13 || key=32 || (key=39 && TrayPopup.selected=2 && !TrayPopup.profiles))
        TrayPopupChoose(TrayPopup.selected)
    else
        return
    return 0
}

TrayPopupMove(step) {
    global TrayPopup
    index := TrayPopup.selected ? TrayPopup.selected : (step<0 ? 1 : 0)
    count := TrayPopup.rows.Length()
    Loop, % count {
        index := Mod(index-1+step+count,count)+1
        if (TrayPopup.rows[index].enabled) {
            TrayPopup.selected := index
            if (TrayPopup.rows[index].id="profile") {
                slot := TrayPopup.rows[index].slot
                TrayPopup.first := Max(1,Min(slot,Max(TrayPopup.first,slot-TrayPopup.visible+1)))
            }
            TrayPopupDraw()
            return
        }
    }
}

TrayPopupPointer(button,point,message,window) {
    global TrayPopup
    if (window!=TrayPopup.window)
        return
    x := (point&0xffff)/TrayPopup.drawScale, y := ((point>>16)&0xffff)/TrayPopup.drawScale
    index := 0, hint := ""
    for candidate, row in TrayPopup.rows {
        top := TrayPopupRowTop(candidate,row)
        if (top>=0 && x>=9 && x<301 && y>=top && y<top+row.h) {
            index := row.enabled ? candidate : 0
            hint := row.enabled ? "" : row.reason
            break
        }
    }
    if (hint!=TrayPopup.hint) {
        TrayPopup.hint := hint
        ToolTip, %hint%
    }
    if (message=0x202)
        TrayPopupChoose(index)
    else if (index!=TrayPopup.selected) {
        TrayPopup.selected := index
        TrayPopupDraw()
    }
}

TrayPopupWheel(flags,point,message,window) {
    global TrayPopup
    if (window=TrayPopup.window && TrayPopup.profiles && TrayPopup.profileCount>TrayPopup.visible) {
        step := (flags&0x80000000) ? 1 : -1
        last := Max(1, TrayPopup.profileCount-TrayPopup.visible+1)
        TrayPopup.first := Max(1,Min(last,TrayPopup.first+step))
        TrayPopup.selected := 0
        TrayPopupDraw()
        return 0
    }
}

TrayPopupRowTop(index,row) {
    global TrayPopup
    if (row.id!="profile")
        return row.y
    if (row.slot<TrayPopup.first || row.slot>=TrayPopup.first+TrayPopup.visible)
        return -1
    return 153+(row.slot-TrayPopup.first)*34
}

TrayPopupSubmenu(open) {
    global TrayPopup
    TrayPopup.profiles := open
    TrayPopup.first := 1
    TrayPopup.selected := 2
    TrayPopup.rows := TrayPopupRows()
    TrayPopupDraw()
}

TrayPopupChoose(index) {
    global TrayPopup
    row := TrayPopup.rows[index]
    if (!row.enabled)
        return
    if (row.id="profiles") {
        TrayPopupSubmenu(!TrayPopup.profiles)
        return
    }
    TrayPopupClose()
    switch row.id {
    case "studio": Phase5OpenStudio()
    case "gestures": Phase5OpenStudio(0,0,0,0,false,true)
    case "settings": Phase5OpenStudio(0,0,0,0,true)
    case "startup": TrayPopupToggleStartup()
    case "profile": Phase4Manual(row.index)
    case "auto": Phase4Manual(row.index)
    case "pause", "resume": Phase4TrayTogglePause()
    case "cancel": C5CancelMessage()
    case "restart":
        MsgBox, 0x40124, Перезапустить Runtime?, Загрузить последнюю сохранённую версию проекта в Runtime?`n`nОткрытый черновик в Studio останется нетронутым.
        IfMsgBox, Yes
            Phase4RestartRuntime()
    case "exit": ExitApp
    }
}

TrayPopupDraw() {
    global TrayPopup, TrayPopupBaseHeight, P4
    t := TrayPopup
    s := t.scale
    extra := Min(t.visible,t.profileCount)*34
    height := t.totalHeight ? t.totalHeight : (TrayPopupBaseHeight+extra)
    ; Fit the main panel too, including low-resolution displays with high DPI.
    s := Min(s, (t.workRight-t.workLeft-4)/310, (t.workBottom-t.workTop-4)/height)
    w := Round(310*s), h := Round(height*s), gap := Round(5*s)
    x := t.anchorX-w//2, y := t.anchorY-h-gap
    if (t.anchorX<t.workLeft)
        x := t.workLeft+gap, y := t.anchorY-h//2
    else if (t.anchorX>=t.workRight)
        x := t.workRight-w-gap, y := t.anchorY-h//2
    else if (t.anchorY<t.workTop)
        y := t.workTop+gap
    x := Max(t.workLeft, Min(x,t.workRight-w)), y := Max(t.workTop, Min(y,t.workBottom-h))
    bitmap := CreateDIBSection(w,h), dc := CreateCompatibleDC()
    if (!bitmap || !dc) {
        if (bitmap)
            DeleteObject(bitmap)
        if (dc)
            DeleteDC(dc)
        return false
    }
    previous := SelectObject(dc,bitmap), graphics := Gdip_GraphicsFromHDC(dc)
    try {
        if (!graphics)
            return false
        Gdip_GraphicsClear(graphics)
        Gdip_ScaleWorldTransform(graphics,s,s)
        Gdip_SetSmoothingMode(graphics,4)
        text := t.light ? "ff20262c" : "ffedf0f4", muted := t.light ? "ff576473" : "ff9aa0b4"
        border := t.light ? 0xffcbd2d9 : 0xff373b49
        TrayPopupFill(graphics,t.light ? 0xffffffff : 0xff1d212b,0.5,0.5,309, height-1,12)
        pen := Gdip_CreatePen(border,1)
        Gdip_DrawRoundedRectangle(graphics,pen,0.5,0.5,309,height-1,12)
        Gdip_DrawLine(graphics,pen,10,57,300,57)
        Gdip_DrawLine(graphics,pen,10,t.sep1Y ? t.sep1Y : 194+extra,300,t.sep1Y ? t.sep1Y : 194+extra)
        if (t.sep2Y)
            Gdip_DrawLine(graphics,pen,10,t.sep2Y,300,t.sep2Y)
        Gdip_DeletePen(pen)
        TrayPopupIcon(graphics,"brand",18,16,TrayPopupIconColor("brand",true,t.light))
        TrayPopupText(graphics,"Orbinexis",58,9,221,24,16,text," Bold")
        status := P4.error!="" ? "Ошибка Runtime" : P4.trayPaused ? "Runtime приостановлен" : "Runtime активен"
        TrayPopupText(graphics,status,58,33,226,18,12,muted)
        dot := Gdip_BrushCreateSolid(P4.error!="" ? 0xffff8891 : P4.trayPaused ? 0xffffd18c : 0xff73e0be)
        Gdip_FillEllipse(graphics,dot,285,22,8,8), Gdip_DeleteBrush(dot)
        for index, row in t.rows {
            top := TrayPopupRowTop(index,row)
            if (top<0)
                continue
            color := !row.enabled ? (t.light ? "ff707a85" : "ff7a8190") : row.id="exit" ? (t.light ? "ffc7383f" : "ffff989b") : text
            if (row.id="studio" && row.enabled) {
                TrayPopupFill(graphics,index=t.selected ? 0xff5859d5 : 0xff4748c3,9,top,292,row.h,7)
                color := "ffffffff"
            }
            if (index=t.selected) {
                if (row.id!="studio")
                    TrayPopupFill(graphics,t.light ? 0xffe6e6f9 : 0xff2b2840,9,top,292,row.h,7)
                focus := Gdip_CreatePen(row.id="studio" ? 0xffc4c4ff : 0xff7463a8,1.3)
                Gdip_DrawRoundedRectangle(graphics,focus,9.5,top+0.5,291,row.h-1,7)
                Gdip_DeletePen(focus)
            }
            iconColor := TrayPopupIconColor(row.id,row.enabled,t.light)
            TrayPopupIcon(graphics,row.id,18,top+(row.h-18)//2,iconColor)
            TrayPopupText(graphics,row.text,45,top, row.tail!="" ? 205 : 247, row.detail!="" ? 27 : row.h,14,color,row.id="studio" ? " Bold" : "")
            if (row.detail!="")
                TrayPopupText(graphics,row.detail,45,top+24,237,19,12,muted)
            if (row.tail!="")
                TrayPopupText(graphics,row.tail,250,top,40,row.h,12,muted," Right")
        }
        if (!UpdateLayeredWindow(t.window,dc,x,y,w,h))
            return false
        t.drawScale := s, t.x := x, t.y := y, t.w := w, t.h := h
        return true
    } finally {
        if (graphics)
            Gdip_DeleteGraphics(graphics)
        SelectObject(dc,previous), DeleteObject(bitmap), DeleteDC(dc)
    }
}

TrayPopupText(graphics,text,x,y,w,h,size,color,style:="") {
    Gdip_TextToGraphics(graphics,text,"x" x " y" y " w" w " h" h " s" size " c" color " R4 NoWrap vCenter" style,"Segoe UI Variable Text")
}

TrayPopupFill(graphics,color,x,y,w,h,radius) {
    brush := Gdip_BrushCreateSolid(color)
    Gdip_FillRoundedRectangle(graphics,brush,x,y,w,h,radius)
    Gdip_DeleteBrush(brush)
}

TrayPopupIconColor(id,enabled,light) {
    if (!enabled)
        return light ? 0xff707a85 : 0xff7a8190
    if (id="studio")
        return 0xffffffff
    if (light) {
        switch id {
        case "brand": return 0xff4748c3
        case "profiles": return 0xff6c47d4
        case "auto", "gestures": return 0xff1a73c7
        case "pause", "resume": return 0xffb4690e
        case "restart": return 0xff5a46cf
        case "startup": return 0xff17876a
        case "settings": return 0xff5c4ac2
        case "exit", "cancel": return 0xffc7383f
        default: return 0xff20262c
        }
    }
    switch id {
    case "brand": return 0xffc4b8ff
    case "profiles": return 0xffc6acff
    case "auto", "gestures": return 0xff8dcaff
    case "pause", "resume": return 0xffffd18c
    case "restart": return 0xffa694ff
    case "startup": return 0xff7ce2c4
    case "settings": return 0xffc4b8ff
    case "exit", "cancel": return 0xffff989b
    default: return 0xffedf0f4
    }
}

TrayPopupIcon(graphics,id,x,y,color) {
    if (id="profile" || id="back")
        return
    ; Two-tone ("Два тона") icons in a 24-unit view box: ~24% alpha volume fill + 1.75px rounded stroke.
    paths := {studio:["3,4|21,4|21,20|3,20|3,4","3,9|21,9","9,9|9,20","13,13|18,13","13,16|17,16"]
        ,auto:["4,7|19,7","15,3|19,7|15,11","20,17|5,17","9,13|5,17|9,21"]
        ,gestures:["12,7|12,11"]
        ,pause:["9,5|9,19","15,5|15,19"],resume:["8,5|20,12|8,19|8,5"]
        ,cancel:["9,9|15,15","15,9|9,15"],restart:["20,3|20,8|15,8"]
        ,startup:["12,3|12,13","8,7|12,3|16,7","5,13|5,20|19,20|19,13"]
        ,settings:["4,6|20,6","4,12|20,12","4,18|20,18","8,4|8,8","15,10|15,14","10,16|10,20"]
        ,exit:["11,4|4,4|4,20|11,20","9,12|21,12","17,8|21,12|17,16"]
        ,brand:["14,10|22,2"]}
    DllCall("gdiplus\GdipSaveGraphics","Ptr",graphics,"UInt*",saved)
    Gdip_TranslateWorldTransform(graphics,x,y)
    ratio := id="brand" ? 1.25 : 0.75
    Gdip_ScaleWorldTransform(graphics,ratio,ratio)
    ; Soft duotone fill (~24% alpha) under the crisp stroke
    fillBrush := Gdip_BrushCreateSolid((color & 0x00ffffff) | 0x3d000000)
    switch id {
    case "studio":
        Gdip_FillRoundedRectangle(graphics,fillBrush,3,4,18,16,2)
    case "brand":
        Gdip_FillEllipse(graphics,fillBrush,3,3,18,18)
        Gdip_FillEllipse(graphics,fillBrush,8.5,8.5,7,7)
    case "profiles":
        Gdip_FillEllipse(graphics,fillBrush,8,3,8,8)
        Gdip_FillPie(graphics,fillBrush,3,13,18,14,185,170)
    case "auto":
        Gdip_FillRoundedRectangle(graphics,fillBrush,4,6,16,12,5)
    case "gestures":
        Gdip_FillRoundedRectangle(graphics,fillBrush,6,3,12,18,6)
    case "pause":
        Gdip_FillRoundedRectangle(graphics,fillBrush,7,5,4,14,1.5)
        Gdip_FillRoundedRectangle(graphics,fillBrush,13,5,4,14,1.5)
    case "resume":
        Gdip_FillPolygon(graphics,fillBrush,"8,5|20,12|8,19")
    case "cancel":
        Gdip_FillEllipse(graphics,fillBrush,3,3,18,18)
    case "restart":
        Gdip_FillEllipse(graphics,fillBrush,5,5,14,14)
    case "startup":
        Gdip_FillRoundedRectangle(graphics,fillBrush,5,13,14,7,2)
    case "settings":
        Gdip_FillEllipse(graphics,fillBrush,6,4,4,4)
        Gdip_FillEllipse(graphics,fillBrush,13,10,4,4)
        Gdip_FillEllipse(graphics,fillBrush,8,16,4,4)
    case "exit":
        Gdip_FillRoundedRectangle(graphics,fillBrush,4,4,7,16,1.5)
    }
    Gdip_DeleteBrush(fillBrush)
    pen := Gdip_CreatePen(color,1.75)
    DllCall("gdiplus\GdipSetPenStartCap","Ptr",pen,"Int",2)
    DllCall("gdiplus\GdipSetPenEndCap","Ptr",pen,"Int",2)
    DllCall("gdiplus\GdipSetPenLineJoin","Ptr",pen,"Int",2)
    if (id="cancel")
        Gdip_DrawEllipse(graphics,pen,3,3,18,18)
    if (id="gestures")
        Gdip_DrawRoundedRectangle(graphics,pen,6,3,12,18,6)
    if (id="profiles") {
        Gdip_DrawEllipse(graphics,pen,8,3,8,8)
        Gdip_DrawArc(graphics,pen,3,13,18,11,190,160)
    }
    if (id="restart")
        Gdip_DrawArc(graphics,pen,4,4,16,16,30,300)
    if (id="brand") {
        Gdip_DrawArc(graphics,pen,2,2,20,20,0,285)
        Gdip_DrawEllipse(graphics,pen,9,9,6,6)
    }
    for _, points in paths[id]
        Gdip_DrawLines(graphics,pen,points)
    Gdip_DeletePen(pen)
    DllCall("gdiplus\GdipRestoreGraphics","Ptr",graphics,"UInt",saved)
}
