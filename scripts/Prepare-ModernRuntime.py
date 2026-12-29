"""Pinned upstream + explicit rendering overrides. Never edits the reference checkout."""
from pathlib import Path
import shutil, hashlib, json, re, subprocess, sys
phase4 = "--phase4" in sys.argv
root=Path(__file__).resolve().parent.parent
source=root/'upstream/src'
assert subprocess.check_output(['git','-C',str(root/'upstream'),'rev-parse','HEAD'],text=True).strip()=='b9d594852a5eb31fb8ffb6060649a3e855d1f9c8', 'Unexpected upstream revision'
subprocess.run(['git','-C',str(root/'upstream'),'diff','--exit-code','--','src/PieMenu.ahk','src/lib'],check=True,capture_output=True)
out=root/'build/modern-runtime'
out.mkdir(parents=True,exist_ok=True)
shutil.copytree(source/'lib',out/'lib',dirs_exist_ok=True)
entry=(source/'PieMenu.ahk').read_text(encoding='utf-8-sig')
entry=';@Ahk2Exe-SetName Orbinexis Runtime\n;@Ahk2Exe-SetDescription Orbinexis Runtime\n;@Ahk2Exe-SetProductName Orbinexis\n;@Ahk2Exe-SetCompanyName Orbinexis\n;@Ahk2Exe-SetVersion 3.4.0.0\n'+entry
entry=entry.replace('AutoHotPie Settings, openSettings','Настройки AutoHotPie, openSettings')
entry=entry.replace('Default , AutoHotPie Settings','Default , Настройки AutoHotPie')
entry=entry.replace('Restart, Rel','Перезапустить меню, Rel')
entry=entry.replace('Exit, QuitPieMenus','Завершить работу меню, QuitPieMenus')
entry=entry.replace('ListLines Off','ListLines Off\nglobal ModernProbe := false\nglobal ModernHighlight := true\n#Include %A_ScriptDir%\\lib\\ModernRadial.ahk')
entry=entry.replace('ListLines Off','ListLines Off\n#Include %A_ScriptDir%\\lib\\Phase6.ahk')
entry=entry.replace('EmptyMem()', '; Working Set is never forcibly trimmed in the modern renderer.')
entry=entry.replace('loadSettingsFile() ;loads JSON to Settings global variable','loadSettingsFile() ;loads JSON to Settings global variable\nif (IsObject(Settings.global.modernAppearance) && Settings.global.modernAppearance.HasKey("highlight") && Settings.global.modernAppearance.highlight = false)\n    ModernHighlight := false')
if phase4:
    entry=entry.replace('#SingleInstance force', '#SingleInstance Ignore\n'
        'global OrbinexisInstance := DllCall("CreateMutexW","Ptr",0,"Int",1,"WStr","Local\\Orbinexis.Runtime.v1","Ptr")\n'
        'if (!OrbinexisInstance || A_LastError = 183)\n'
        '    ExitApp, 23',1)
    entry=entry.replace('~esc::', '~esc::\n    P6Cancelled := true')
    entry=entry.replace('\n\tLButton::\n\t\tLMB.pressed := true',
                        '\n\tLButton::\n\t\tLMB.pressed := true\n\t\tP6CenterButton(true)',1)
    entry=entry.replace('\n\tLButton up::\n\t\tLMB.pressed := false',
                        '\n\tLButton up::\n\t\tLMB.pressed := false\n\t\tP6CenterButton(false)',1)
    if entry.count('P6CenterButton(')!=2:
        raise ValueError('Expected menu button down and up handlers')
    entry=entry.replace('ListLines Off', 'ListLines Off\n#Include %A_ScriptDir%\\lib\\Chains.ahk')
    (out/'lib/Chains.ahk').write_text((root/'src/Runtime/Chains.ahk').read_text(encoding='utf-8-sig'),encoding='utf-8-sig')
    entry=entry.replace('ListLines Off', 'ListLines Off\n#Include %A_ScriptDir%\\lib\\Profiles.ahk')
    entry=entry.replace('ListLines Off', 'ListLines Off\n#Include %A_ScriptDir%\\lib\\TrayPopup.ahk')
    entry=entry.replace('loadPieMenus()', 'Phase4LoadMenus()')
    prefix='pieLabel: ;Fixed hotkey overlap "r and ^r", refactor this'
    assert entry.count(prefix)==1
    entry=entry.replace(prefix,'''pieLabel:
    Phase4RunHotkey(A_ThisHotkey)
return

Phase4RunHotkey(hotkey) {
    global
    hotkey := LTrim(hotkey, "$")
    if (hotkey = "^space" && Phase4ShellTrayFocused())
        return
    if (!Phase4ContextFunc(hotkey))
        return
    if (TrayPopup.window)
        TrayPopupClose()
''',1)
    entry=entry.replace(':= A_ThisHotkey ;This line',':= hotkey ;This line',1)
    entry=entry.replace('ActivePieHotkey := A_ThisHotkey','ActivePieHotkey := hotkey',1)
    entry=entry.replace('if (menu.hotkey == ActivePieHotkey)','if (menu.enable && menu.hotkey == ActivePieHotkey)',1)
    entry=entry.replace('\nreturn\n\ntogglePieLabel:', '\n}\n\ntogglePieLabel:',1)
    start=entry.index('\tactiveProfileString := getProfileString(ActiveProfile)')
    end=entry.index('\t;Push hotkey',start)
    entry=entry[:start]+'\tpredicate := Func("Phase4ContextFunc")\n\tHotkey, If, % predicate\n\t'+entry[end:]
    entry=entry.replace('if (ActiveProfile.pieEnableKey.useEnableKey)\n\t\t\t\tpieEnableKey.modOff()', '; Enable state is owned by Phase4 enable callbacks.')
    entry=entry.replace('\t\t\tbreak\n', '\t\t\tif (P4.pending)\n\t\t\t\tPhase4Refresh()\n\t\t\tbreak\n')
(out/'PieMenu.ahk').write_text(entry,encoding='utf-8-sig')
bg=(source/'lib/BGFunks.ahk').read_text(encoding='utf-8-sig')
start=bg.index('drawPie(appProfile, activePieProfile,')
end=bg.index('drawPieLabel(',start)
# The first drawPieLabel occurrence is the call inside drawPie; find its definition.
end=bg.index('\ndrawPieLabel(activePieProfile, sliceFunction,',end)
bg=bg[:start]+'''drawPie(appProfile, menu, x, y, dist, theta, offset, clicked:=false, labels:=true, indicator:=true) {
    return ModernDrawPie(appProfile,menu,x,y,dist,theta,offset,clicked,labels,indicator)
}
'''+bg[end:]
begin=bg.index('runPieMenu(p_activeProfile,')
finish=bg.index('exitPieMenu(p_activePie)',begin)
segment=bg[begin:finish]
segment=re.sub(r'(\bloop\s*(?:;[^\n]*)?\n\s*\{)',r'\1\n                        Sleep, 5',segment)
bg=bg[:begin]+segment+bg[finish:]
# Bound canvas for 280px cards and up to 16 sectors at 150%+ DPI.
bg=bg.replace('safetyPadding := [280,50]','safetyPadding := [340,340]')
if phase4:
    bg=bg.replace('activePieKey := p_activeProfile.pieKeys[index]', 'activePieKey := p_activeProfile.pieKeys[index]\n\tif (IsObject(activePieKey.activationMode) && (activePieKey.activationMode.triggerMode != "" || activePieKey.activationMode.selectionMode != ""))\n\t\treturn ModernRunPieMenu(p_activeProfile, index, activePieNum)\n\tp_activeProfile := P6Snapshot(p_activeProfile)\n\tactivePieKey := p_activeProfile.pieKeys[index]',1)
    bg=bg.replace('p_activeProfile := P6Snapshot(p_activeProfile)', 'openedAt := A_TickCount\n\tp_activeProfile := P6Snapshot(p_activeProfile)',1)
    bg=bg.replace('mouse := getMouseTransformProperties(true, activePieKey.activationMode.decoupleMouse)', 'P4.openMs := A_TickCount-openedAt\n\tPhase4WriteDiagnostics()\n\tmouse := getMouseTransformProperties(true, activePieKey.activationMode.decoupleMouse)',1)
    bg=bg.replace('activePie.functions[pieRegion+1]', 'P6Selected(activePie,pieRegion,mouse.distance,Mon.pieDPIScale)')
    bg=bg.replace('ActivePieNumber := activePieNum','ActivePieNumber := activePieNum\n\tmenuParents := []',1)
    # A click release at the center goes back through the actual route. Hover,
    # the root action and selecting a sector by its hotkey retain their behavior.
    release_marker=r'(?m)^([ \t]*)If \(pieRegion != fPieRegion\) or \(LButtonPressed_LastState != LButtonPressed\)'
    def add_center_back(match):
        indent=match[1]
        lines=[
            'centerBack := menuParents.Length() && !sliceHotkeyPressed && !updatePie && P6TakeCenterBack()',
            'if (centerBack) {',
            '    updatePie := true',
            '    LButtonPressed_LastState := false',
            '    pieRegion := 0',
            '    mouse.distance := 0',
            '}',
        ]
        return ''.join(indent+line+'\n' for line in lines)+match[0]
    bg, release_count=re.subn(release_marker,add_center_back,bg,count=3)
    if release_count!=3:
        raise ValueError('Expected three active menu selection loops')
    selection='P6Selected(activePie,pieRegion,mouse.distance,Mon.pieDPIScale)'
    bg=bg.replace('or ((%s.function == "submenu") && (updatePie == true))'%selection,
                  'or (updatePie && (centerBack || %s.function == "submenu"))'%selection,1)
    destination='ActivePieNumber := '+selection+'.params.pieMenuNumber+1'
    if bg.count(destination)!=4:
        raise ValueError('Expected four active submenu transitions')
    bg=bg.replace(destination,'ActivePieNumber := P6MenuDestination(ActivePieNumber,'+selection+',menuParents,centerBack)')
    bg=re.sub(r'(?m)^([ \t]+)(activePie := activePieKey\.pieMenus\[ActivePieNumber\])[ \t]*$',
              r'\1\2\n\1activePie.studioCenterBack := menuParents.Length() > 0\n\1P6ObserveMenu(ActivePieNumber,activePie,centerBack)',bg,count=5)
    # Returning through the hub leaves its anchor under the pointer. The normal
    # forward transitions can still reposition the next menu.
    for coordinates in [('extendedPos[1]','extendedPos[2]'),('mouse.x','mouse.y')]:
        for axis, value in zip('XY',coordinates):
            pattern=rf'(?m)^([ \t]+)SubPieLoc{axis} := {re.escape(value)}[ \t]*$'
            bg=re.sub(pattern,rf'\1SubPieLoc{axis} := centerBack ? SubPieLoc{axis} : {value}',bg)
    bg=re.sub(r'getMouseTransformProperties\((true|false),\s*activePieKey.activationMode.decoupleMouse\)', r'getMouseTransformProperties(\1,activePieKey.activationMode.decoupleMouse && !activePie.studioRings.enabled)', bg)
    bg=re.sub(r'pieRegion := Floor\(cycleRange\(mouse.theta-activePie.pieAngle\)/\(360/\(activePie.functions.Length\(\)-1\)\)\)\+1', 'pieRegion := ModernHit(activePie,mouse.x,mouse.y,P6Region(activePie,mouse.distance,mouse.theta,activePie.pieAngle,Mon.pieDPIScale))', bg)
    bg=bg.replace('circleGraphicsRadius := (activePieObj.radius + activePieObj.thickness + activePieObj.labelRadius)', 'circleGraphicsRadius := (activePieObj.radius + activePieObj.thickness + activePieObj.labelRadius)\n    if (activePieObj.studioRings.enabled)\n        circleGraphicsRadius := Max(circleGraphicsRadius,activePieObj.studioRings.radii[activePieObj.studioRings.radii.Length()])')
    (out/'lib/Phase6.ahk').write_text((root/'src/Runtime/Phase6.ahk').read_text(encoding='utf-8-sig'),encoding='utf-8-sig')
    # Keep the original renderer selectable inside the same profile-aware engine.
    legacy=(source/'lib/BGFunks.ahk').read_text(encoding='utf-8-sig')
    a=legacy.index('drawPie(appProfile, activePieProfile,')
    b=legacy.index('\ndrawPieLabel(activePieProfile, sliceFunction,',a)
    legacy=legacy[a:b].replace('drawPie(', 'LegacyDrawPie(',1)
    legacy=legacy.replace('numSlices := activePieProfile.functions.Length()-1',
                          'numSlices := activePieProfile.functions.Length()-1\n\tbackLabels := []',1)
    legacy=re.sub(r'(?m)^(\s*)if\(drawLabel == true\)\n\s*(drawPieLabel\(.*\))$',
                  r'\1if (drawLabel) {\n\1    labelRect := \2\n\1    if (activePieProfile.studioCenterBack && IsObject(labelRect))\n\1        backLabels.Push(labelRect)\n\1}',legacy,count=1)
    legacy=legacy.replace('\n\tEndDrawGDIP()', '\n\tif (activePieProfile.studioCenterBack)\n\t    RadialDrawLegacyBack(G,backLabels,gmx,gmy,radius,thickness,Mon.pieDPIScale)\n\tEndDrawGDIP()',1)
    label_start=bg.index('\ndrawPieLabel(activePieProfile, sliceFunction,')
    label_end=bg.index('\n\treturn\n}',label_start)
    bg=bg[:label_end]+bg[label_end:].replace('\n\treturn\n}', '\n\treturn {y:rectCenter[2]-outerRectSize[2]/2,h:outerRectSize[2]}\n}',1)
    bg=bg.replace('return ModernDrawPie(appProfile,menu,x,y,dist,theta,offset,clicked,labels,indicator)', 'if (Settings.global.modernAppearance.enabled = false || (IsObject(menu.studioAppearance) && menu.studioAppearance.runtimeStyle = "autohotpie"))\n        return LegacyDrawPie(appProfile,menu,x,y,dist,theta,offset,clicked,labels,indicator)\n    return ModernDrawPie(appProfile,menu,x,y,dist,theta,offset,clicked,labels,indicator)')
    bg += '\n'+legacy
    bg=bg.replace('getActiveProfile()\n\t{', 'getActiveProfile()\n\t{\n\treturn Settings.appProfiles[P4.selected]')
    start=bg.index('blockBareKeys(hotkeyInput,')
    end=bg.index('appendAHKTag(processString)',start)
    block=bg[start:end]
    a=block.index('\t\tif (SubStr(ahkHandle, -3)')
    b=block.index('\t\tbareKey :=',a)
    block=block[:a]+'\t\tpredicate := Func("Phase4ContextFunc")\n\t\tHotkey, If, % predicate\n'+block[b:]
    bg=bg[:start]+block+bg[end:]
    bg=bg.replace('%pieFuncToRun%(pieFuncParamsArray)', 'if ((!functionObj.HasKey("enabled") || functionObj.enabled) && (!functionObj.HasKey("visible") || functionObj.visible))\n\t\tPhase4RunAction(functionObj.function,pieFuncParamsArray)')
    functions=out/'lib/PieFunctions.ahk'
    actions=functions.read_text(encoding='utf-8-sig')
    if actions.count('Run, %exePath%') != 3:
        raise ValueError('Unexpected switchApplication launch sites')
    functions.write_text(actions.replace('Run, %exePath%', 'Phase4OpenExternal(exePath)'),encoding='utf-8-sig')
    (out/'lib/Profiles.ahk').write_text((root/'src/Runtime/Profiles.ahk').read_text(encoding='utf-8-sig'),encoding='utf-8-sig')
    (out/'lib/TrayPopup.ahk').write_text((root/'src/Runtime/TrayPopup.ahk').read_text(encoding='utf-8-sig'),encoding='utf-8-sig')
(out/'lib/BGFunks.ahk').write_text(bg,encoding='utf-8-sig')
shutil.copyfile(root/'src/Runtime/ModernRadial.ahk',out/'lib/ModernRadial.ahk')
shutil.copyfile(root/'src/Runtime/BufferedGdip.ahk',out/'lib/GdipHelper.ahk')
(out/'lib/Phase6.ahk').write_text((root/'src/Runtime/Phase6.ahk').read_text(encoding='utf-8-sig'),encoding='utf-8-sig')
manifest={str(p.relative_to(root)):hashlib.sha256(p.read_bytes()).hexdigest() for p in [source/'PieMenu.ahk',source/'lib/BGFunks.ahk',root/'src/Runtime/ModernRadial.ahk',root/'src/Runtime/BufferedGdip.ahk']}
manifest['scripts/Prepare-ModernRuntime.py']=hashlib.sha256(Path(__file__).read_bytes()).hexdigest()
manifest['src/Runtime/OrbinexisTray.ico']=hashlib.sha256((root/'src/Runtime/OrbinexisTray.ico').read_bytes()).hexdigest()
marker=out/'profile-engine.version'
if phase4:
    marker.write_text('11',encoding='utf-8')
    manifest['src/Runtime/Chains.ahk']=hashlib.sha256((root/'src/Runtime/Chains.ahk').read_bytes()).hexdigest()
    manifest['src/Runtime/Phase6.ahk']=hashlib.sha256((root/'src/Runtime/Phase6.ahk').read_bytes()).hexdigest()
    manifest['src/Runtime/Profiles.ahk']=hashlib.sha256((root/'src/Runtime/Profiles.ahk').read_bytes()).hexdigest()
    manifest['src/Runtime/TrayPopup.ahk']=hashlib.sha256((root/'src/Runtime/TrayPopup.ahk').read_bytes()).hexdigest()
if not phase4 and marker.exists():
    marker.unlink()
(out/'source-manifest.json').write_text(json.dumps(manifest,indent=2),encoding='utf-8')
print(out)
