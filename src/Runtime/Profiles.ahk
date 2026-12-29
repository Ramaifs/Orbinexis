; Cached, event-driven foreground selection. No polling timer.
global P4 := {selected:0, manual:0, window:0, events:0, pending:false, error:"", registered:{}, enabled:{}, callbacks:[], candidates:[],editorPid:0,attachedEditorPid:0,editorLaunches:0,capturePaused:false,phase6Openings:0}

Phase4LoadMenus() {
    global
    predicate := Func("Phase4ContextFunc")
    Hotkey, If, % predicate
    for index, profile in Settings.appProfiles {
        profile.pieEnableKey.enableState := false
        for _, key in profile.pieKeys {
            if (!key.enable || !profile.enable || P4.registered.HasKey(key.hotkey))
                continue
            trigger := key.hotkey = "^space" ? "$" key.hotkey : key.hotkey
            Hotkey, % trigger, pieLabel, UseErrorLevel
            if (ErrorLevel)
                P4.error := "Cannot register hotkey: " key.hotkey " (" ErrorLevel ")"
            else
                P4.registered[key.hotkey] := true
        }
    }
    ; Enable keys use separate conditions so a disabled menu can still be enabled.
    for index, profile in Settings.appProfiles {
        if (!profile.enable || !profile.pieEnableKey.useEnableKey)
            continue
        condition := Func("Phase4EnableContext").Bind(index)
        P4.callbacks.Push(condition)
        Hotkey, If, % condition
        down := Func("Phase4EnableDown").Bind(index)
        up := Func("Phase4EnableUp").Bind(index)
        P4.callbacks.Push(down), P4.callbacks.Push(up)
        key := profile.pieEnableKey.enableKey
        Hotkey, % key, % down, UseErrorLevel
        if (ErrorLevel)
            P4.error := "Cannot register enable key: " key
        if (!profile.pieEnableKey.toggle) {
            key .= " up"
            Hotkey, % key, % up, UseErrorLevel
        }
    }
    ; Direct profile trigger hotkeys work over any window.
    globalTriggerPredicate := Func("Phase4ProfileTriggerContext")
    P4.callbacks.Push(globalTriggerPredicate)
    Hotkey, If, % globalTriggerPredicate
    for index, profile in Settings.appProfiles {
        if (!profile.enable || !IsObject(profile.studioProfile) || profile.studioProfile.profileTriggerKey = "")
            continue
        tKey := profile.studioProfile.profileTriggerKey
        trigger := tKey = "^space" ? "$" tKey : tKey
        cb := Func("Phase4RunProfileTrigger").Bind(index)
        P4.callbacks.Push(cb)
        Hotkey, % trigger, % cb, UseErrorLevel
        if (ErrorLevel)
            P4.error := "Cannot register profile trigger key: " tKey
    }
    Hotkey, If
    OnMessage(0x8001,"Phase4Manual")
    OnMessage(0x8002,"Phase4RefreshMessage")
    OnMessage(0x8003,"Phase5OpenStudio")
    OnMessage(0x8004,"Phase5Recording")
    OnMessage(0x8005,"Phase5EditorAttached")
    OnMessage(0x8008,"Phase4SetHotkeysPaused")
    OnMessage(0x8009,"Phase5OpenStudio")
    OnMessage(0x800A,"Phase5LaunchTranslator")
    if (Settings.global.studioBridge.editorPath != "") {
        Menu, Tray, Add, Открыть AutoHotPie Studio, Phase5OpenStudio
        Menu, Tray, Default, Открыть AutoHotPie Studio
        P4.editorPid := Settings.global.studioBridge.editorPid
    }
    P4.callback := RegisterCallback("Phase4Foreground","",7)
    ; EVENT_SYSTEM_FOREGROUND, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS.
    P4.hook := DllCall("SetWinEventHook","UInt",3,"UInt",3,"Ptr",0,"Ptr",P4.callback,"UInt",0,"UInt",0,"UInt",2,"Ptr")
    for _, profile in Settings.appProfiles
        if (IsObject(profile.studioProfile.when))
            P4.rules := true
    if (P4.rules)
        P4.titleHook := DllCall("SetWinEventHook","UInt",0x800C,"UInt",0x800C,"Ptr",0,"Ptr",P4.callback,"UInt",0,"UInt",0,"UInt",2,"Ptr")
    OnExit("Phase4Cleanup")
    if (!P4.hook)
        P4.error := "SetWinEventHook failed; foreground tracking unavailable."
    Menu, Tray, DeleteAll
    Menu, Tray, Add, Открыть AutoHotPie Studio, Phase5OpenStudio
    Menu, Tray, Default, Открыть AutoHotPie Studio
    for index, profile in Settings.appProfiles {
        if (!profile.enable)
            continue
        handler := Func("Phase4Manual").Bind(index)
        P4.callbacks.Push(handler)
        title := "Профиль " index ": " StrReplace(profile.name,"&","&&")
        Menu, Tray, Add, % title, % handler
    }
    Menu, Tray, Add, Выбирать профиль автоматически, Phase4AutoTray
    P4.pauseCaption := "Приостановить горячие клавиши"
    Menu, Tray, Add, % P4.pauseCaption, Phase4TrayTogglePause
    P6RegisterGestures()
    C5Init()
    TrayPopupInit()
    Menu, Tray, Add, Перезапустить меню, Phase4RestartRuntime
    Menu, Tray, Add, Завершить меню, QuitPieMenus
    P4.trayReady := true
    Phase4SyncTray()
    Phase4Refresh()
}
Phase4SyncTray() {
    global P4, C5, Settings
    if (!P4.trayReady)
        return
    caption := P4.trayPaused ? "Возобновить горячие клавиши" : "Приостановить горячие клавиши"
    if (P4.pauseCaption != caption) {
        Menu, Tray, Rename, % P4.pauseCaption, % caption
        P4.pauseCaption := caption
    }
    if (P4.manual)
        Menu, Tray, Uncheck, Выбирать профиль автоматически
    else
        Menu, Tray, Check, Выбирать профиль автоматически
    if (C5.running)
        Menu, Tray, Enable, Отменить цепочку действий
    else
        Menu, Tray, Disable, Отменить цепочку действий
    bridge := Settings.global.studioBridge
    if (bridge.editorPath="" || bridge.projectFile="")
        Menu, Tray, Disable, Открыть AutoHotPie Studio
    status := P4.error!="" ? "Ошибка Runtime" : P4.trayPaused ? "Горячие клавиши приостановлены" : "Runtime активен"
    Menu, Tray, Tip, % "Orbinexis · " status
    P4.tray := Phase4TrayNames()
    P4.trayActions := {cancelEnabled:!(Phase4TrayItemFlags("Отменить цепочку действий")&3)
        , autoProfileChecked:!!(Phase4TrayItemFlags("Выбирать профиль автоматически")&8)
        , studioEnabled:!(Phase4TrayItemFlags("Открыть AutoHotPie Studio")&3)}
}
Phase4TrayItemFlags(caption) {
    global P4
    for index, name in P4.tray
        if (name=caption)
            return DllCall("GetMenuState","Ptr",MenuGetHandle("Tray"),"UInt",index-1,"UInt",0x400,"UInt")
    return 0xFFFFFFFF
}
Phase4TrayTogglePause() {
    global P4
    Phase4SetHotkeysPaused(!P4.trayPaused)
}
Phase4RestartRuntime() {
    global Settings
    bridge := Settings.global.studioBridge
    if (bridge.editorPath="" && bridge.projectFile="") {
        Reload
        return
    }
    if (!FileExist(bridge.editorPath) || !FileExist(bridge.projectFile)) {
        TrayTip, Orbinexis, Не найден файл Studio или сохранённый проект., 4, 3
        return
    }
    pid := DllCall("GetCurrentProcessId","UInt")
    command := """" bridge.editorPath """ --restart-runtime --project """ bridge.projectFile """ --runtime-pid " pid " --runtime-dir """ A_ScriptDir """"
    Run, % command,, UseErrorLevel
    if (ErrorLevel)
        TrayTip, Orbinexis, Не удалось запустить Studio для перезапуска Runtime., 4, 3
}
Phase4SetHotkeysPaused(paused,lParam:=0,msg:=0,window:=0) {
    global P4, Settings, PieLaunchedState, P6Capturing
    paused := !!paused
    if (paused && (PieLaunchedState || P6Capturing))
        return 0
    if (paused = !!P4.trayPaused)
        return 1
    P4.trayPaused := paused
    if (paused)
        for index, profile in Settings.appProfiles
            if (profile.pieEnableKey.useEnableKey && !profile.pieEnableKey.toggle) {
                P4.enabled[index] := false
                profile.pieEnableKey.enableState := false
            }
    Phase4SyncTray()
    Phase4WriteDiagnostics()
    return 1
}
Phase4TrayNames() {
    menu := MenuGetHandle("Tray"), names := []
    count := DllCall("GetMenuItemCount","Ptr",menu,"Int")
    Loop, % count {
        VarSetCapacity(caption,1024,0)
        if (DllCall("GetMenuStringW","Ptr",menu,"UInt",A_Index-1,"Ptr",&caption,"Int",512,"UInt",0x400,"Int")>0)
            names.Push(StrGet(&caption,"UTF-16"))
    }
    return names
}
Phase4AutoTray() {
    Phase4Manual(0)
}
Phase4ProfileTriggerContext() {
    global P4, P6Capturing
    return !P4.trayPaused && !P4.capturePaused && !P6Capturing
}
Phase4RunProfileTrigger(index) {
    global
    if (index < 1 || index > Settings.appProfiles.Length())
        return
    profile := Settings.appProfiles[index]
    if (!profile.enable || !IsObject(profile.studioProfile))
        return
    tKey := profile.studioProfile.profileTriggerKey
    tMode := profile.studioProfile.profileTriggerMode != "" ? profile.studioProfile.profileTriggerMode : "oneshot"
    if (TrayPopup.window)
        TrayPopupClose()
    menuIdx := 0
    for kIdx, pieKey in profile.pieKeys {
        if (pieKey.enable) {
            menuIdx := kIdx
            break
        }
    }
    if (tMode = "toggle") {
        if (P4.manual = index) {
            if (PieLaunchedState)
                P4.dismissRequested := true
            Phase4Manual(0)
            return
        }
        Phase4Manual(index)
        if (!menuIdx || PieLaunchedState)
            return
        Phase4LaunchProfileMenu(index, menuIdx, tKey, "toggle")
        return
    }
    if (!menuIdx || PieLaunchedState)
        return
    savedManual := P4.manual
    P4.selected := index
    ActiveProfile := profile
    Phase4WriteDiagnostics()
    Phase4LaunchProfileMenu(index, menuIdx, tKey, tMode)
    P4.manual := savedManual
    Phase4Refresh()
}
Phase4LaunchProfileMenu(profileIndex, menuIdx, tKey, tMode) {
    global
    PieLaunchedState := true
    ActiveProfile := Settings.appProfiles[profileIndex]
    ActivePieHotkey := tKey
    result := ModernRunPieMenu(ActiveProfile, menuIdx, 1, tKey, tMode)
    PieLaunchedState := false
    if (IsObject(result) && result.function != "" && result.function != "none")
        runPieFunction(result)
    if (P4.pending)
        Phase4Refresh()
}
Phase4EnableContext(index) {
    global P4
    Phase4CheckRules()
    return !P4.trayPaused && !P4.capturePaused && P4.selected = index
}
Phase4EnableDown(index) {
    global
    PieMenuRanWithMod := false
    if (Settings.appProfiles[index].pieEnableKey.toggle)
        P4.enabled[index] := !P4.enabled[index]
    else
        P4.enabled[index] := true
    Settings.appProfiles[index].pieEnableKey.enableState := P4.enabled[index]
    Phase4WriteDiagnostics()
}
Phase4EnableUp(index) {
    global
    P4.enabled[index] := false
    Settings.appProfiles[index].pieEnableKey.enableState := false
    Phase4WriteDiagnostics()
    if (Settings.appProfiles[index].pieEnableKey.sendOriginalFunc && !PieMenuRanWithMod) {
        key := Settings.appProfiles[index].pieEnableKey.enableKey
        Send, {%key%}
    }
}
Phase4ContextFunc(hotkey:="") {
    global
    if (P4.trayPaused || P4.capturePaused || P6Capturing)
        return false
    if (PieLaunchedState)
        return true
    hotkey := LTrim(hotkey = "" ? A_ThisHotkey : hotkey, "$")
    ; Keep Space from selecting an Explorer tray item when this shortcut is registered.
    if (hotkey = "^space" && Phase4ShellTrayFocused())
        return true
    Phase4CheckRules()
    if (!P4.selected)
        return false
    profile := Settings.appProfiles[P4.selected]
    if (profile.pieEnableKey.useEnableKey && !P4.enabled[P4.selected])
        return false
    for _, key in profile.pieKeys
        if (key.enable && key.hotkey = hotkey)
            return true
    return false
}
Phase4ShellTrayFocused() {
    foreground := DllCall("GetForegroundWindow","Ptr")
    WinGet, exe, ProcessName, ahk_id %foreground%
    if (exe != "explorer.exe")
        return false
    WinGetClass, kind, ahk_id %foreground%
    return kind = "Shell_TrayWnd" || kind = "Shell_SecondaryTrayWnd" || kind = "NotifyIconOverflowWindow"
        || kind = "TopLevelWindowForOverflowXamlIsland" || kind = "#32768"
}
Phase4Foreground(hook,event,window,idObject,idChild,thread,time) {
    global P4
    if (event=0x800C && (window!=P4.window || idObject!=0 || idChild!=0))
        return
    ; Queue a tiny message; all state changes happen on the AHK message loop.
    if (P4.queued)
        return
    P4.queued := true
    DllCall("PostMessage","Ptr",A_ScriptHwnd,"UInt",0x8002,"Ptr",0,"Ptr",0)
}
Phase4RefreshMessage(wParam:=0,lParam:=0,msg:=0,window:=0) {
    global P4, PieLaunchedState
    P4.queued := false
    P4.events += 1
    if (PieLaunchedState) {
        P4.pending := true
        return 1
    }
    Phase4Refresh()
    return 1
}
Phase4Manual(index,lParam:=0,msg:=0,window:=0) {
    global
    if (index < 0 || index > Settings.appProfiles.Length() || (index && !Settings.appProfiles[index].enable))
        return
    P4.manual := index
    Phase4SyncTray()
    Phase4RefreshMessage()
    return 1
}
Phase4Match(handle,exe,class,path:="") {
    if (SubStr(handle,1,8) = "ahk_exe ")
        return SubStr(handle,9) = exe || SubStr(handle,9) = path
    if (SubStr(handle,1,10) = "ahk_class ")
        return SubStr(handle,11) = class
    return false
}
Phase4CheckRules() {
    global P4, PieLaunchedState
    if (P4.rules && !P4.manual && !PieLaunchedState && A_TickCount-P4.checkedAt>=100)
        Phase4Refresh(false)
}
Phase4Refresh(writeDiagnostics:=true) {
    global
    P4.pending := false
    P4.checkedAt := A_TickCount
    P4.window := DllCall("GetForegroundWindow","Ptr")
    WinGet, exe, ProcessName, % "ahk_id " P4.window
    WinGet, path, ProcessPath, % "ahk_id " P4.window
    WinGet, foregroundPid, PID, % "ahk_id " P4.window
    if (P4.capturePaused && foregroundPid != P4.captureEditorPid)
        P4.capturePaused := false
    WinGetClass, class, % "ahk_id " P4.window
    WinGetTitle, title, % "ahk_id " P4.window
    context := {exe:exe,class:class,title:title}
    P4.exe := exe, P4.class := class
    winner := 0, fallback := 0, priority := -2147483648, fallbackPriority := -2147483648
    P4.candidates := []
    for index, profile in Settings.appProfiles {
        reason := "no match", matched := false, isDefault := false
        for _, handle in profile.ahkHandles {
            if (handle = "ahk_group regApps")
                isDefault := true
            if (Phase4Match(handle,exe,class,path)) {
                matched := true
                reason := handle
            }
        }
        condition := profile.studioProfile.when
        if (IsObject(condition) && (matched || isDefault)) {
            matched := C5Condition(condition,context)
            isDefault := false
            reason := matched ? "additional rule matched" : "additional rule did not match"
        }
        if (!profile.enable)
            reason := "disabled"
        else if (matched) {
            if (!winner || profile.studioProfile.priority > priority)
                winner := index, priority := profile.studioProfile.priority
        } else if (isDefault) {
            reason := "fallback"
            if (!fallback || profile.studioProfile.priority > fallbackPriority)
                fallback := index, fallbackPriority := profile.studioProfile.priority
        }
        P4.candidates.Push({index:index,name:profile.name,rule:reason,priority:profile.studioProfile.priority,parentId:profile.studioProfile.parentId,parent:profile.studioProfile.parentName})
    }
    previous := P4.selected
    P4.selected := P4.manual ? P4.manual : (winner ? winner : fallback)
    if (previous != P4.selected) {
        for index, profile in Settings.appProfiles {
            if (!profile.pieEnableKey.toggle) {
                P4.enabled[index] := false
                profile.pieEnableKey.enableState := false
            }
        }
    }
    P4.reason := P4.manual ? "manual until Auto" : (winner ? "matched rule; priority descending, then profile order" : "fallback (no application match)")
    if (!P4.selected)
        P4.reason := "no enabled match"
    for _, candidate in P4.candidates
        candidate.result := candidate.index = P4.selected ? "selected" : (candidate.rule = "no match" || candidate.rule = "disabled" ? "ineligible" : "rejected by manual choice, application match, priority or order")
    if (writeDiagnostics || previous!=P4.selected)
        Phase4WriteDiagnostics()
}
Phase4WriteDiagnostics() {
    global
    data := {selected:P4.selected,manual:P4.manual,reason:P4.reason,exe:P4.exe,class:P4.class,window:P4.window,events:P4.events,hookActive:!!P4.hook,error:P4.error,candidates:P4.candidates,editorPid:P4.editorPid,attachedEditorPid:P4.attachedEditorPid,editorLaunches:P4.editorLaunches,recordingPaused:!!P4.capturePaused}
    data.phase6 := {openings:P4.phase6Openings+0,snapshot:P4.phase6Snapshot,selection:P4.phase6Selection,gestureState:P4.gestureState,gesturePath:P4.gesturePath,menuIndex:P4.phase6MenuIndex+0}
    data.performance := {openMs:P4.openMs,actionMs:P4.actionMs,action:P4.action,chainMs:P4.chainMs}, data.tray := P4.tray
    data.runtimePid := DllCall("GetCurrentProcessId","UInt")
    data.hotkeysPaused := !!P4.trayPaused
    data.chainActive := !!C5.running
    data.trayActions := P4.trayActions
    data.notificationIcon := {file:A_IconFile,index:A_IconNumber}
    if (P4.selected)
        data.name := Settings.appProfiles[P4.selected].name
    path := A_ScriptDir "\profile-diagnostics.json"
    file := FileOpen(path ".tmp","w","UTF-8-RAW")
    if (IsObject(file)) {
        file.Write(JSON.Dump(data)), file.Close()
        FileMove, % path ".tmp", % path, 1
    }
}
Phase5Recording(paused,editorPid:=0,msg:=0,window:=0) {
    global
    if (paused && (PieLaunchedState || C5.running))
        return 0
    P4.capturePaused := !!paused
    P4.captureEditorPid := editorPid
    Phase4WriteDiagnostics()
    return 1
}
Phase5EditorAttached(pid,lParam:=0,msg:=0,window:=0) {
    global P4
    P4.editorPid := pid
    P4.attachedEditorPid := pid
    P4.capturePaused := false
    Phase4WriteDiagnostics()
    return 1
}
Phase5LaunchTranslator(wParam:=0,lParam:=0,msg:=0,window:=0) {
    global Settings
    bridge := Settings.global.studioBridge
    path := bridge.editorPath
    if (path = "" || !FileExist(path))
        return 0
    runtimePid := DllCall("GetCurrentProcessId","UInt")
    command := """" path """ --translator-runtime " runtimePid " 0"
    Run, % command, % A_ScriptDir, Hide UseErrorLevel
    return ErrorLevel ? 0 : 1
}
Phase5OpenStudio(wParam:=0,lParam:=0,msg:=0,window:=0,showSettings:=false,showGestures:=false) {
    global P4, Settings
    openTranslator := msg = 0x8009 || wParam = 3
    if (msg = 0x8003) {
        if (wParam = 1)
            showSettings := true
        else if (wParam = 2)
            showGestures := true
    }
    runtimePid := DllCall("GetCurrentProcessId","UInt")
    bridge := Settings.global.studioBridge
    path := bridge.editorPath
    if (!FileExist(path) || !FileExist(bridge.projectFile)) {
        P4.error := "Studio executable or project not found"
        Phase4WriteDiagnostics()
        return 0
    }
    if (P4.editorPid) {
        WinGet, existingPath, ProcessPath, % "ahk_pid " P4.editorPid
        if (existingPath = path && (editor := WinExist("ahk_pid " P4.editorPid))) {
            accepted := true
            if (openTranslator) {
                translatorMessage := DllCall("RegisterWindowMessageW","WStr","Orbinexis.Studio.OpenTranslatorSettings","UInt")
                accepted := DllCall("SendMessageTimeoutW","Ptr",editor,"UInt",translatorMessage,"Ptr",runtimePid,"Ptr",0,"UInt",2,"UInt",500,"PtrP",reply,"Ptr") && reply = 1
            }
            if (accepted) {
                WinRestore, ahk_id %editor%
                WinActivate, ahk_id %editor%
                if (showGestures)
                    DllCall("PostMessageW","Ptr",editor,"UInt",DllCall("RegisterWindowMessageW","WStr","Orbinexis.Studio.OpenGestures","UInt"),"Ptr",0,"Ptr",0)
                else if (showSettings)
                    DllCall("PostMessageW","Ptr",editor,"UInt",DllCall("RegisterWindowMessageW","WStr","Orbinexis.Studio.OpenSettings","UInt"),"Ptr",0,"Ptr",0)
                return 1
            }
        }
    }
    command := """" path """ --project """ bridge.projectFile """ --runtime-pid " runtimePid " --runtime-dir """ A_ScriptDir """"
    if (openTranslator)
        command .= " --translator-settings"
    else if (showGestures)
        command .= " --gestures"
    else if (showSettings)
        command .= " --settings"
    Run, % command,, UseErrorLevel, editorPid
    if (ErrorLevel) {
        P4.error := "Studio launch failed"
        Phase4WriteDiagnostics()
        return 0
    }
    P4.editorPid := editorPid
    P4.attachedEditorPid := 0
    P4.editorLaunches += 1
    P4.error := ""
    Phase4WriteDiagnostics()
    return 1
}
Phase4Cleanup(reason,code) {
    global P4
    if (IsFunc("C5CancelMessage"))
        Func("C5CancelMessage").Call()
    if (P4.hook)
        DllCall("UnhookWinEvent","Ptr",P4.hook)
    if (P4.titleHook)
        DllCall("UnhookWinEvent","Ptr",P4.titleHook)
    if (P4.callback)
        DllCall("GlobalFree","Ptr",P4.callback)
}
Phase4Media(params) {
    global Settings
    commands := {next:11,previous:12,stop:13,playPause:14}
    command := params.command, player := params.playerExe
    if (player="")
        player := Settings.global.studioPlayer.filePath
    if (player!="" && (!RegExMatch(player,"i)\.exe$") || InStr(player,"`n") || InStr(player,"`r") || InStr(player,"""")))
        throw Exception("Player must be an EXE path")
    if (command="open") {
        if (player="" || !FileExist(player))
            throw Exception("Select an existing player EXE in Studio first")
        Phase4OpenExternal(player)
        return
    }
    if (!commands.HasKey(command))
        throw Exception("Unknown media command")
    if (player="") {
        keys := {next:"Media_Next",previous:"Media_Prev",playPause:"Media_Play_Pause",stop:"Media_Stop"}
        SendInput, % "{" keys[command] "}"
        return
    }
    oldHidden := A_DetectHiddenWindows
    SetTitleMatchMode, 3
    DetectHiddenWindows, Off
    target := WinExist("ahk_exe " player)
    if (!target) {
        DetectHiddenWindows, On
        target := WinExist("ahk_exe " player)
    }
    DetectHiddenWindows, % oldHidden
    if (!target)
        throw Exception("Selected player is not running; no media key sent to other apps")
    ok := DllCall("SendMessageTimeoutW","Ptr",target,"UInt",0x319,"Ptr",target,"Ptr",commands[command]<<16,"UInt",3,"UInt",300,"PtrP",handled,"Ptr")
    if (!ok || !handled)
        throw Exception("Selected player did not acknowledge media command")
}
; Run external items through the interactive Explorer desktop.
Phase4OpenExternal(path, args:="", workingDirectory:="", show:=1) {
    VarSetCapacity(hwnd, 4, 0)
    shell := ComObjCreate("Shell.Application")
    desktop := shell.Windows.FindWindowSW(0, 0, 8, ComObject(0x4003, &hwnd), 1)
    if (!IsObject(desktop))
        throw Exception("Explorer desktop unavailable")
    desktop.Document.Application.ShellExecute(path, args, workingDirectory, "open", show)
}

Phase4ExpandContextVars(text) {
    global P4
    if (!InStr(text, "{{"))
        return text
    text := StrReplace(text, "{{app_name}}", P4.exe)
    text := StrReplace(text, "{{window_name}}", P4.openTitle != "" ? P4.openTitle : "")
    text := StrReplace(text, "{{pointer_x}}", P4.openX != "" ? P4.openX : 0)
    text := StrReplace(text, "{{pointer_y}}", P4.openY != "" ? P4.openY : 0)
    return text
}
Phase4RunAction(action,params) {
    global P4, C5
    started := A_TickCount
    try {
        if (params._blocked!="")
            throw Exception(params._blocked)
        if (action="chain") {
            if (!C5Start(params.chainId))
                throw Exception("Chain is busy, disabled or unavailable")
        } else if (action="conditional") {
            branch := C5Condition(params.when) ? params.then : params.else
            Phase4RunAction(branch.function,C5Params(branch.params))
            return
        } else if (action="mediaControl") {
            Phase4Media(params)
        } else if (action="windowLayout") {
            P7WindowLayout(params,P4.window)
        } else if (action="textSnippet") {
            FormatTime, date,, yyyy-MM-dd
            FormatTime, time,, HH:mm
            text := StrReplace(StrReplace(params.template,"{{date}}",date),"{{time}}",time)
            text := Phase4ExpandContextVars(text)
            if (InStr(text,"{{clipboard}}"))
                text := StrReplace(text,"{{clipboard}}",Clipboard)
            if (StrLen(text)>65536)
                throw Exception("Шаблон превышает 65 536 символов")
            SendInput, % "{Text}" text
        } else if (action="macroInput") {
            P7MacroInput(params)
        } else if (action="runScript" || action="waitEvent") {
            if (!C5Inline(action,params))
                throw Exception("Automation is busy or disabled")
        } else if (action="openURL") {
            url := Phase4ExpandContextVars(params.url)
            if (!RegExMatch(url,"i)^https?://"))
                throw Exception("URL protocol not permitted")
            Phase4OpenExternal(url)
        } else if (action="openFolder") {
            folderPath := Phase4ExpandContextVars(params.filePath)
            if (!InStr(FileExist(folderPath),"D"))
                throw Exception("Folder not found")
            Phase4OpenExternal(folderPath)
        } else if (action="openFile") {
            path := Phase4ExpandContextVars(params.filePath)
            if (!FileExist(path) || !RegExMatch(path,"i)\.(txt|md|pdf|docx?|xlsx?|pptx?|csv|png|jpe?g|svg|ico|mp3|wav|mp4|zip)$"))
                throw Exception("Document file unavailable or not permitted")
            Phase4OpenExternal(path)
        } else if (action="setVolume") {
            if (params.volume<0 || params.volume>100)
                throw Exception("Volume must be 0..100")
            SoundSet, % params.volume
            if (ErrorLevel)
                throw Exception("Cannot set volume")
        } else if (action="muteVolume") {
            setting := params.state="toggle" ? "+1" : params.state="on" ? 1 : 0
            SoundSet, % setting,, Mute
            if (ErrorLevel)
                throw Exception("Cannot change mute state")
        } else if (action = "activateApplication") {
            target := params.target
            if (target = "active")
                target := "ahk_id " P4.window
            SetTitleMatchMode, 3
            id := WinExist(target)
            if (!id)
                throw Exception("Target window not found")
            WinActivate, % "ahk_id " id
            WinWaitActive, % "ahk_id " id,, 0.5
            if (ErrorLevel)
                throw Exception("Window activation denied")
        } else if (action="launchBatch") {
            path := params.filePath
            if (!FileExist(path) || !RegExMatch(path,"i)\.(bat|cmd)$") || InStr(path,"""") || InStr(path,"%") || InStr(path,"`n") || InStr(path,"`r"))
                throw Exception("Batch file not found or invalid path")
            SplitPath, path,, workingDirectory
            Phase4OpenExternal(ComSpec, "/D /S /C """"" path """""", workingDirectory)
        } else if (action = "launchApplication") {
            path := params.filePath
            if (!FileExist(path) || !RegExMatch(path,"i)\.exe$"))
                throw Exception("Executable not found")
            Phase4OpenExternal(path)
        } else if ((action = "moveWindow" && params.HasKey("x")) || (action = "resizeWindow" && params.HasKey("width"))) {
            target := params.target
            if (target = "active" || target = "")
                target := "ahk_id " P4.window
            SetTitleMatchMode, 3
            id := WinExist(target)
            if (!id)
                throw Exception("Target window not found")
            if (action = "moveWindow")
                WinMove, % "ahk_id " id,, % params.x, % params.y
            else
                WinMove, % "ahk_id " id,,,, % params.width, % params.height
            WinGetPos, actualX,actualY,actualWidth,actualHeight, % "ahk_id " id
            if ((action="moveWindow" && (actualX!=params.x || actualY!=params.y)) || (action="resizeWindow" && (actualWidth!=params.width || actualHeight!=params.height)))
                throw Exception("Window rejected requested geometry")
        } else if (action = "menuSelect") {
            path := params.menuPath
            WinMenuSelectItem, A,, % path[1], % path[2], % path[3], % path[4], % path[5], % path[6]
            if (ErrorLevel)
                throw Exception("Window menu item unavailable")
        } else if (action = "none" || action = "submenu") {
            P4.error := "", C5.lastResult := true
            Phase4WriteDiagnostics()
            return
        } else {
            if (action="switchApplication" && (!FileExist(params.filePath) || !RegExMatch(params.filePath,"i)\.exe$")))
                throw Exception("Application path not permitted")
            fn := "pie_" action
            if (!IsFunc(fn))
                throw Exception("Unsupported command: " action)
            %fn%(params)
        }
        P4.error := ""
    } catch e {
        P4.error := "Action " action ": " e.Message
    } finally {
        P4.action := action, P4.actionMs := A_TickCount-started
    }
    SetTitleMatchMode, RegEx
    C5.lastResult := P4.error=""
    Phase4WriteDiagnostics()
}
P7WindowLayout(params,foreground) {
    SetTitleMatchMode, 3
    target := params.target="active" || params.target="" ? "ahk_id " foreground : params.target
    id := WinExist(target)
    if (!id)
        throw Exception("Не найдено окно")
    target := "ahk_id " id, mode := params.layout
    if (mode="minimize") {
        WinMinimize, % target
        return
    }
    if (mode="maximize") {
        WinMaximize, % target
        return
    }
    if (mode="restore") {
        WinRestore, % target
        return
    }
    SysGet, count, MonitorCount
    if (params.monitor<1 || params.monitor>count)
        throw Exception("Монитор недоступен")
    SysGet, area, MonitorWorkArea, % params.monitor
    WinRestore, % target
    WinGetPos,,, width,height, % target
    areaWidth := areaRight-areaLeft, areaHeight := areaBottom-areaTop
    x := areaLeft, y := areaTop
    if (mode="left" || mode="right") {
        width := Floor(areaWidth/2), height := areaHeight
        if (mode="right")
            x += width, width := areaWidth-width
    } else if (mode="monitor") {
        width := Min(width,areaWidth), height := Min(height,areaHeight)
        x += Floor((areaWidth-width)/2), y += Floor((areaHeight-height)/2)
    } else
        throw Exception("Неизвестная раскладка окна")
    WinMove, % target,, % x, % y, % width, % height
}
P7MacroInput(p) {
    global C5
    if (!C5.running)
        throw Exception("Шаг макроса доступен в цепочке")
    if (!IsObject(C5.inputKeys))
        C5.inputKeys := {}, C5.inputButtons := {}
    if (p.kind="keyDown" || p.kind="keyUp") {
        key := Format("vk{:02X}",p.key)
        if (p.kind="keyDown")
            C5.inputKeys[key] := true
        else
            C5.inputKeys.Delete(key)
        SendEvent, % "{" key (p.kind="keyDown" ? " down}" : " up}")
        return
    }
    oldMode := A_CoordModeMouse
    CoordMode, Mouse, Screen
    MouseMove, % p.x, % p.y, 0
    if (p.kind="wheel")
        Click, % (p.delta>0 ? "WheelUp " : "WheelDown ") Round(Abs(p.delta)/120)
    if (p.kind="mouseDown" || p.kind="mouseUp") {
        if (p.kind="mouseDown")
            C5.inputButtons[p.button] := true
        else
            C5.inputButtons.Delete(p.button)
        Click, % p.button (p.kind="mouseDown" ? " Down" : " Up")
    }
    CoordMode, Mouse, % oldMode
}
P7ReleaseInput() {
    global C5
    for key in C5.inputKeys
        SendEvent, % "{" key " up}"
    for button in C5.inputButtons
        Click, % button " Up"
    C5.inputKeys := {}, C5.inputButtons := {}
}
