global ModernImages := {}
global ModernCards := [], ModernCardMenu := ""
global ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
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
    if (Settings.global.modernAppearance.enabled=false || (IsObject(menu.studioAppearance) && menu.studioAppearance.runtimeStyle="autohotpie") || ModernCardMenu!=menu)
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
    global ModernProbe, ModernHighlight, ModernHoverProgress, ModernHoverOuterRadius, originX, originY, Width, Height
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
        cfg := {runtimeStyle:"modern",borderStyle:"glow",borderWidth:2,dialEnabled:true,coneEnabled:true,ringNodeEnabled:true,iconBadge:true,hubGlow:true,cardTintPercent:16,fill:0xf520242a,selectedFill:0xf521252e,accent:0xff7779ee,text:0xffedf0f4,highlightAlpha:31,lineGlow:true,radius:8,height:44}
    isModern := !cfg.HasKey("runtimeStyle") || cfg.runtimeStyle = "modern"
    cardStyle := cfg.HasKey("cardStyle") ? cfg.cardStyle : "classic"
    borderStyle := cfg.HasKey("borderStyle") ? cfg.borderStyle : "glow"
    borderWidth := cfg.HasKey("borderWidth") ? Max(1, Min(4, cfg.borderWidth)) : 2
    dialEnabled := cfg.HasKey("dialEnabled") ? !!cfg.dialEnabled : isModern
    coneEnabled := cfg.HasKey("coneEnabled") ? !!cfg.coneEnabled : isModern
    ringNodeEnabled := cfg.HasKey("ringNodeEnabled") ? !!cfg.ringNodeEnabled : isModern
    iconBadge := cfg.HasKey("iconBadge") ? !!cfg.iconBadge : isModern
    hubGlow := cfg.HasKey("hubGlow") ? !!cfg.hubGlow : isModern
    cardTint := cfg.HasKey("cardTintPercent") ? Max(0, Min(40, cfg.cardTintPercent)) : (isModern ? 16 : 0)
    emphasis := cfg.HasKey("highlightAlpha") ? cfg.highlightAlpha : 255
    lightweight := (Settings.global.modernAppearance.lightweightOverlay = 1 || Settings.global.modernAppearance.lightweightOverlay = true)
    if (lightweight)
        emphasis := 0
    lineColor := cfg.HasKey("line") ? cfg.line : cfg.accent
    lineWidth := cfg.lineWidth ? cfg.lineWidth : 2
    ringPen := Gdip_CreatePen(cfg.accent, 2*scale)
    accentPen := Gdip_CreatePen(cfg.accent, (isModern ? borderWidth : 1.6)*scale)
    linePen := Gdip_CreatePen(lineColor,lineWidth*scale)
    borderPen := Gdip_CreatePen(RadialMixRgb(cfg.fill,cfg.accent,.24)|0xff000000,scale)
    fill := Gdip_BrushCreateSolid(cfg.fill)
    selFillArgb := cfg.HasKey("selectedFill") ? cfg.selectedFill : cfg.accent
    if (isModern && cardTint > 0)
        selFillArgb := (selFillArgb & 0xff000000) | RadialMixRgb(selFillArgb, cfg.accent, cardTint/100.0)
    selectedFill := Gdip_BrushCreateSolid(selFillArgb)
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
            extraIcon := (isModern && iconBadge) ? 6 : 0
            labelSize := ModernLabelSize(G,text,font,fontSize,scale,bounds.right-bounds.left,bounds.bottom-bounds.top,cfg.height,(item.icon.size ? item.icon.size : 24)+extraIcon,chevron)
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
    } else
        ModernCards := []
    hubOuter := isModern ? ringRadius + 3*scale : ringRadius
    dialRadius := Max(hubOuter+8*scale, (multi ? menu.studioRings.radii[1]*scale : distance)*0.78)
    if (isModern) {
        for _, card in cards {
            conn := ModernConnector(cx,cy,ringRadius,card)
            if (IsObject(conn)) {
                cLen := Sqrt((conn.x2-cx)**2 + (conn.y2-cy)**2)
                if (cLen - 7*scale < dialRadius)
                    dialRadius := cLen - 7*scale
            }
        }
        dialRadius := Max(hubOuter+7*scale, dialRadius)
        if (hubGlow && !lightweight)
            ModernHubGlow(G, cx, cy, Max(dialRadius*1.45, ringRadius*2.5), cfg.accent)
        if (dialEnabled)
            ModernDrawDial(G, cx, cy, hubOuter, dialRadius, cards, labels, region, ModernHighlight, cfg.accent, coneEnabled && !lightweight, scale)
        else if (coneEnabled && !lightweight && region > 0) {
            for _, card in cards {
                if (card.index = region) {
                    item := labels[card.index].item
                    if (!(item.HasKey("enabled") && !item.enabled) && ModernHighlight)
                        ModernDrawCone(G, cx, cy, Max(dialRadius, ringRadius*2.2), card, cfg.accent)
                }
            }
        }
        ModernDrawHub(G, cx, cy, ringRadius, cfg.fill, cfg.accent, scale)
    } else {
        Gdip_DrawEllipse(G,ringPen,cx-ringRadius,cy-ringRadius,2*ringRadius,2*ringRadius)
    }
    if (menu.studioCenterBack) {
        RadialDrawBackArrow(G,cx,cy,radius,scale,cfg.text,cfg.accent,region=0)
    } else if (isModern) {
        ModernDrawPieEmblem(G, cx, cy, ringRadius, cfg.text, scale)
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
    if (drawLabel && count > 0) {
        for _, card in cards {
            index := card.index, item := labels[index].item, text := labels[index].text
            disabled := item.HasKey("enabled") && !item.enabled
            selected := (region = index && ModernHighlight && !disabled)
            emphasized := selected
            hasOwnColor := ModernParseHexColor(item.cardColor, ownArgb)
            cardAccent := hasOwnColor ? ownArgb : cfg.accent
            cardLineColor := hasOwnColor ? ((lineColor & 0xff000000) | (ownArgb & 0xffffff)) : lineColor
            if (emphasized) {
                if (isModern && borderStyle = "double" && !lightweight) {
                    dblPen := Gdip_CreatePen((cardAccent&0xffffff)|0x78000000, 1.4*scale)
                    Gdip_DrawRoundedRectangle(G, dblPen, card.x-4*scale, card.y-4*scale, card.w+8*scale, card.h+8*scale, (cfg.radius+4)*scale)
                    Gdip_DeletePen(dblPen)
                } else if (emphasis > 0 && (!isModern || borderStyle = "glow")) {
                    ModernCardHalo(G,card,cardAccent,emphasis)
                }
            }
            if (selected && (cardLineColor>>24)>0 && (!cfg.HasKey("lineEnabled") || cfg.lineEnabled)) {
                connector := ModernConnector(cx,cy,hubOuter,card)
                if (IsObject(connector)) {
                    if (cfg.HasKey("lineSmooth") && !cfg.lineSmooth)
                        Gdip_SetSmoothingMode(G,3)
                    if (cfg.lineGlow && !lightweight) {
                        ModernGlow(G,connector,cardLineColor,(lineWidth+8)*scale,0.08)
                        ModernGlow(G,connector,cardLineColor,(lineWidth+3)*scale,0.2)
                    }
                    cLinePen := hasOwnColor ? Gdip_CreatePen(cardLineColor, lineWidth*scale) : linePen
                    Gdip_DrawLine(G,cLinePen,connector.x1,connector.y1,connector.x2,connector.y2)
                    if (hasOwnColor)
                        Gdip_DeletePen(cLinePen)
                    Gdip_SetSmoothingMode(G,4)
                    if (isModern && ringNodeEnabled && dialEnabled)
                        ModernDrawRingNode(G, cx, cy, dialRadius, card, cardLineColor, cfg.fill, scale)
                }
            }
            if (emphasized) {
                dx := card.x+card.w/2-cx, dy := card.y+card.h/2-cy
                direction := DllCall("msvcrt\atan2","Double",dy,"Double",dx,"Cdecl Double")*57.295779513
                arc := Gdip_CreatePen(cardAccent,4*scale)
                DllCall("gdiplus\GdipSetPenStartCap","Ptr",arc,"Int",2)
                DllCall("gdiplus\GdipSetPenEndCap","Ptr",arc,"Int",2)
                Gdip_DrawArc(G,arc,cx-hubOuter,cy-hubOuter,2*hubOuter,2*hubOuter,direction-22.5,45)
                Gdip_DeletePen(arc)
                if (!ModernProbe && ModernHoverProgress > 0.01) {
                    prog := Max(0.0, Min(1.0, ModernHoverProgress))
                    if (ModernHoverOuterRadius > hubOuter+10*scale) {
                        outerPen := Gdip_CreatePen((cardAccent&0xffffff)|0x38000000, 1.2*scale)
                        DllCall("gdiplus\GdipSetPenDashStyle","Ptr",outerPen,"Int",1)
                        Gdip_DrawEllipse(G,outerPen,cx-ModernHoverOuterRadius,cy-ModernHoverOuterRadius,2*ModernHoverOuterRadius,2*ModernHoverOuterRadius)
                        Gdip_DeletePen(outerPen)
                    }
                    tRad := hubOuter + 6*scale
                    sweep := Max(14, 360*prog)
                    if (!lightweight) {
                        tGlow := Gdip_CreatePen((cardAccent&0xffffff)|0x38000000, 7*scale)
                        DllCall("gdiplus\GdipSetPenStartCap","Ptr",tGlow,"Int",2)
                        DllCall("gdiplus\GdipSetPenEndCap","Ptr",tGlow,"Int",2)
                        Gdip_DrawArc(G,tGlow,cx-tRad,cy-tRad,2*tRad,2*tRad,direction-sweep/2,sweep)
                        Gdip_DeletePen(tGlow)
                    }
                    tPen := Gdip_CreatePen(cardAccent, 3.2*scale)
                    DllCall("gdiplus\GdipSetPenStartCap","Ptr",tPen,"Int",2)
                    DllCall("gdiplus\GdipSetPenEndCap","Ptr",tPen,"Int",2)
                    Gdip_DrawArc(G,tPen,cx-tRad,cy-tRad,2*tRad,2*tRad,direction-sweep/2,sweep)
                    Gdip_DeletePen(tPen)
                }
            }
            cardTextColor := ModernDrawCardSurface(G, card, cfg.radius*scale, cardStyle, cfg.fill, selFillArgb, cardAccent, cfg.text, hasOwnColor, isModern, cardTint, emphasized, borderWidth, scale)
            ink := disabled ? ((cardTextColor&0xffffff)|0x66000000) : (cardStyle = "tinted" ? cardTextColor : (emphasized ? cardAccent : cardTextColor))
            iconSize := item.icon.size ? item.icon.size : 24
            if (isModern && iconBadge) {
                iconDim := Max(14, Min(22, iconSize))*scale
                badgeSz := Max(22*scale, iconDim+10*scale)
                bx := card.x + 10*scale
                by := card.y + (card.h - badgeSz)/2
                bFill := Gdip_BrushCreateSolid(RadialMixRgb(cfg.fill, cardAccent, emphasized ? 0.32 : 0.18) | 0xff000000)
                bPen := Gdip_CreatePen(RadialMixRgb(cfg.fill, cardAccent, emphasized ? 0.58 : 0.28) | 0xff000000, scale)
                bRad := Max(3*scale, Min(10*scale, cfg.radius*0.75*scale))
                Gdip_FillRoundedRectangle(G, bFill, bx, by, badgeSz, badgeSz, bRad)
                Gdip_DrawRoundedRectangle(G, bPen, bx, by, badgeSz, badgeSz, bRad)
                Gdip_DeleteBrush(bFill)
                Gdip_DeletePen(bPen)
                bitmap := ModernBitmap(item.icon.filePath)
                ix := bx + (badgeSz - iconDim)/2
                iy := by + (badgeSz - iconDim)/2
                if (bitmap) {
                    color := item.icon.tintArgb ? item.icon.tintArgb : ink
                    alpha := disabled ? 0.4 : 1
                    matrix := item.icon.WBOnly ? "0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|" alpha "|0|" ((color>>16)&255)/255 "|" ((color>>8)&255)/255 "|" (color&255)/255 "|0|1" : disabled ? "1|0|0|0|0|0|1|0|0|0|0|0|1|0|0|0|0|0|0.4|0|0|0|0|0|1" : 1
                    Gdip_DrawImage(G,bitmap,ix,iy,iconDim,iconDim,,,,,matrix)
                } else {
                    iconPen := Gdip_CreatePen(ink,1.8*scale)
                    ModernIcon(G,iconPen,ix,iy,iconDim/18,item.params.isBack ? "back" : item.icon.symbol!="" ? item.icon.symbol : item.function)
                    Gdip_DeletePen(iconPen)
                }
                inset := 10*scale + badgeSz + 9*scale
            } else {
                bitmap := ModernBitmap(item.icon.filePath)
                if (bitmap) {
                    color := item.icon.tintArgb ? item.icon.tintArgb : ink
                    alpha := disabled ? 0.4 : 1
                    matrix := item.icon.WBOnly ? "0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|" alpha "|0|" ((color>>16)&255)/255 "|" ((color>>8)&255)/255 "|" (color&255)/255 "|0|1" : disabled ? "1|0|0|0|0|0|1|0|0|0|0|0|1|0|0|0|0|0|0.4|0|0|0|0|0|1" : 1
                    Gdip_DrawImage(G,bitmap,card.x+12*scale,card.y+(card.h-iconSize*scale)/2,iconSize*scale,iconSize*scale,,,,,matrix)
                } else {
                    iconPen := Gdip_CreatePen(ink,2*scale)
                    ModernIcon(G,iconPen,card.x+16*scale,card.y+(card.h-16*scale)/2,scale,item.params.isBack ? "back" : item.icon.symbol!="" ? item.icon.symbol : item.function)
                    Gdip_DeletePen(iconPen)
                }
                inset := (item.icon.size ? item.icon.size+18 : 42)*scale
            }
            chevron := item.function = "submenu" && !item.params.isBack
            tail := chevron ? 24*scale : 0
            textInk := disabled ? ((cardTextColor&0xffffff)|0x66000000) : cardTextColor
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
    }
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

ModernParseHexColor(hex, ByRef argb) {
    if (StrLen(hex) != 7 || SubStr(hex, 1, 1) != "#")
        return false
    val := 0
    Loop, 6 {
        ch := SubStr(hex, A_Index + 1, 1)
        pos := InStr("0123456789ABCDEF", ch, false)
        if (!pos)
            return false
        val := (val << 4) | (pos - 1)
    }
    argb := 0xff000000 | val
    return true
}

ModernLuminance(rgb) {
    local lr, lg, lb
    lr := ((rgb >> 16) & 255) / 255.0
    lg := ((rgb >> 8) & 255) / 255.0
    lb := (rgb & 255) / 255.0
    return 0.2126*lr + 0.7152*lg + 0.0722*lb
}

ModernDrawCardSurface(graphics, card, rad, cardStyle, baseFillArgb, selFillArgb, cardAccent, defaultText, hasOwnColor, isModern, cardTint, emphasized, borderWidth, scale) {
    alpha := emphasized ? ((selFillArgb >> 24) & 255) : ((baseFillArgb >> 24) & 255)
    baseRgb := baseFillArgb & 0xffffff
    accRgb := cardAccent & 0xffffff
    textOut := defaultText
    if (cardStyle = "glass") {
        topA := Max(24, Min(235, Round(alpha * (emphasized ? 0.78 : 0.64) + 26)))
        botA := Max(20, Min(225, Round(alpha * (emphasized ? 0.56 : 0.44) + 10)))
        cTopRgb := RadialMixRgb(RadialMixRgb(baseRgb, accRgb, emphasized ? 0.30 : (hasOwnColor ? 0.24 : 0.10)), 0xffffff, emphasized ? 0.26 : 0.20)
        cBotRgb := RadialMixRgb(baseRgb, accRgb, emphasized ? 0.24 : (hasOwnColor ? 0.18 : 0.07))
        gradBrush := Gdip_CreateLineBrushFromRect(card.x, card.y, card.w, card.h, (topA<<24)|cTopRgb, (botA<<24)|cBotRgb, 1, 1)
        if (gradBrush) {
            Gdip_FillRoundedRectangle(graphics, gradBrush, card.x, card.y, card.w, card.h, rad)
            Gdip_DeleteBrush(gradBrush)
        }
        ; Glossy specular glass rim (Glass Dock look)
        rimColor := emphasized ? (0xf0000000 | accRgb) : (hasOwnColor ? (0xb8000000 | accRgb) : 0x88ffffff)
        rimPen := Gdip_CreatePen(rimColor, (emphasized ? Max(1.4, borderWidth) : 1.25)*scale)
        Gdip_DrawRoundedRectangle(graphics, rimPen, card.x, card.y, card.w, card.h, rad)
        Gdip_DeletePen(rimPen)
        sheenPen := Gdip_CreatePen(0x52ffffff, 1.0*scale)
        sheenInset := Max(rad*0.7, 6*scale)
        if (card.w > sheenInset*2 + 4)
            Gdip_DrawLine(graphics, sheenPen, card.x+sheenInset, card.y+1.2*scale, card.x+card.w-sheenInset, card.y+1.2*scale)
        Gdip_DeletePen(sheenPen)
        return textOut
    }
    if (cardStyle = "tinted") {
        fillRgb := RadialMixRgb(baseRgb, accRgb, emphasized ? 0.86 : (hasOwnColor ? 0.74 : 0.64))
        cTop := RadialMixRgb(fillRgb, 0xffffff, emphasized ? 0.14 : 0.08)
        cBot := RadialMixRgb(fillRgb, 0x000000, 0.12)
        a := Max(30, Min(255, alpha))
        gradBrush := Gdip_CreateLineBrushFromRect(card.x, card.y, card.w, card.h, (a<<24)|cTop, (a<<24)|cBot, 1, 1)
        if (gradBrush) {
            Gdip_FillRoundedRectangle(graphics, gradBrush, card.x, card.y, card.w, card.h, rad)
            Gdip_DeleteBrush(gradBrush)
        }
        rimRgb := RadialMixRgb(accRgb, 0xffffff, emphasized ? 0.58 : 0.24)
        rimPen := Gdip_CreatePen(0xff000000 | rimRgb, (emphasized ? borderWidth : 1)*scale)
        Gdip_DrawRoundedRectangle(graphics, rimPen, card.x, card.y, card.w, card.h, rad)
        Gdip_DeletePen(rimPen)
        return ModernLuminance(fillRgb) > 0.56 ? 0xff141820 : 0xffffffff
    }
    if (cardStyle = "transparent") {
        a := Max(0, Min(130, Round((alpha/255.0) * (emphasized ? 96 : (hasOwnColor ? 48 : 26)))))
        fillRgb := (emphasized || hasOwnColor) ? RadialMixRgb(baseRgb, accRgb, emphasized ? 0.45 : 0.35) : baseRgb
        b := Gdip_BrushCreateSolid((a<<24) | fillRgb)
        Gdip_FillRoundedRectangle(graphics, b, card.x, card.y, card.w, card.h, rad)
        Gdip_DeleteBrush(b)
        bA := emphasized ? 255 : (hasOwnColor ? 185 : 115)
        p := Gdip_CreatePen((bA<<24) | accRgb, (emphasized ? borderWidth : 1.1)*scale)
        Gdip_DrawRoundedRectangle(graphics, p, card.x, card.y, card.w, card.h, rad)
        Gdip_DeletePen(p)
        return textOut
    }
    ; Classic surface
    fillRgb := baseRgb
    if (emphasized && isModern && cardTint > 0)
        fillRgb := RadialMixRgb(baseRgb, accRgb, cardTint/100.0)
    else if (hasOwnColor)
        fillRgb := RadialMixRgb(baseRgb, accRgb, emphasized ? 0.26 : 0.14)
    b := Gdip_BrushCreateSolid((alpha<<24) | fillRgb)
    Gdip_FillRoundedRectangle(graphics, b, card.x, card.y, card.w, card.h, rad)
    Gdip_DeleteBrush(b)
    bRgb := emphasized ? accRgb : (hasOwnColor ? RadialMixRgb(baseRgb, accRgb, 0.58) : (isModern ? RadialMixRgb(baseRgb, accRgb, 0.24) : 0x353c46))
    p := Gdip_CreatePen(0xff000000 | bRgb, (emphasized ? (isModern ? borderWidth : 1.6) : 1)*scale)
    Gdip_DrawRoundedRectangle(graphics, p, card.x, card.y, card.w, card.h, rad)
    Gdip_DeletePen(p)
    return textOut
}

ModernHubGlow(graphics, cx, cy, glowR, accent) {
    path := Gdip_CreatePath()
    if (!path)
        return
    try {
        Gdip_AddPathEllipse(path, cx-glowR, cy-glowR, glowR*2, glowR*2)
        if (DllCall("gdiplus\GdipCreatePathGradientFromPath","Ptr",path,"Ptr*",brush)!=0)
            return
        center := (accent&0xffffff)|0x2e000000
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

ModernDrawHub(graphics, cx, cy, hubR, fillArgb, accent, scale) {
    outerR := hubR + 3*scale
    bgBrush := Gdip_BrushCreateSolid((fillArgb&0xffffff)|0xe8000000)
    outerPen := Gdip_CreatePen((accent&0xffffff)|0x5f000000, scale)
    Gdip_FillEllipse(graphics, bgBrush, cx-outerR, cy-outerR, outerR*2, outerR*2)
    Gdip_DrawEllipse(graphics, outerPen, cx-outerR, cy-outerR, outerR*2, outerR*2)
    Gdip_DeleteBrush(bgBrush)
    Gdip_DeletePen(outerPen)
    innerBrush := Gdip_BrushCreateSolid((accent&0xffffff)|0x22000000)
    innerPen := Gdip_CreatePen((accent&0xffffff)|0xb9000000, 1.4*scale)
    Gdip_FillEllipse(graphics, innerBrush, cx-hubR, cy-hubR, hubR*2, hubR*2)
    Gdip_DrawEllipse(graphics, innerPen, cx-hubR, cy-hubR, hubR*2, hubR*2)
    Gdip_DeleteBrush(innerBrush)
    Gdip_DeletePen(innerPen)
}

ModernDrawPieEmblem(graphics, cx, cy, hubR, textArgb, scale) {
    r := Max(6*scale, Min(11*scale, hubR*0.42))
    pen := Gdip_CreatePen((textArgb&0xffffff)|0xdc000000, 1.5*scale)
    Gdip_DrawArc(graphics, pen, cx-r, cy-r, r*2, r*2, 0, 270)
    Gdip_DrawLine(graphics, pen, cx, cy-r, cx, cy)
    Gdip_DrawLine(graphics, pen, cx, cy, cx+r, cy)
    Gdip_DrawArc(graphics, pen, cx-r+2*scale, cy-r-2*scale, r*2, r*2, 270, 90)
    Gdip_DeletePen(pen)
}

ModernDrawCone(graphics, cx, cy, coneLen, card, accent) {
    dx := card.x+card.w/2-cx, dy := card.y+card.h/2-cy
    ang := DllCall("msvcrt\atan2","Double",dy,"Double",dx,"Cdecl Double")
    ex := cx + Cos(ang)*coneLen, ey := cy + Sin(ang)*coneLen
    p1x := cx + Cos(ang-0.34)*coneLen, p1y := cy + Sin(ang-0.34)*coneLen
    p2x := cx + Cos(ang+0.34)*coneLen, p2y := cy + Sin(ang+0.34)*coneLen
    brush := Gdip_CreateLineBrush(cx, cy, ex, ey, (accent&0xffffff)|0x44000000, accent&0xffffff, 1)
    if (brush) {
        Gdip_FillPolygon(graphics, brush, cx "," cy "|" p1x "," p1y "|" p2x "," p2y)
        Gdip_DeleteBrush(brush)
    }
}

ModernDrawDial(graphics, cx, cy, hubOuter, dialR, cards, labels, region, highlight, accent, drawCone, scale) {
    dashPen := Gdip_CreatePen((accent&0xffffff)|0x34000000, scale)
    DllCall("gdiplus\GdipSetPenDashStyle","Ptr",dashPen,"Int",1)
    for _, mult in [0.67, 1.18] {
        r := dialR * mult
        Gdip_DrawEllipse(graphics, dashPen, cx-r, cy-r, r*2, r*2)
    }
    mainPen := Gdip_CreatePen((accent&0xffffff)|0x3a000000, scale)
    Gdip_DrawEllipse(graphics, mainPen, cx-dialR, cy-dialR, dialR*2, dialR*2)
    Gdip_DeletePen(mainPen)
    tickPen := Gdip_CreatePen((accent&0xffffff)|0x5c000000, 0.9*scale)
    Loop, 120 {
        i := A_Index - 1
        a := i * 3.1415926535 / 60
        tLen := Mod(i, 5) = 0 ? 6*scale : 2*scale
        cosA := Cos(a), sinA := Sin(a)
        Gdip_DrawLine(graphics, tickPen, cx+cosA*dialR, cy+sinA*dialR, cx+cosA*(dialR-tLen), cy+sinA*(dialR-tLen))
    }
    Gdip_DeletePen(tickPen)
    for _, card in cards {
        item := labels[card.index].item
        disabled := item.HasKey("enabled") && !item.enabled
        active := (region = card.index && highlight && !disabled)
        if (active) {
            if (drawCone)
                ModernDrawCone(graphics, cx, cy, dialR*1.22, card, accent)
        } else {
            conn := ModernConnector(cx, cy, hubOuter, card)
            if (IsObject(conn))
                Gdip_DrawLine(graphics, dashPen, conn.x1, conn.y1, conn.x2, conn.y2)
        }
    }
    Gdip_DeletePen(dashPen)
}

ModernDrawRingNode(graphics, cx, cy, dialR, card, lineColor, fillArgb, scale) {
    dx := card.x+card.w/2-cx, dy := card.y+card.h/2-cy
    ang := DllCall("msvcrt\atan2","Double",dy,"Double",dx,"Cdecl Double")
    px := cx + Cos(ang)*dialR, py := cy + Sin(ang)*dialR
    r := 4.2*scale
    dotBrush := Gdip_BrushCreateSolid(lineColor)
    ringPen := Gdip_CreatePen((fillArgb&0xffffff)|0xff000000, 2*scale)
    Gdip_FillEllipse(graphics, dotBrush, px-r, py-r, r*2, r*2)
    Gdip_DrawEllipse(graphics, ringPen, px-r, py-r, r*2, r*2)
    Gdip_DeleteBrush(dotBrush)
    Gdip_DeletePen(ringPen)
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

ModernRunPieMenu(p_activeProfile, index, activePieNum:=1, forcedTriggerKey:="", forcedTriggerMode:="") {
    global
    openedAt := A_TickCount
    p_activeProfile := P6Snapshot(p_activeProfile)
    activePieKey := p_activeProfile.pieKeys[index]
    act := activePieKey.activationMode
    tMode := forcedTriggerMode != "" ? forcedTriggerMode : (IsObject(act) && act.triggerMode != "" ? act.triggerMode : (act.submenuMode <= 2 ? "hold" : "oneshot"))
    sMode := IsObject(act) && act.selectionMode != "" ? act.selectionMode : (act.submenuMode = 4 ? "click" : "hover")
    if (act.openMenuInCenter) {
        p3_dimensions := mouseToCenterScreen(!act.decoupleMouse)
        PieOpenLocX := p3_dimensions[1], PieOpenLocY := p3_dimensions[2]
        SubPieLocX := p3_dimensions[1], SubPieLocY := p3_dimensions[2]
    } else {
        MouseGetPos, PieOpenLocX, PieOpenLocY
        SubPieLocX := PieOpenLocX, SubPieLocY := PieOpenLocY
    }
    P4.openX := PieOpenLocX, P4.openY := PieOpenLocY
    WinGetTitle, openWinTitle, % "ahk_id " P4.window
    P4.openTitle := openWinTitle
    returnPointer := (IsObject(Settings.global.modernAppearance) && Settings.global.modernAppearance.returnPointer = true) || (IsObject(act) && act.returnPointer = true)
    rmbBack := !(IsObject(Settings.global.modernAppearance) && Settings.global.modernAppearance.rmbBack = false)
    RButtonPressed_LastState := false
    rawTrigger := forcedTriggerKey != "" ? forcedTriggerKey : activePieKey.hotkey
    pieHotkey := removeCharacters(rawTrigger, "!^+#~$*")
    ActivePieNumber := activePieNum
    menuParents := []
    activePie := activePieKey.pieMenus[ActivePieNumber]
    activePie.studioCenterBack := false
    P6ObserveMenu(ActivePieNumber, activePie, false)
    getActiveMonitorDPI()
    getBitmapPadding(activePie)
    SetUpGDIP(PieOpenLocX-BitmapPadding[1], PieOpenLocY-BitmapPadding[2], 2*BitmapPadding[1], 2*BitmapPadding[2])
    StartDrawGDIP()
    LButtonPressed := false, LButtonPressed_LastState := false
    pieKeyReleased := !GetKeyState(pieHotkey, "P")
    pieKeyAction := act.pieKeyAction != "" ? act.pieKeyAction : "Exit Menu"
    sliceHotkeyPressed := false, PieMenuRanWithMod := true
    pieRegion := 0, fPieRegion := 0
    ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
    P4.dismissRequested := false
    pieLabelShown := false
    if (activePieKey.labelDelay = 0)
        showLabel := true
    else {
        showLabel := false
        pieOpenTime := A_TickCount
    }
    stageOpenTick := A_TickCount
    drawPie(activePieKey, activePie, BitmapPadding[1], BitmapPadding[2], 0, 0, activePie.pieAngle, false, showLabel, sMode="hover")
    P4.openMs := A_TickCount-openedAt
    Phase4WriteDiagnostics()
    mouse := getMouseTransformProperties(true, act.decoupleMouse && !activePie.studioRings.enabled)
    loadSliceHotkeys(activePie, true)
    dismissedBySecondPress := false
    loop {
        Sleep, 5
        sliceHotkeyPressed := false
        updatePie := false
        if (P4.dismissRequested) {
            P4.dismissRequested := false
            exitPieMenu(activePie)
            ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
            return false
        }
        keyDown := pieHotkey != "" ? GetKeyState(pieHotkey, "P") : false
        if (!keyDown)
            pieKeyReleased := true
        if (tMode = "hold" && !keyDown) {
            exitPieMenu(activePie)
            ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
            return false
        }
        if ((tMode = "toggle" || (tMode = "oneshot" && pieKeyAction = "Exit Menu")) && pieKeyReleased && keyDown) {
            dismissedBySecondPress := true
            exitPieMenu(activePie)
            ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
            loop {
                Sleep, 5
                if (!GetKeyState(pieHotkey, "P"))
                    break
            }
            if (tMode = "toggle" && forcedTriggerKey != "")
                Phase4Manual(0)
            return false
        }
        if (!showLabel && (A_TickCount - pieOpenTime) > activePieKey.labelDelay*1000) {
            showLabel := true
            pieLabelShown := true
        }
        if (!LButtonPressed)
            mouse := getMouseTransformProperties(false, act.decoupleMouse && !activePie.studioRings.enabled)
        if ((act.escapeRadius.enable && mouse.distance > act.escapeRadius.radius) || (Settings.global.enableEscapeKeyMenuCancel && GetKeyState("Esc", "P"))) {
            exitPieMenu(activePie)
            ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
            loop {
                Sleep, 5
                if (!GetKeyState(pieHotkey, "P"))
                    break
            }
            return false
        }
        scale := Mon.pieDPIScale
        selectionRadius := activePie.radius * scale
        ringRadius := selectionRadius + activePie.thickness * scale
        sliceCount := activePie.functions.Length() - 1
        baseDist := ringRadius + Max(64, activePie.labelRadius) * scale
        if (sliceCount > 6)
            baseDist := Max(baseDist, sliceCount * 32 * scale)
        outerTriggerRadius := Max(ringRadius + 56 * scale, baseDist * 0.92)
        if (mouse.distance < selectionRadius)
            pieRegion := 0
        else
            pieRegion := ModernHit(activePie, mouse.x, mouse.y, P6Region(activePie, mouse.distance, mouse.theta, activePie.pieAngle, scale))
        if (hasValue(PressedSliceHotkeyName, ActivePieSliceHotkeyArray)) {
            for k3, func in activePie.functions {
                if (PressedSliceHotkeyName == func.hotkey) {
                    PressedSliceHotkeyName := ""
                    pieRegion := k3 - 1
                    if (func.function == "submenu")
                        updatePie := true
                    else
                        sliceHotkeyPressed := true
                    break
                }
            }
        }
        PressedSliceHotkeyName := ""
        if (GetKeyState("LButton","P") || (tMode = "oneshot" && pieKeyAction = "Select" && keyDown && pieKeyReleased))
            LButtonPressed := true
        else
            LButtonPressed := false
        centerBack := menuParents.Length() && !sliceHotkeyPressed && !updatePie && P6TakeCenterBack()
        rDown := GetKeyState("RButton","P")
        rReleased := (RButtonPressed_LastState && !rDown)
        RButtonPressed_LastState := rDown
        if (rmbBack && rReleased) {
            if (menuParents.Length()) {
                centerBack := true
            } else {
                exitPieMenu(activePie)
                ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
                return false
            }
        }
        if (centerBack) {
            updatePie := true
            LButtonPressed_LastState := false
            pieRegion := 0
            mouse.distance := 0
        }
        clickReleased := (LButtonPressed_LastState && !LButtonPressed && !centerBack)
        hoverTrigger := false
        newProgress := 0.0
        guardPassed := (A_TickCount - stageOpenTick) >= 65
        if (sMode = "hover" && pieRegion > 0 && mouse.distance > selectionRadius && guardPassed && !centerBack) {
            hoverTrigger := true
        } else if (sMode = "hoverFurther" && pieRegion > 0 && mouse.distance > selectionRadius && !centerBack) {
            span := Max(18 * scale, outerTriggerRadius - selectionRadius)
            newProgress := Max(0.0, Min(1.0, (mouse.distance - selectionRadius) / span))
            ModernHoverOuterRadius := outerTriggerRadius
            if (newProgress >= 1.0 && guardPassed)
                hoverTrigger := true
        } else {
            ModernHoverOuterRadius := 0
        }
        chosen := P6Selected(activePie, pieRegion, mouse.distance, scale)
        chosenDisabled := chosen.HasKey("enabled") && !chosen.enabled
        chosenHidden := chosen.HasKey("visible") && !chosen.visible
        if ((hoverTrigger || clickReleased || sliceHotkeyPressed) && pieRegion > 0 && !chosenDisabled && !chosenHidden) {
            if (chosen.function == "submenu") {
                updatePie := true
            } else {
                StartDrawGDIP()
                ClearDrawGDIP()
                EndDrawGDIP()
                loadSliceHotkeys(activePie, false)
                ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
                if (returnPointer)
                    DllCall("SetCursorPos", "Int", PieOpenLocX, "Int", PieOpenLocY)
                return chosen
            }
        }
        if (clickReleased && pieRegion = 0 && !menuParents.Length()) {
            exitPieMenu(activePie)
            ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
            return false
        }
        progressChanged := Abs(newProgress - ModernHoverProgress) >= 0.04 || (newProgress = 0.0 && ModernHoverProgress != 0.0)
        if (pieRegion != fPieRegion || LButtonPressed_LastState != LButtonPressed || pieLabelShown || updatePie || progressChanged) {
            pieLabelShown := false
            ModernHoverProgress := newProgress
            if (updatePie && (centerBack || chosen.function == "submenu")) {
                loadSliceHotkeys(activePie, false)
                ActivePieNumber := P6MenuDestination(ActivePieNumber, chosen, menuParents, centerBack)
                activePie := activePieKey.pieMenus[ActivePieNumber]
                activePie.studioCenterBack := menuParents.Length() > 0
                P6ObserveMenu(ActivePieNumber, activePie, centerBack)
                getBitmapPadding(activePie)
                loadSliceHotkeys(activePie, true)
                if (!centerBack) {
                    if (hoverTrigger) {
                        extendedPos := extendAlongAngle([mouse.x, mouse.y], mouse.theta, (activePie.radius * 0.9) * scale)
                        SubPieLocX := extendedPos[1], SubPieLocY := extendedPos[2]
                    } else {
                        SubPieLocX := mouse.x, SubPieLocY := mouse.y
                    }
                }
                mouse.distance := 0
                pieRegion := 0, fPieRegion := -1
                ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
                stageOpenTick := A_TickCount
                StartDrawGDIP()
                ClearDrawGDIP()
                EndDrawGDIP()
                SetUpGDIP(SubPieLocX-BitmapPadding[1], SubPieLocY-BitmapPadding[2], 2*BitmapPadding[1], 2*BitmapPadding[2])
            }
            StartDrawGDIP()
            fPieRegion := drawPie(activePieKey, activePie, BitmapPadding[1], BitmapPadding[2], mouse.distance, mouse.theta, activePie.pieAngle, LButtonPressed, showLabel, sMode="hover")
        }
        LButtonPressed_LastState := LButtonPressed
    }
    StartDrawGDIP()
    ClearDrawGDIP()
    EndDrawGDIP()
    loadSliceHotkeys(activePie, false)
    ModernHoverProgress := 0.0, ModernHoverOuterRadius := 0
    return false
}
