JustTheBasics() {
    global
    if (pToken)
        return
    pToken := Gdip_Startup()
    if (!pToken)
        ExitApp
    OnExit("ModernCleanup")
}

SetUpGDIP(iOriginX=-1,iOriginY=-1,iWidth=-1,iHeight=-1,iToggle="") {
    global
    JustTheBasics()
    nextX := Round(iOriginX = -1 ? 0 : iOriginX)
    nextY := Round(iOriginY = -1 ? 0 : iOriginY)
    nextWidth := Max(1, Round(iWidth = -1 ? A_ScreenWidth : iWidth))
    nextHeight := Max(1, Round(iHeight = -1 ? A_ScreenHeight : iHeight))
    renderEnabled := (iWidth != 0 && iHeight != 0 && iToggle != "Hide")
    ; Never leave the previous surface visible while preparing a different frame.
    if (hwnd1 && (!renderEnabled || nextX != originX || nextY != originY || nextWidth != Width || nextHeight != Height)) {
        Gui, 1: Hide
        windowPresented := false
    }
    originX := nextX
    originY := nextY
    Width := nextWidth
    Height := nextHeight
    if (!hwnd1) {
        Gui, 1: -Caption +E0x80000 +Hwndhwnd1 +AlwaysOnTop +ToolWindow +OwnDialogs -DPIScale
        windowPresented := false
    }
}

StartDrawGDIP() {
    global
    if (G && bufferWidth = Width && bufferHeight = Height)
        return
    ModernReleaseBuffer()
    hbm := CreateDIBSection(Width,Height)
    hdc := CreateCompatibleDC()
    obm := SelectObject(hdc,hbm)
    G := Gdip_GraphicsFromHDC(hdc)
    bufferWidth := Width
    bufferHeight := Height
}

EndDrawGDIP() {
    global
    if (!hdc || !renderEnabled)
        return
    ; Publish pixels and geometry together, then expose the completed surface.
    if (!UpdateLayeredWindow(hwnd1,hdc,originX,originY,Width,Height))
        return
    if (!windowPresented) {
        Gui, 1: Show, NA x%originX% y%originY% w%Width% h%Height%
        windowPresented := true
    }
}

ClearDrawGDIP() {
    global
    Gdip_GraphicsClear(G)
}

ModernReleaseBuffer() {
    global
    if (G)
        Gdip_DeleteGraphics(G)
    if (hdc) {
        SelectObject(hdc,obm)
        DeleteObject(hbm)
        DeleteDC(hdc)
    }
    G := 0
    hdc := 0
    hbm := 0
}

ModernCleanup(reason:="",code:=0) {
    global
    ModernReleaseBuffer()
    ModernClearImages()
    if (pToken)
        Gdip_Shutdown(pToken)
    pToken := 0
}
