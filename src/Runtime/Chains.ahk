; Serialized automation executor. No editor or .NET process is loaded by a chain.
global C5 := {running:false,variables:{},lastResult:true,log:[],stack:[],steps:0,cancel:false,status:"idle"}

C5Init() {
    OnMessage(0x8006,"C5RunMessage")
    OnMessage(0x8007,"C5CancelMessage")
    Menu, Tray, Add, Отменить цепочку действий, C5CancelMessage
}
C5Equal(a,b) {
    StringLower, a, a
    StringLower, b, b
    return (a "_") = (b "_")
}
C5Expand(text) {
    global C5
    if (StrLen(text)>65536)
        throw Exception("Expanded value exceeds 64K characters")
    position := 1
    while (position := RegExMatch(text,"\$\{([A-Za-z_][A-Za-z0-9_]{0,31})\}",match,position)) {
        value := C5.variables[match1]
        text := SubStr(text,1,position-1) value SubStr(text,position+StrLen(match))
        if (StrLen(text)>65536)
            throw Exception("Expanded value exceeds 64K characters")
        position += StrLen(value)
    }
    return text
}
C5Params(value,depth:=0) {
    if (depth>32)
        throw Exception("Action data is too deep")
    if (!IsObject(value))
        return C5Expand(value)
    copy := value.Clone()
    for key, child in value
        copy[key] := C5Params(child,depth+1)
    return copy
}
C5Condition(condition,context:="",depth:=0) {
    global C5
    if (depth>12)
        throw Exception("Condition depth exceeded")
    if (condition.op!="") {
        if (condition.op="not")
            return !C5Condition(condition.children[1],context,depth+1)
        for _, child in condition.children {
            yes := C5Condition(child,context,depth+1)
            if (condition.op="all" && !yes)
                return false
            if (condition.op="any" && yes)
                return true
        }
        return condition.op="all"
    }
    kind := condition.kind, value := C5Expand(condition.value)
    if (kind="always")
        return value!="false" && value!="0"
    if (kind="screenArea") {
        parts := StrSplit(value, ",")
        if (parts.Length() != 4)
            return false
        CoordMode, Mouse, Screen
        MouseGetPos, mx, my
        return mx >= Trim(parts[1])+0 && mx <= Trim(parts[3])+0 && my >= Trim(parts[2])+0 && my <= Trim(parts[4])+0
    }
    if (kind="lastResult")
        return !!C5.lastResult != (value="false" || value="0")
    if (kind="variable") {
        if (!C5.variables.HasKey(condition.name))
            return false
        actual := C5.variables[condition.name], op := condition.operator
        if (op="eq" || op="")
            return C5Equal(actual,value)
        if (op="ne")
            return !C5Equal(actual,value)
        if (op="contains")
            return InStr(actual,value,false)>0
        if actual is not number
            return false
        if value is not number
            return false
        return op="gt" ? actual>value : op="gte" ? actual>=value : op="lt" ? actual<value : op="lte" ? actual<=value : false
    }
    if (kind="fileExists")
        return FileExist(value)!="" && !InStr(FileExist(value),"D")
    if (kind="folderExists")
        return InStr(FileExist(value),"D")>0
    if (kind="appRunning") {
        Process, Exist, % value
        return ErrorLevel!=0
    }
    if (kind="key")
        return GetKeyState(value,"P")
    if (kind="timeRange") {
        parts := StrSplit(value,"-"), start := StrReplace(parts[1],":"), finish := StrReplace(parts[2],":"), now := SubStr(A_Now,9,4)
        return start<=finish ? now>=start && now<=finish : now>=start || now<=finish
    }
    if (kind="clipboardText") {
        available := IsObject(context) && context.HasKey("clipboardText") ? context.clipboardText : DllCall("IsClipboardFormatAvailable","UInt",13) && Clipboard!=""
        return !!available != (value="false" || value="0")
    }
    if (kind="clipboardContains")
        return InStr(IsObject(context) && context.HasKey("clipboard") ? context.clipboard : Clipboard,value,false)>0
    if (kind="windowExists") {
        SetTitleMatchMode, 3
        target := SubStr(value,1,6)="title " ? SubStr(value,7) : value="active" ? "A" : value
        found := WinExist(target)
        SetTitleMatchMode, RegEx
        return !!found
    }
    if (!IsObject(context)) {
        WinGet, exe, ProcessName, A
        WinGetClass, class, A
        WinGetTitle, title, A
        context := {exe:exe,class:class,title:title}
    }
    return kind="exe" ? C5Equal(context.exe,value) : kind="class" ? C5Equal(context.class,value) : kind="title" ? InStr(context.title,value,false)>0 : false
}
C5UsesClipboard(condition) {
    if (condition.kind="clipboardText" || condition.kind="clipboardContains")
        return true
    for _, child in condition.children
        if (C5UsesClipboard(child))
            return true
    return false
}
C5Find(id) {
    global Settings
    for _, chain in Settings.global.studioAutomation.chains
        if (chain.id=id)
            return chain
    throw Exception("Chain not found: " id)
}
C5Frame(chain) {
    map := {}
    for _, node in chain.nodes
        map[node.id] := node
    return {chain:chain,map:map,node:chain.entry,loops:{},started:A_TickCount}
}
C5RunMessage(index,dryRun:=0,msg:=0,window:=0) {
    global Settings
    chain := Settings.global.studioAutomation.chains[index]
    return IsObject(chain) ? C5Start(chain.id,!!dryRun) : 0
}
C5Start(id,dryRun:=false) {
    global C5, Settings
    if (C5.running || (!dryRun && !Settings.global.studioAutomation.actionsEnabled))
        return 0
    try chain := C5Find(id)
    catch e
        return 0
    return C5Begin(chain,dryRun)
}
C5Begin(chain,dryRun:=false) {
    global C5
    C5 := {running:true,variables:{},lastResult:true,log:[],stack:[C5Frame(chain)],steps:0,cancel:false,status:"running",dryRun:dryRun,started:A_TickCount,maxSteps:chain.maxSteps,timeout:chain.timeoutMs,waiting:false}
    try P71StartEscape()
    catch e {
        C5.running := false
        throw e
    }
    C5Record("start",chain.name,dryRun ? "simulation" : "execution")
    Phase4SyncTray()
    Phase4WriteDiagnostics()
    timer := Func("C5Tick")
    SetTimer, % timer, 15
    return 1
}
C5Inline(action,p) {
    global C5, Settings
    if (C5.running || !Settings.global.studioAutomation.actionsEnabled)
        return 0
    variables := C5.variables, result := C5.lastResult
    started := C5Begin({id:"inline",name:action,entry:"action",timeoutMs:p.timeoutMs ? p.timeoutMs+1000 : 30000,maxSteps:10,nodes:[{id:"action",name:action,type:"Action",action:action,params:p,next:"end"},{id:"end",name:"End",type:"End"}]})
    C5.variables := variables, C5.lastResult := result
    return started
}
C5CancelMessage(wParam:=0,lParam:=0,msg:=0,window:=0) {
    global C5
    C5.cancel := true
    if (C5.running)
        C5Finish("cancelled","Cancelled by user")
    return 1
}
C5Finish(status,message:="") {
    global C5, P4
    C5.running := false, C5.status := status
    P71StopEscape()
    P7ReleaseInput()
    P4.chainMs := A_TickCount-C5.started
    timer := Func("C5Tick")
    SetTimer, % timer, Off
    if (C5.scriptHandle) {
        if (DllCall("WaitForSingleObject","Ptr",C5.scriptHandle,"UInt",0)=258)
            DllCall("TerminateProcess","Ptr",C5.scriptHandle,"UInt",1)
        DllCall("CloseHandle","Ptr",C5.scriptHandle), C5.scriptHandle := 0
    }
    C5Record(status,"",message)
    Phase4SyncTray()
    Phase4WriteDiagnostics()
}
C5Record(event,node,message:="") {
    global C5
    Critical, On
    C5.log.Push({event:event,node:node,message:message,elapsedMs:A_TickCount-C5.started})
    while (C5.log.Length()>256)
        C5.log.RemoveAt(1)
    try {
        file := FileOpen(A_ScriptDir "\chain-log.json.tmp","w","UTF-8-RAW")
        if (IsObject(file)) {
            file.Write(JSON.Dump({status:C5.status,running:!!C5.running,steps:C5.steps,variables:C5.variables,lastResult:!!C5.lastResult,log:C5.log,logError:C5.logWriteError})), file.Close()
            FileMove, %A_ScriptDir%\chain-log.json.tmp, %A_ScriptDir%\chain-log.json, 1
            C5.logWriteError := ""
        }
    } catch e {
        C5.logWriteError := "Log write: " e.Message
    } finally {
        Critical, Off
    }
}
C5Failure(frame,node,message) {
    global C5
    C5.lastResult := false, C5.waiting := false
    C5Record("error",node.name,message)
    if (node.onError!="")
        frame.node := node.onError
    else if (C5.stack.Length()>1) {
        C5.stack.Pop()
        parent := C5.stack[C5.stack.Length()], caller := parent.map[frame.caller]
        C5Failure(parent,caller,message)
    } else
        C5Finish("error",message)
}
C5Tick() {
    global C5, P4
    if (!C5.running || C5.busy)
        return
    C5.busy := true
    try {
        if (C5.cancel || A_TickCount-C5.started>C5.timeout) {
            C5Finish(C5.cancel ? "cancelled" : "timeout","Execution stopped")
            return
        }
        frame := C5.stack[C5.stack.Length()], node := frame.map[frame.node]
        if (!IsObject(node))
            throw Exception("Invalid node reference")
        if (A_TickCount-frame.started>frame.chain.timeoutMs) {
            C5Finish("timeout","Called chain timeout")
            return
        }
        if (C5.waiting) {
            if (C5.waitKind="delay" && A_TickCount<C5.due)
                return
            if (C5.waitKind="event") {
                if (!C5Condition(C5.waitCondition)) {
                    if (A_TickCount>=C5.due)
                        C5Failure(frame,node,"Event wait timed out")
                    return
                }
            }
            if (C5.waitKind="script") {
                if (DllCall("WaitForSingleObject","Ptr",C5.scriptHandle,"UInt",0)=258) {
                    if (A_TickCount>=C5.due)
                        C5Finish("timeout","Script timed out")
                    return
                }
                DllCall("GetExitCodeProcess","Ptr",C5.scriptHandle,"UInt*",exitCode)
                DllCall("CloseHandle","Ptr",C5.scriptHandle), C5.scriptHandle := 0
                if (exitCode!=0) {
                    C5Failure(frame,node,"Script exit code: " exitCode)
                    return
                }
            }
            C5.waiting := false, C5.lastResult := true, frame.node := node.next
            C5Record("complete",node.name)
            return
        }
        C5.steps += 1
        frame.steps := (frame.steps ? frame.steps : 0)+1
        if (C5.steps>C5.maxSteps || frame.steps>frame.chain.maxSteps) {
            C5Finish("error","Step budget exceeded")
            return
        }
        C5Record("node",node.id,node.name " · " node.type)
        type := node.type
        if (type="End") {
            C5.stack.Pop()
            if (!C5.stack.Length())
                C5Finish("success")
            return
        }
        if (type="Condition" || type="Branch") {
            target := node.next
            for _, branch in node.outputs
                if (C5Condition(branch.when)) {
                    target := branch.target
                    break
                }
            frame.node := target
        } else if (type="Loop") {
            count := frame.loops[node.id] ? frame.loops[node.id] : 0
            if (count>=node.count) {
                frame.loops.Delete(node.id), frame.node := node.after
            } else {
                frame.loops[node.id] := count+1, frame.node := node.next
            }
        } else if (type="Variable") {
            value := C5Expand(node.value), old := C5.variables[node.variable]
            if (node.operation="add") {
                if value is not number
                    throw Exception("Variable increment is not a number")
                if (old="")
                    old := 0
                if old is not number
                    throw Exception("Variable is not a number")
                value := old+value
            } else if (node.operation="toggle")
                value := !old
            C5.variables[node.variable] := value, C5.lastResult := true, frame.node := node.next
            size := 0
            for _, item in C5.variables
                size += StrLen(item)
            if (StrLen(value)>4096 || size>65536)
                throw Exception("Variable storage budget exceeded")
        } else if (type="Delay") {
            C5.waiting := true, C5.waitKind := "delay", C5.due := A_TickCount+node.delayMs
        } else if (type="Action") {
            p := C5Params(node.params), action := node.action
            depth := 0
            while (action="conditional") {
                if (p._blocked!="" && !C5.dryRun || ++depth>12)
                    throw Exception("Conditional action is blocked or too deep")
                branch := C5Condition(p.when) ? p.then : p.else
                action := branch.function, p := C5Params(branch.params)
            }
            if (p._blocked!="" && !C5.dryRun)
                throw Exception(p._blocked)
            if (action="chain") {
                if (C5.stack.Length()>=16)
                    throw Exception("Call depth exceeded")
                child := C5Frame(C5Find(p.chainId)), child.caller := node.id
                frame.node := node.next, C5.stack.Push(child)
            } else if (C5.dryRun) {
                C5.lastResult := true, frame.node := node.next
                C5Record("simulation",node.name,action)
            } else if (action="waitEvent") {
                if (p._blocked!="")
                    throw Exception(p._blocked)
                C5.waiting := true, C5.waitKind := "event", C5.waitCondition := p.when, C5.due := A_TickCount+p.timeoutMs
            } else if (action="runScript") {
                C5RunScript(p)
                C5.waiting := true, C5.waitKind := "script", C5.due := A_TickCount+(p.timeoutMs ? p.timeoutMs : 5000)
            } else {
                P4.window := DllCall("GetForegroundWindow","Ptr")
                P4.error := ""
                Phase4RunAction(action,p)
                if (P4.error!="")
                    C5Failure(frame,node,P4.error)
                else
                    C5.lastResult := true, frame.node := node.next
            }
        } else if (type="Trigger")
            frame.node := node.next
        else
            throw Exception("Unknown node type")
    } catch e {
        if (IsObject(frame) && IsObject(node))
            C5Failure(frame,node,e.Message)
        else
            C5Finish("error",e.Message)
    } finally {
        C5.busy := false
    }
}
C5Sha256(path) {
    provider := 0, hash := 0, file := ""
    stage := "provider"
    try {
        if (DllCall("bcrypt\BCryptOpenAlgorithmProvider","Ptr*",provider,"WStr","SHA256","Ptr",0,"UInt",0)!=0)
            throw Exception("SHA256 unavailable")
        VarSetCapacity(length,4,0)
        if (DllCall("bcrypt\BCryptGetProperty","Ptr",provider,"WStr","ObjectLength","Ptr",&length,"UInt",4,"UInt*",written,"UInt",0)!=0)
            throw Exception("SHA256 property unavailable")
        size := NumGet(length,0,"UInt"), VarSetCapacity(storage,size,0)
        if (DllCall("bcrypt\BCryptCreateHash","Ptr",provider,"Ptr*",hash,"Ptr",&storage,"UInt",size,"Ptr",0,"UInt",0,"UInt",0)!=0)
            throw Exception("Cannot create SHA256")
        stage := "open file", file := FileOpen(path,"r")
        if (!IsObject(file))
            throw Exception("Cannot read approved file")
        stage := "seek", file.Pos := 0
        VarSetCapacity(buffer,65536)
        stage := "read"
        while (!file.AtEOF) {
            count := file.RawRead(buffer,Min(65536,file.Length-file.Pos))
            if (DllCall("bcrypt\BCryptHashData","Ptr",hash,"Ptr",&buffer,"UInt",count,"UInt",0)!=0)
                throw Exception("Cannot hash approved file")
        }
        VarSetCapacity(digest,32,0)
        if (DllCall("bcrypt\BCryptFinishHash","Ptr",hash,"Ptr",&digest,"UInt",32,"UInt",0)!=0)
            throw Exception("Cannot finish SHA256")
        result := ""
        Loop, 32
            result .= Format("{:02X}",NumGet(digest,A_Index-1,"UChar"))
        return result
    } catch e {
        throw Exception("SHA256 " stage ": " e.Message,e.What,e.Extra)
    } finally {
        if (IsObject(file))
            file.Close()
        if (hash)
            DllCall("bcrypt\BCryptDestroyHash","Ptr",hash)
        if (provider)
            DllCall("bcrypt\BCryptCloseAlgorithmProvider","Ptr",provider,"UInt",0)
    }
}
C5RunScript(p) {
    global C5
    if (p._blocked!="" || p.scriptHash="" || p.interpreterHash="" || !RegExMatch(p.filePath,"i)\.ahk$") || !C5Equal(C5Sha256(p.filePath),p.scriptHash) || !C5Equal(C5Sha256(p.interpreter),p.interpreterHash))
        throw Exception("Script is not approved or changed after approval")
    if (C5.cancel || !C5.running)
        throw Exception("Script launch cancelled")
    interpreter := p.interpreter, arguments := "/ErrorStdOut """ p.filePath """", directory := A_ScriptDir
    VarSetCapacity(info,A_PtrSize=8 ? 112 : 60,0)
    NumPut(A_PtrSize=8 ? 112 : 60,info,0,"UInt"), NumPut(0x140,info,4,"UInt")
    NumPut(&interpreter,info,A_PtrSize=8 ? 24 : 16,"Ptr")
    NumPut(&arguments,info,A_PtrSize=8 ? 32 : 20,"Ptr")
    NumPut(&directory,info,A_PtrSize=8 ? 40 : 24,"Ptr")
    Critical, On
    if (!DllCall("shell32\ShellExecuteExW","Ptr",&info,"Int")) {
        Critical, Off
        throw Exception("Script launch failed")
    }
    C5.scriptHandle := NumGet(info,A_PtrSize=8 ? 104 : 56,"Ptr")
    C5.scriptPid := DllCall("GetProcessId","Ptr",C5.scriptHandle,"UInt")
    Critical, Off
    if (!C5.scriptHandle)
        throw Exception("Cannot track script process")
    C5Record("script-start",C5.scriptPid,"Approved script")
}

; A native hook distinguishes physical Escape from injected macro events.
P71StartEscape() {
    global P71Hook, P71Callback
    P71StopEscape()
    if (!P71Callback)
        P71Callback := RegisterCallback("P71EscapeHook","",3)
    P71Hook := DllCall("SetWindowsHookEx","Int",13,"Ptr",P71Callback,"Ptr",DllCall("GetModuleHandle","Ptr",0,"Ptr"),"UInt",0,"Ptr")
    if (!P71Hook)
        throw Exception("Не удалось включить остановку через Escape")
}
P71StopEscape() {
    global P71Hook
    global P71Swallow
    if (P71Swallow)
        return
    if (P71Hook)
        DllCall("UnhookWindowsHookEx","Ptr",P71Hook), P71Hook := 0
}
P71EscapeHook(code,message,data) {
    global C5, P71Swallow
    if (code>=0 && NumGet(data+0,0,"UInt")=27 && !(NumGet(data+0,8,"UInt") & 0x12)) {
        if (C5.running || P71Swallow) {
            if (message=0x100 || message=0x104) {
                P71Swallow := true
                C5.cancel := true
                timer := Func("P71CancelEscape")
                SetTimer, % timer, -1
            } else {
                P71Swallow := false
                P71StopEscape()
            }
            return 1
        }
    }
    return DllCall("CallNextHookEx","Ptr",0,"Int",code,"Ptr",message,"Ptr",data,"Ptr")
}
P71CancelEscape() {
    C5CancelMessage()
}
