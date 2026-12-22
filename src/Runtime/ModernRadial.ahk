global ModernImages := {}
global ModernCards := [], ModernCardMenu := ""
; GDI+ renderer only. Region numbering remains compatible with v1.0.28.
ModernRegion(count, radius, dist, theta, offset, indicator) {
    if (count < 1)
        return 0
    if (dist <= radius && !indicator)
        return 0
    return Floor(cycleRange(theta-offset)/(360/count))+1
}

ModernCard(cx, cy, angle, distance, width, height, bounds) {
    dx := Cos((angle-90)*0.01745329252)
    dy := Sin((angle-90)*0.01745329252)
    px := cx+distance*dx
    py := cy+distance*dy
    left := px-width/2
    if (dx > 0.1)
        left := px
    else if (dx < -0.1)
        left := px-width
    top := py-height/2
    left := Max(bounds.left, Min(left, bounds.right-width))
    top := Max(bounds.top, Min(top, bounds.bottom-height))
    return {x:left, y:top, w:width, h:height}
}

ModernFits(card,occupied,gap) {
    for _, other in occupied
        if (card.x < other.x+other.w+gap && card.x+card.w > other.x-gap && card.y < other.y+other.h+gap && card.y+card.h > other.y-gap)
            return false
    return true
}
ModernPlace(card,bounds,occupied,gap) {
    if (ModernFits(card,occupied,gap))
        return card
    xs := [card.x,bounds.left,bounds.right-card.w], ys := [card.y,bounds.top,bounds.bottom-card.h]
    for _, other in occupied {
        xs.Push(Max(bounds.left,Min(other.x-card.w-gap,bounds.right-card.w)))
        xs.Push(Max(bounds.left,Min(other.x+other.w+gap,bounds.right-card.w)))
        ys.Push(Max(bounds.top,Min(other.y-card.h-gap,bounds.bottom-card.h)))
        ys.Push(Max(bounds.top,Min(other.y+other.h+gap,bounds.bottom-card.h)))
    }
    best := card, score := 1.0e20, horizontal := score
    for _, y in ys
        for _, x in xs {
            dx := Abs(x-card.x), next := dx+Abs(y-card.y)
            if (next>score || (next=score && (dx>horizontal || (dx=horizontal && (y>best.y || (y=best.y && x>=best.x))))))
                continue
            test := {x:x,y:y,w:card.w,h:card.h}
            if (ModernFits(test,occupied,gap))
                best := test, score := next, horizontal := dx
        }
    return best
}
ModernHit(menu,x,y,fallback) {
    global Settings, originX, originY
    if (Settings.global.modernAppearance.enabled=false || ModernCardMenu!=menu)
        return fallback
    x -= originX, y -= originY
    for _, card in ModernCards
        if (x>=card.x && y>=card.y && x<card.x+card.w && y<card.y+card.h)
            return card.index
    return fallback
}
; Intersect the center-to-card ray with its actual rectangle, then stop there.
ModernConnector(cx, cy, ringRadius, card) {
    dx := card.x+card.w/2-cx
    dy := card.y+card.h/2-cy
    length := Sqrt(dx*dx+dy*dy)
    if (length <= ringRadius)
        return false
    factor := Max(Abs(dx)/(card.w/2), Abs(dy)/(card.h/2))
    edge := 1-1/factor
    if (edge*length <= ringRadius)
        return false
    return {x1:cx+dx*ringRadius/length, y1:cy+dy*ringRadius/length, x2:cx+dx*edge, y2:cy+dy*edge}
}

ModernDrawPie(appProfile, menu, cx, cy, dist, theta, offset, clicked:=false, drawLabel:=true, indicator:=true) {
    global ModernProbe, ModernHighlight, originX, originY, Width, Height
    count := menu.functions.Length()-1
    scale := Mon.pieDPIScale
    radius := menu.radius*scale
    ringRadius := radius+menu.thickness*scale
    region := ModernRegion(count, radius, dist, theta, offset, indicator)
    multi := menu.studioRings.enabled
    if (multi)
        region := P6Region(menu,dist,theta,offset,scale)
    if (multi)
        P6Observe(region,dist,theta,scale)
    ClearDrawGDIP()
    Gdip_SetSmoothingMode(G, 4)
    cfg := menu.studioAppearance
    if (!IsObject(cfg))
        cfg := {fill:0xf520242a,selectedFill:0xf521252e,accent:0xff4748c3,text:0xffedf0f4,highlightAlpha:31,lineGlow:true,radius:8,height:44}
    emphasis := cfg.HasKey("highlightAlpha") ? cfg.highlightAlpha : 255
    lightweight := (Settings.global.modernAppearance.lightweightOverlay = 1 || Settings.global.modernAppearance.lightweightOverlay = true)
    if (lightweight)
        emphasis := 0
    lineColor := cfg.HasKey("line") ? cfg.line : cfg.accent
    lineWidth := cfg.lineWidth ? cfg.lineWidth : 2
    ringPen := Gdip_CreatePen(cfg.accent, 2*scale)
    accentPen := Gdip_CreatePen(cfg.accent, 1.6*scale)
    linePen := Gdip_CreatePen(lineColor,lineWidth*scale)
    borderPen := Gdip_CreatePen(RadialMixRgb(cfg.fill,cfg.accent,.24)|0xff000000,scale)
    fill := Gdip_BrushCreateSolid(cfg.fill)
    selectedFill := Gdip_BrushCreateSolid(cfg.HasKey("selectedFill") ? cfg.selectedFill : cfg.accent)
    Gdip_DrawEllipse(G,ringPen,cx-ringRadius,cy-ringRadius,2*ringRadius,2*ringRadius)
    if (menu.studioCenterBack) {
        RadialDrawBackArrow(G,cx,cy,radius,scale,cfg.text,cfg.accent,region=0)
    } else {
        dot := Gdip_BrushCreateSolid((cfg.accent&0xffffff)|0x99000000)
        Gdip_FillEllipse(G,dot,cx-3*scale,cy-3*scale,6*scale,6*scale)
        Gdip_DeleteBrush(dot)
    }
    if (multi) {
        guide := Gdip_CreatePen((cfg.accent&0xffffff)|0x59000000,scale)
        DllCall("gdiplus\GdipSetPenDashStyle","Ptr",guide,"Int",1)
        for _, r in menu.studioRings.radii
            Gdip_DrawEllipse(G,guide,cx-r*scale,cy-r*scale,r*scale*2,r*scale*2)
        Gdip_DeletePen(guide)
    }
    bounds := RadialMonitorBounds(scale,Width,Height)
    fontSize := Max(12, Ceil(Settings.global.globalAppearance.fontSize*scale))
    font := Settings.global.globalAppearance.font
    distance := ringRadius+Max(64,menu.labelRadius)*scale
    if (count > 6)
        distance := Max(distance, count*32*scale)
    occupied := [{x:cx-ringRadius/2,y:cy-ringRadius/2,w:ringRadius,h:ringRadius}], labels := [], cards := [], ModernCardMenu := menu
    if (drawLabel && count > 0) {
        Loop, %count% {
            index := A_Index
            item := menu.functions[index+1]
            if (item.HasKey("visible") && !item.visible)
                continue
            text := item.label
            chevron := item.function = "submenu" && !item.params.isBack
            if (item.hotkey != "")
                text .= "  [" item.hotkey "]"
            labelSize := ModernLabelSize(G,text,font,fontSize,scale,bounds.right-bounds.left,bounds.bottom-bounds.top,cfg.height,item.icon.size,chevron)
            cardWidth := labelSize.w, cardHeight := labelSize.h
            angle := cycleRange((index-1)*(360/count)+180/count+offset)
            if (multi) {
                ring := P6Ring(item), position := 0, ringCount := 0
                for otherIndex, other in menu.functions
                    if (otherIndex>1 && P6Ring(other)=ring) {
                        ringCount += 1
                        if (otherIndex<=index+1)
                            position += 1
                    }
                distance := menu.studioRings.radii[ring+1]*scale
                angle := cycleRange((position-1)*(360/ringCount)+180/ringCount+offset)
            }
            card := ModernPlace(ModernCard(cx,cy,angle,distance,cardWidth,cardHeight,bounds),bounds,occupied,3*scale)
            card.index := index
            occupied.Push(card), cards.Push(card), labels[index] := {item:item,text:text}
        }
        ModernCards := cards
        if (!ModernProbe && dist>0)
            region := ModernHit(menu,cx+originX+Cos((theta-90)*0.01745329252)*dist,cy+originY+Sin((theta-90)*0.01745329252)*dist,region)
        for _, card in cards {
            index := card.index, item := labels[index].item, text := labels[index].text
            disabled := item.HasKey("enabled") && !item.enabled
            selected := (region = index && ModernHighlight && !disabled)
            emphasized := selected
            if (emphasized && emphasis>0)
                ModernCardHalo(G,card,cfg.accent,emphasis)
            if (selected && (lineColor>>24)>0 && (!cfg.HasKey("lineEnabled") || cfg.lineEnabled)) {
                connector := ModernConnector(cx,cy,ringRadius,card)
                if (IsObject(connector)) {
                    if (cfg.HasKey("lineSmooth") && !cfg.lineSmooth)
                        Gdip_SetSmoothingMode(G,3)
                    if (cfg.lineGlow && !lightweight) {
                        ModernGlow(G,connector,lineColor,(lineWidth+8)*scale,0.08)
                        ModernGlow(G,connector,lineColor,(lineWidth+3)*scale,0.2)
                    }
                    Gdip_DrawLine(G,linePen,connector.x1,connector.y1,connector.x2,connector.y2)
                    Gdip_SetSmoothingMode(G,4)
                }
            }
            if (emphasized) {
                dx := card.x+card.w/2-cx, dy := card.y+card.h/2-cy
                direction := DllCall("msvcrt\atan2","Double",dy,"Double",dx,"Cdecl Double")*57.295779513
                arc := Gdip_CreatePen(cfg.accent,4*scale)
                Gdip_DrawArc(G,arc,cx-ringRadius,cy-ringRadius,2*ringRadius,2*ringRadius,direction-22.5,45)
                Gdip_DeletePen(arc)
            }
            Gdip_FillRoundedRectangle(G,emphasized ? selectedFill : fill,card.x,card.y,card.w,card.h,cfg.radius*scale)
            Gdip_DrawRoundedRectangle(G,emphasized ? accentPen : borderPen,card.x,card.y,card.w,card.h,cfg.radius*scale)
            ink := disabled ? ((cfg.text&0xffffff)|0x66000000) : emphasized ? cfg.accent : cfg.text
            bitmap := ModernBitmap(item.icon.filePath)
            if (bitmap) {
                color := item.icon.tintArgb ? item.icon.tintArgb : ink
                alpha := disabled ? 0.4 : 1
                matrix := item.icon.WBOnly ? "0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|" alpha "|0|" ((color>>16)&255)/255 "|" ((color>>8)&255)/255 "|" (color&255)/255 "|0|1" : disabled ? "1|0|0|0|0|0|1|0|0|0|0|0|1|0|0|0|0|0|0.4|0|0|0|0|0|1" : 1
                iconSize := item.icon.size ? item.icon.size : 24
                Gdip_DrawImage(G,bitmap,card.x+12*scale,card.y+(card.h-iconSize*scale)/2,iconSize*scale,iconSize*scale,,,,,matrix)
            } else {
                iconPen := Gdip_CreatePen(ink,2*scale)
                ModernIcon(G,iconPen,card.x+16*scale,card.y+(card.h-16*scale)/2,scale,item.params.isBack ? "back" : item.icon.symbol!="" ? item.icon.symbol : item.function)
                Gdip_DeletePen(iconPen)
            }
            inset := (item.icon.size ? item.icon.size+18 : 42)*scale
            chevron := item.function = "submenu" && !item.params.isBack
            tail := chevron ? 24*scale : 0
            textInk := disabled ? ((cfg.text&0xffffff)|0x66000000) : cfg.text
            ; The pinned GDI+ helper probes numeric color strings as brush pointers.
            ; Pass a real brush for translucent text instead of an alpha hex string.
            textBrush := Gdip_BrushCreateSolid(textInk)
            options := "x" (card.x+inset) " y" card.y " w" (card.w-inset-12*scale-tail) " h" card.h " Left vCenter c" textBrush " r4 s" fontSize ""
            Gdip_TextToGraphics(G,text,options,font,Width,Height)
            Gdip_DeleteBrush(textBrush)
            if (chevron) {
                pen := Gdip_CreatePen(ink,1.6*scale)
                x := card.x+card.w-18*scale, y := card.y+card.h/2-5*scale
                Gdip_DrawLine(G,pen,x,y,x+5*scale,y+5*scale)
                Gdip_DrawLine(G,pen,x+5*scale,y+5*scale,x,y+10*scale)
                Gdip_DeletePen(pen)
            }
        }
    } else
        ModernCards := []
    if (!ModernProbe && (drawLabel || menu.studioCenterBack))
        ModernDrawHintBar(G,cards,labels,region,cx,cy,ringRadius,bounds,cfg,font,scale,lightweight,Width,Height,menu.studioCenterBack)
    Gdip_DeletePen(ringPen)
    Gdip_DeletePen(accentPen)
    Gdip_DeletePen(linePen)
    Gdip_DeletePen(borderPen)
    Gdip_DeleteBrush(fill)
    Gdip_DeleteBrush(selectedFill)
    if (!ModernProbe)
        EndDrawGDIP()
    return region
}

ModernActionCaption(item) {
    fn := item.function
    if (fn = "submenu")
        return item.params.isBack ? "Назад" : "Подменю"
    if (fn = "openURL")
        return "Открыть сайт"
    if (fn = "openFolder")
        return "Открыть папку"
    if (fn = "openFile")
        return "Открыть файл"
    if (fn = "sendText")
        return "Вставить текст"
    if (fn = "sendKey")
        return "Нажать клавиши"
    if (fn = "chain")
        return "Цепочка действий"
    if (fn = "textSnippet")
        return "Шаблон текста"
    if (fn = "windowLayout" || fn = "moveWindow" || fn = "resizeWindow")
        return "Окно"
    if (fn = "switchApplication" || fn = "launchApplication" || fn = "activateApplication")
        return "Приложение"
    if (fn = "launchBatch")
        return "Команда"
    if (fn = "runScript")
        return "Скрипт"
    if (fn = "mouseClick")
        return "Щелчок мыши"
    if (fn = "setVolume" || fn = "muteVolume" || fn = "mediaControl")
        return "Медиа"
    if (fn = "none" || fn = "")
        return "Без действия"
    return fn
}

RadialMonitorBounds(scale,width,height) {
    global ModernProbe, originX, originY, SubPieLocX, SubPieLocY, monitorManager
    bounds := {left:4*scale,top:4*scale,right:width-4*scale,bottom:height-4*scale}
    if (ModernProbe)
        return bounds
    for _, monitor in monitorManager.monitors {
        if (SubPieLocX >= monitor.left && SubPieLocX < monitor.right && SubPieLocY >= monitor.top && SubPieLocY < monitor.bottom) {
            bounds.left := Max(bounds.left,monitor.left-originX+4*scale)
            bounds.right := Min(bounds.right,monitor.right-originX-4*scale)
            bounds.top := Max(bounds.top,monitor.top-originY+4*scale)
            bounds.bottom := Min(bounds.bottom,monitor.bottom-originY-4*scale)
            break
        }
    }
    return bounds
}

RadialDrawBackArrow(graphics,cx,cy,radius,scale,text:=0xfff4f2ff,accent:=0xffaf9bff,hover:=false) {
    size := Min(9*scale,radius*.45)
    background := Gdip_BrushCreateSolid((accent&0xffffff)|(hover ? 0x30000000 : 0x14000000))
    halo := Min(radius*.82,22*scale)
    Gdip_FillEllipse(graphics,background,cx-halo,cy-halo,halo*2,halo*2)
    Gdip_DeleteBrush(background)
    pen := Gdip_CreatePen(text,1.8*scale)
    Gdip_DrawLine(graphics,pen,cx+size,cy,cx-size,cy)
    Gdip_DrawLine(graphics,pen,cx-size,cy,cx,cy-size)
    Gdip_DrawLine(graphics,pen,cx-size,cy,cx,cy+size)
    Gdip_DeletePen(pen)
}

RadialDrawLegacyBack(graphics,cards,cx,cy,radius,thickness,scale) {
    global Settings, Width, Height
    RadialDrawBackArrow(graphics,cx,cy,radius,scale)
    bounds := RadialMonitorBounds(scale,Width,Height)
    RadialDrawHint(graphics,cards,cx,cy,radius+thickness,bounds,Settings.global.globalAppearance.font,scale,Width,Height
        ,"Центр — назад  |  Esc — закрыть",0xeb20242a,0xff353c46,0xfff4f2ff)
}

ModernDrawHintBar(graphics,cards,labels,region,cx,cy,ringRadius,bounds,cfg,font,scale,lightweight,canvasW,canvasH,centerBack) {
    isDisabled := false
    note := centerBack ? "закрыть" : "отмена", keyCap := "Esc"
    if (region > 0 && labels.HasKey(region)) {
        item := labels[region].item
        isDisabled := item.HasKey("enabled") && !item.enabled
        lbl := item.label != "" ? item.label : "Сектор " region
        if (StrLen(lbl) > 34)
            lbl := SubStr(lbl, 1, 33) "…"
        detail := isDisabled ? "Недоступно" : ModernActionCaption(item)
        hintText := lbl " · " detail
        if (centerBack)
            note := "Центр — назад", keyCap := ""
    } else {
        hintText := centerBack ? "Центр — назад" : "Выберите сектор"
    }
    fill := RadialMixRgb(cfg.fill,cfg.accent,.07) | (lightweight ? 0xf6000000 : 0xf2000000)
    border := RadialMixRgb(cfg.fill,cfg.accent,.34)|0xff000000
    text := isDisabled && !centerBack ? ((cfg.text & 0xffffff) | 0x99000000) : cfg.text
    options := {note:note,key:keyCap,chip:RadialMixRgb(fill,cfg.accent,.20)|0xff000000,ink:cfg.text}
    RadialDrawHint(graphics,cards,cx,cy,ringRadius,bounds,font,scale,canvasW,canvasH,hintText,fill,border,text,options)
}

RadialMixRgb(base,tint,ratio) {
    rgb := 0
    for _, shift in [0,8,16] {
        first := (base>>shift)&255, second := (tint>>shift)&255
        rgb |= Round(first+(second-first)*ratio)<<shift
    }
    return rgb
}

RadialMeasureHint(graphics,value,font,size) {
    return Ceil(StrSplit(Gdip_TextToGraphics(graphics,value,"x0 y0 w10000 h1000 s" size " NoWrap",font,10000,1000,1),"|")[3])
}

RadialDrawHint(graphics,cards,cx,cy,ringRadius,bounds,font,scale,canvasW,canvasH,hintText,fill,border,text,options:="") {
    hintFont := Max(11, Ceil(12.5*scale))
    measured := RadialMeasureHint(graphics,hintText,font,hintFont)
    maxW := Max(120*scale, (bounds.right - bounds.left) - 16*scale)
    noteW := 0, keyW := 0, separation := 0
    if (IsObject(options)) {
        noteFont := Max(10,Ceil(11.5*scale))
        noteW := RadialMeasureHint(graphics,options.note,font,noteFont)
        keyW := options.key="" ? 0 : RadialMeasureHint(graphics,options.key,font,noteFont)+13*scale
        separation := noteW+keyW+(keyW ? 26 : 20)*scale
        if (maxW-separation<88*scale)
            separation := noteW := keyW := 0
    }
    hintW := Min(maxW,Max(170*scale,measured+28*scale+separation))
    hintH := Round((IsObject(options) ? 34 : 30)*scale)
    minTop := cy - ringRadius, maxBottom := cy + ringRadius
    for _, card in cards {
        if (card.y < minTop)
            minTop := card.y
        if (card.y + card.h > maxBottom)
            maxBottom := card.y + card.h
    }
    aboveY := minTop - hintH - 14*scale
    belowY := maxBottom + 14*scale
    hy := aboveY >= bounds.top + 6*scale ? aboveY : belowY
    hy := Max(bounds.top + 4*scale,Min(hy,bounds.bottom-hintH-4*scale))
    hx := Max(bounds.left + 6*scale, Min(cx - hintW/2, bounds.right - hintW - 6*scale))
    pillFill := Gdip_BrushCreateSolid(fill)
    pillBorder := Gdip_CreatePen(border,scale)
    pillText := Gdip_BrushCreateSolid(text)
    pillRadius := Min(Round(10*scale), hintH//2)
    Gdip_FillRoundedRectangle(graphics,pillFill,hx,hy,hintW,hintH,pillRadius)
    ; The legacy rounded-outline helper can leave short interior strokes when a
    ; tinted surface is translucent. On the modern bar use one shaped fill.
    if (!IsObject(options))
        Gdip_DrawRoundedRectangle(graphics,pillBorder,hx,hy,hintW,hintH,pillRadius)
    align := separation ? " Left" : " Center"
    padding := (IsObject(options) ? 13 : 10)*scale
    Gdip_TextToGraphics(graphics,hintText,"x" (hx+padding) " y" hy " w" Max(1,hintW-2*padding-separation) " h" hintH align " vCenter c" pillText " r4 s" hintFont " NoWrap",font,canvasW,canvasH)
    if (separation) {
        rightX := hx+hintW-separation-4*scale
        Gdip_DrawLine(graphics,pillBorder,rightX,hy+9*scale,rightX,hy+hintH-9*scale)
        rightX += 10*scale
        noteText := Gdip_BrushCreateSolid(options.ink)
        if (keyW) {
            keyFill := Gdip_BrushCreateSolid(options.chip)
            Gdip_FillRoundedRectangle(graphics,keyFill,rightX,hy+6*scale,keyW,hintH-12*scale,5*scale)
            Gdip_TextToGraphics(graphics,options.key,"x" rightX " y" hy " w" keyW " h" hintH " Center vCenter c" noteText " r4 s" noteFont " NoWrap",font,canvasW,canvasH)
            Gdip_DeleteBrush(keyFill)
            rightX += keyW+6*scale
        }
        Gdip_TextToGraphics(graphics,options.note,"x" rightX " y" hy " w" (noteW+3*scale) " h" hintH " Left vCenter c" noteText " r4 s" noteFont " NoWrap",font,canvasW,canvasH)
        Gdip_DeleteBrush(noteText)
    }
    Gdip_DeleteBrush(pillFill)
    Gdip_DeletePen(pillBorder)
    Gdip_DeleteBrush(pillText)
}

ModernGlow(graphics,connector,color,width,strength) {
    pen := Gdip_CreatePen((color&0xffffff)|(Floor((color>>24)*strength)<<24),width)
    Gdip_DrawLine(graphics,pen,connector.x1,connector.y1,connector.x2,connector.y2)
    Gdip_DeletePen(pen)
}
ModernCardHalo(graphics,card,accent,emphasis) {
    path := Gdip_CreatePath()
    if (!path)
        return
    try {
        Gdip_AddPathEllipse(path,card.x-card.w*0.22,card.y-card.h*0.85,card.w*1.44,card.h*2.7)
        if (DllCall("gdiplus\GdipCreatePathGradientFromPath","Ptr",path,"Ptr*",brush)!=0)
            return
        center := (accent&0xffffff)|(emphasis<<24)
        DllCall("gdiplus\GdipSetPathGradientCenterColor","Ptr",brush,"UInt",center)
        count := 1
        DllCall("gdiplus\GdipSetPathGradientSurroundColorsWithCount","Ptr",brush,"UInt*",accent&0xffffff,"Int*",count)
        Gdip_FillPath(graphics,brush,path)
    } finally {
        if (brush)
            Gdip_DeleteBrush(brush)
        Gdip_DeletePath(path)
    }
}

ModernIcon(graphics,pen,x,y,s,action) {
    if (action="back") {
        Gdip_DrawLine(graphics,pen,x+13*s,y,x+5*s,y+8*s)
        Gdip_DrawLine(graphics,pen,x+5*s,y+8*s,x+13*s,y+16*s)
    } else if (action = "openFolder") {
        Gdip_DrawRectangle(graphics,pen,x,y+4*s,17*s,12*s)
        Gdip_DrawLine(graphics,pen,x,y+4*s,x,y)
        Gdip_DrawLine(graphics,pen,x,y,x+7*s,y)
        Gdip_DrawLine(graphics,pen,x+7*s,y,x+10*s,y+4*s)
    } else if (action = "openURL") {
        Gdip_DrawEllipse(graphics,pen,x,y+5*s,11*s,10*s)
        Gdip_DrawEllipse(graphics,pen,x+7*s,y,11*s,10*s)
        Gdip_DrawLine(graphics,pen,x+6*s,y+10*s,x+12*s,y+5*s)
    } else if (action = "submenu") {
        Gdip_DrawLine(graphics,pen,x+4*s,y,x+12*s,y+8*s)
        Gdip_DrawLine(graphics,pen,x+12*s,y+8*s,x+4*s,y+16*s)
    } else {
        Gdip_DrawLine(graphics,pen,x,y,x+16*s,y)
        Gdip_DrawLine(graphics,pen,x,y+7*s,x+12*s,y+7*s)
        Gdip_DrawLine(graphics,pen,x,y+14*s,x+16*s,y+14*s)
    }
}

ModernBitmap(name) {
    global ModernImages
    if (name="" || InStr(name,":") || InStr(name,"..") || SubStr(name,1,1)="\" || SubStr(name,1,1)="/" || !RegExMatch(name,"i)\.png$"))
        return 0
    if (!ModernImages.HasKey(name)) {
        path := A_ScriptDir "\icons\" name
        ModernImages[name] := FileExist(path) ? Gdip_CreateBitmapFromFile(path) : 0
    }
    return ModernImages[name]
}
ModernClearImages() {
    global ModernImages
    for _, bitmap in ModernImages
        if (bitmap)
            Gdip_DisposeImage(bitmap)
    ModernImages := {}
}

ModernLabelSize(graphics,text,font,fontSize,scale,maxWidth,maxHeight,minHeight,iconSize:=0,chevron:=false) {
    global ModernLabelSizes
    if (!IsObject(ModernLabelSizes) || ModernLabelSizes.Count()>512)
        ModernLabelSizes := {}
    key := font "|" fontSize "|" scale "|" maxWidth "|" maxHeight "|" minHeight "|" iconSize "|" chevron "|" text
    if (ModernLabelSizes.HasKey(key))
        return ModernLabelSizes[key]
    inset := (iconSize ? iconSize+18 : 42)*scale
    measured := StrSplit(Gdip_TextToGraphics(graphics,text,"x0 y0 w100000 h10000 s" fontSize " NoWrap",font,100000,10000,1),"|")
    tail := chevron ? 24*scale : 0
    width := Min(maxWidth,Max(168*scale,Ceil(measured[3]+inset+16*scale+tail)))
    available := Max(1,width-inset-12*scale-tail)
    wrapped := StrSplit(Gdip_TextToGraphics(graphics,text,"x0 y0 w" available " h100000 s" fontSize,font,available,100000,1),"|")
    size := {w:width,h:Min(maxHeight,Max(minHeight*scale,Ceil(wrapped[4]+16*scale))),characters:wrapped[5]}
    ModernLabelSizes[key] := size
    return size
}
