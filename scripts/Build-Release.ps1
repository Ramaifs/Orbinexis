param(
    [string]$SourcePackage = "dist\OrbinexisStudio-V3.1-Translation",
    [string]$ReleaseOutput = "dist\Release-v3.1",
    [string]$PersonalInstallDir = "",
    [string]$Version = "3.1.0",
    [string]$RepoUrl = "https://github.com/Ramaifs/Orbinexis"
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $root

$srcPkg = Resolve-Path $SourcePackage
$buildRoot = Join-Path $root "build\release-v31"
$studioPub = Join-Path $buildRoot "studio-publish"
$baseTree = Join-Path $buildRoot "base-tree"
$stagingDir = Join-Path $root "build\installer-staging"
$releaseDir = Join-Path $root $ReleaseOutput

if (Test-Path $buildRoot) { Remove-Item $buildRoot -Recurse -Force }
if (Test-Path $stagingDir) { Remove-Item $stagingDir -Recurse -Force }
New-Item -ItemType Directory -Force $studioPub, $baseTree, $stagingDir, $releaseDir | Out-Null

Write-Host "[1/7] Publishing Studio.exe ($Version, win-x64 single-file)..."
dotnet publish src/Studio/Studio.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false -o $studioPub
if ($LASTEXITCODE -ne 0) { throw "dotnet publish Studio failed ($LASTEXITCODE)" }

Write-Host "[2/7] Assembling clean base package tree (zero personal profiles)..."
Copy-Item (Join-Path $studioPub "Studio.exe") (Join-Path $baseTree "Studio.exe") -Force
Copy-Item (Join-Path $srcPkg "assets") (Join-Path $baseTree "assets") -Recurse -Force
Copy-Item (Join-Path $srcPkg "runtime") (Join-Path $baseTree "runtime") -Recurse -Force
Copy-Item (Join-Path $srcPkg "BrowserExtension") (Join-Path $baseTree "BrowserExtension") -Recurse -Force

$examplesOut = Join-Path $baseTree "examples"
New-Item -ItemType Directory -Force $examplesOut | Out-Null
Copy-Item (Join-Path $srcPkg "examples\AHPSettings.json") (Join-Path $examplesOut "AHPSettings.json") -Force

if (Test-Path "dist\LICENSE-AutoHotPie.md") {
    Copy-Item "dist\LICENSE-AutoHotPie.md" (Join-Path $baseTree "LICENSE-AutoHotPie.md") -Force
}

# Generate neutral StarterSettings.json matching StarterProfiles.BuildStandardStarterSettings
$starterObj = [ordered]@{
    global = [ordered]@{
        pieTips = $false
        enableEscapeKeyMenuCancel = $true
        modernAppearance = [ordered]@{
            enabled = $true
            highlight = $true
            palette = "orbinexis"
            widgetStyle = "rounded"
        }
        startup = [ordered]@{
            runOnStartup = $false
            runAHKPieMenus = $false
            runOnAppQuit = $false
            alwaysRunOnAppQuit = $false
        }
        globalAppearance = [ordered]@{
            font = "Arial"
            fontSize = 14
            fontColors = [ordered]@{
                white = @(255, 255, 255)
                grey  = @(180, 180, 180)
                black = @(35, 35, 35)
            }
            minimumLabelWidth = 0
            pieIconFolder = "%A_ScriptDir%\icons"
            iconSize = 24
            safetyStrokeColor = @(123, 123, 123, 255)
            labelStrokeThickness = 1
        }
    }
    appProfiles = @(
        [ordered]@{
            name = "Основной профиль"
            ahkHandles = @("ahk_group regApps")
            enable = $true
            pieEnableKey = [ordered]@{
                useEnableKey = $false
                enableKey = "capslock"
                toggle = $false
                sendOriginalFunc = $false
            }
            pieKeys = @(
                [ordered]@{
                    name = "Быстрые действия"
                    hotkey = "^space"
                    enable = $true
                    labelDelay = 0
                    globalMenu = $false
                    activationMode = [ordered]@{
                        submenuMode = 4
                        pieKeyAction = "Exit Menu"
                        clickableFunctions = $true
                        escapeRadius = [ordered]@{ enable = $false; radius = 150 }
                        openMenuInCenter = $false
                        decoupleMouse = $false
                        keyReleaseDelay = $true
                    }
                    pieMenus = @(
                        [ordered]@{
                            backgroundColor = @(35, 35, 35, 255)
                            selectionColor = @(119, 121, 238, 255)
                            fontColor = @(255, 255, 255, 255)
                            radius = 22
                            thickness = 10
                            labelRadius = 86
                            labelRoundness = 10
                            pieAngle = 0
                            functions = @(
                                [ordered]@{ label = "Центр"; function = "none"; params = @{}; hotkey = ""; clickable = $false; returnMousePos = $false; icon = @{ filePath = ""; WBOnly = $false } },
                                [ordered]@{ label = "Копировать"; function = "sendKey"; params = @{ keys = @("^c"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "c"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Файлы и текст/Копирование.png"; WBOnly = $false } },
                                [ordered]@{ label = "Вставить"; function = "sendKey"; params = @{ keys = @("^v"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "v"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Файлы и текст/Текст.png"; WBOnly = $false } },
                                [ordered]@{ label = "Отменить"; function = "sendKey"; params = @{ keys = @("^z"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "z"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Система/История.png"; WBOnly = $false } },
                                [ordered]@{ label = "Поиск"; function = "sendKey"; params = @{ keys = @("^f"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "f"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Управление/Поиск.png"; WBOnly = $false } },
                                [ordered]@{ label = "Снимок области"; function = "sendKey"; params = @{ keys = @("#+s"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "s"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Приложения/Снимок.png"; WBOnly = $false } },
                                [ordered]@{ label = "Инструменты"; function = "submenu"; params = @{ pieMenuNumber = 1; isBack = $false }; hotkey = ""; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Приложения/Приложения.png"; WBOnly = $false } }
                            )
                        },
                        [ordered]@{
                            backgroundColor = @(35, 35, 35, 255)
                            selectionColor = @(119, 121, 238, 255)
                            fontColor = @(255, 255, 255, 255)
                            radius = 22
                            thickness = 10
                            labelRadius = 86
                            labelRoundness = 10
                            pieAngle = 0
                            functions = @(
                                [ordered]@{ label = "Инструменты"; function = "none"; params = @{}; hotkey = ""; clickable = $false; returnMousePos = $false; icon = @{ filePath = ""; WBOnly = $false } },
                                [ordered]@{ label = "Назад"; function = "submenu"; params = @{ pieMenuNumber = 0; isBack = $true }; hotkey = "Backspace"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Система/История.png"; WBOnly = $false } },
                                [ordered]@{ label = "Выделить всё"; function = "sendKey"; params = @{ keys = @("^a"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "a"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Файлы и текст/Слои.png"; WBOnly = $false } },
                                [ordered]@{ label = "Проводник"; function = "sendKey"; params = @{ keys = @("#e"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "e"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Файлы и текст/Папка.png"; WBOnly = $false } },
                                [ordered]@{ label = "Диспетчер задач"; function = "sendKey"; params = @{ keys = @("^+{Esc}"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "t"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Система/Нагрузка.png"; WBOnly = $false } }
                            )
                        }
                    )
                },
                [ordered]@{
                    name = "Навигация и медиа"
                    hotkey = "^!m"
                    enable = $true
                    labelDelay = 0
                    globalMenu = $false
                    activationMode = [ordered]@{
                        submenuMode = 4
                        pieKeyAction = "Exit Menu"
                        clickableFunctions = $true
                        escapeRadius = [ordered]@{ enable = $false; radius = 150 }
                        openMenuInCenter = $false
                        decoupleMouse = $false
                        keyReleaseDelay = $true
                    }
                    pieMenus = @(
                        [ordered]@{
                            backgroundColor = @(35, 35, 35, 255)
                            selectionColor = @(119, 121, 238, 255)
                            fontColor = @(255, 255, 255, 255)
                            radius = 22
                            thickness = 10
                            labelRadius = 86
                            labelRoundness = 10
                            pieAngle = 0
                            functions = @(
                                [ordered]@{ label = "Центр"; function = "none"; params = @{}; hotkey = ""; clickable = $false; returnMousePos = $false; icon = @{ filePath = ""; WBOnly = $false } },
                                [ordered]@{ label = "Назад"; function = "sendKey"; params = @{ keys = @("!{Left}"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "1"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Система/История.png"; WBOnly = $false } },
                                [ordered]@{ label = "Вперёд"; function = "sendKey"; params = @{ keys = @("!{Right}"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "2"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Управление/Курсор.png"; WBOnly = $false } },
                                [ordered]@{ label = "Пауза / Пуск"; function = "sendKey"; params = @{ keys = @("{Media_Play_Pause}"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "Space"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Мультимедиа/Пауза.png"; WBOnly = $false } },
                                [ordered]@{ label = "Громче"; function = "sendKey"; params = @{ keys = @("{Volume_Up}"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "w"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Мультимедиа/Громкость.png"; WBOnly = $false } },
                                [ordered]@{ label = "Тише"; function = "sendKey"; params = @{ keys = @("{Volume_Down}"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "s"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Мультимедиа/Музыка.png"; WBOnly = $false } },
                                [ordered]@{ label = "Закрыть вкладку"; function = "sendKey"; params = @{ keys = @("^w"); keyDelay = 20; delayKeyRelease = $false }; hotkey = "q"; clickable = $false; returnMousePos = $false; icon = @{ filePath = "Orbinexis/Система/Фокус.png"; WBOnly = $false } }
                            )
                        }
                    )
                }
            )
        }
    )
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$starterJsonText = $starterObj | ConvertTo-Json -Depth 16
[System.IO.File]::WriteAllText((Join-Path $examplesOut "StarterSettings.json"), $starterJsonText, $utf8NoBom)

$starterEnvelopeText = ([ordered]@{ schemaVersion = 1; settings = $starterObj }) | ConvertTo-Json -Depth 16

[System.IO.File]::WriteAllText((Join-Path $baseTree "Open-Studio.cmd"), "@echo off`r`nstart `"`" /D `"%~dp0`" `"%~dp0Studio.exe`" %*`r`n", $utf8NoBom)
[System.IO.File]::WriteAllText((Join-Path $baseTree "Open-Translator.cmd"), "@echo off`r`nstart `"`" /D `"%~dp0`" `"%~dp0Studio.exe`" --translator-settings %*`r`n", $utf8NoBom)

$readmeText = @"
Orbinexis Studio v$Version

Быстрый старт:
1. Запустите Studio.exe (или Open-Studio.cmd).
2. При первом запуске откроется мастер первоначальной настройки (4 шага):
   - выбор темы и акцентного цвета Studio;
   - выбор стартовых примеров меню («Быстрые действия» и «Навигация и медиа»), чистого профиля или импорта вашего JSON;
   - включение встроенного переводчика (Ctrl + E - текст, Ctrl + Shift + Y - экран/игры, Ctrl + Shift + E - картинки, Ctrl + Y - озвучка);
   - настройка автозапуска Runtime.
3. Нажмите «Запустить меню» в правом верхнем углу Studio, чтобы активировать радиальные меню и горячие клавиши переводчика.

Хранение данных:
- Все настройки Studio хранятся портативно в папке Settings\ рядом со Studio.exe.
- Все рабочие проекты и меню хранятся в папке Projects\ рядом со Studio.exe.

Обновления:
- В версии, установленной через однофайловый установщик (.exe), доступно автоматическое обновление и ручной переход на GitHub (Настройки -> Studio).
- В портативной ZIP-версии встроенное автообновление отключено: при выходе новой версии появится уведомление со ссылкой на релизы GitHub.
"@
[System.IO.File]::WriteAllText((Join-Path $baseTree "README.txt"), $readmeText, $utf8NoBom)

Add-Type -AssemblyName System.IO.Compression.FileSystem

Write-Host "[3/7] Creating embedded payload.zip and publishing single-file Setup.exe..."
$payloadZip = Join-Path $stagingDir "payload.zip"
[System.IO.Compression.ZipFile]::CreateFromDirectory($baseTree, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

$installerPub = Join-Path $buildRoot "installer-publish"
dotnet publish src/Installer/OrbinexisSetup.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false -o $installerPub
if ($LASTEXITCODE -ne 0) { throw "dotnet publish OrbinexisSetup failed ($LASTEXITCODE)" }

$finalSetupExe = Join-Path $releaseDir "OrbinexisStudio-v$Version-Setup.exe"
Copy-Item (Join-Path $installerPub "OrbinexisStudio-v3.1-Setup.exe") $finalSetupExe -Force

function Write-PortableTree($treeDir, $presetMode, $includeStarterProject) {
    if (Test-Path $treeDir) { Remove-Item $treeDir -Recurse -Force }
    Copy-Item $baseTree $treeDir -Recurse -Force
    New-Item -ItemType Directory -Force (Join-Path $treeDir "Settings"), (Join-Path $treeDir "Projects") | Out-Null
    if ($includeStarterProject) {
        $stDir = Join-Path $treeDir "Projects\Starter"
        New-Item -ItemType Directory -Force $stDir | Out-Null
        [System.IO.File]::WriteAllText((Join-Path $stDir "original.json"), $starterJsonText, $utf8NoBom)
        [System.IO.File]::WriteAllText((Join-Path $stDir "studio.json"), $starterEnvelopeText, $utf8NoBom)
    }
    $manifest = ([ordered]@{
        mode = "portable"
        presetMode = $presetMode
        version = $Version
        repoUrl = $RepoUrl
        feedUrl = ""
    }) | ConvertTo-Json -Depth 4
    [System.IO.File]::WriteAllText((Join-Path $treeDir "orbinexis-install.json"), $manifest, $utf8NoBom)
}

Write-Host "[4/7] Packaging Standard Portable ZIP (default with neutral starter menus)..."
$stdWrap = Join-Path $buildRoot "zip-standard\OrbinexisStudio-v$Version"
New-Item -ItemType Directory -Force (Split-Path $stdWrap -Parent) | Out-Null
Write-PortableTree $stdWrap "standard" $true
$stdZip = Join-Path $releaseDir "OrbinexisStudio-v$Version-Portable.zip"
if (Test-Path $stdZip) { Remove-Item $stdZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory((Split-Path $stdWrap -Parent), $stdZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "[5/7] Packaging Clean Portable ZIP (no pre-installed profiles)..."
$cleanWrap = Join-Path $buildRoot "zip-clean\OrbinexisStudio-v$Version-Clean"
New-Item -ItemType Directory -Force (Split-Path $cleanWrap -Parent) | Out-Null
Write-PortableTree $cleanWrap "clean" $false
$cleanZip = Join-Path $releaseDir "OrbinexisStudio-v$Version-Clean-Portable.zip"
if (Test-Path $cleanZip) { Remove-Item $cleanZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory((Split-Path $cleanWrap -Parent), $cleanZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "[6/7] Generating SHA256SUMS.txt and latest-release.json template..."
$setupHash = (Get-FileHash $finalSetupExe -Algorithm SHA256).Hash
$stdZipHash = (Get-FileHash $stdZip -Algorithm SHA256).Hash
$cleanZipHash = (Get-FileHash $cleanZip -Algorithm SHA256).Hash

$releaseFeed = ([ordered]@{
    version = $Version
    tag_name = "v$Version"
    releasesUrl = "$RepoUrl/releases/tag/v$Version"
    installerUrl = "$RepoUrl/releases/download/v$Version/OrbinexisStudio-v$Version-Setup.exe"
    sha256 = $setupHash
    notes = "Orbinexis Studio v$Version - single-file installer, portable ZIP, first-time onboarding wizard, and Translation Engine v3.1."
}) | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText((Join-Path $releaseDir "latest-release.json"), $releaseFeed, $utf8NoBom)

$sums = @(
    "$setupHash  $(Split-Path $finalSetupExe -Leaf)",
    "$stdZipHash  $(Split-Path $stdZip -Leaf)",
    "$cleanZipHash  $(Split-Path $cleanZip -Leaf)"
) -join "`r`n"
[System.IO.File]::WriteAllText((Join-Path $releaseDir "SHA256SUMS.txt"), $sums + "`r`n", $utf8NoBom)

if ([string]::IsNullOrWhiteSpace($PersonalInstallDir)) { Write-Host "[7/7] Skipping personal installation (no -PersonalInstallDir specified)."; Get-ChildItem $releaseDir | Select-Object Name, Length; exit 0 }
Write-Host "[7/7] Installing personal copy to '$PersonalInstallDir' via Setup.exe..."
$quotedDir = '"' + $PersonalInstallDir + '"'
$setupProc = Start-Process -FilePath $finalSetupExe -ArgumentList "--silent --dir $quotedDir --edition clean --no-shortcuts" -Wait -PassThru
if ($setupProc.ExitCode -ne 0) { throw "Silent install to '$PersonalInstallDir' failed ($($setupProc.ExitCode))" }

# Migrate user's personal profile (UserProfile: studio.json, original.json, resources) without runtime temp sessions
$srcUserProfile = Join-Path $srcPkg "Projects\UserProfile"
if (Test-Path (Join-Path $srcUserProfile "studio.json")) {
    $dstUserProfile = Join-Path $PersonalInstallDir "Projects\UserProfile"
    New-Item -ItemType Directory -Force $dstUserProfile | Out-Null
    Copy-Item (Join-Path $srcUserProfile "studio.json") (Join-Path $dstUserProfile "studio.json") -Force
    if (Test-Path (Join-Path $srcUserProfile "original.json")) {
        Copy-Item (Join-Path $srcUserProfile "original.json") (Join-Path $dstUserProfile "original.json") -Force
    }
    if (Test-Path (Join-Path $srcUserProfile "resources")) {
        if (Test-Path (Join-Path $dstUserProfile "resources")) { Remove-Item (Join-Path $dstUserProfile "resources") -Recurse -Force }
        Copy-Item (Join-Path $srcUserProfile "resources") (Join-Path $dstUserProfile "resources") -Recurse -Force
    }
    $srcHash = (Get-FileHash (Join-Path $srcUserProfile "studio.json") -Algorithm SHA256).Hash
    $dstHash = (Get-FileHash (Join-Path $dstUserProfile "studio.json") -Algorithm SHA256).Hash
    if ($srcHash -ne $dstHash) { throw "SHA-256 mismatch when copying UserProfile studio.json!" }
}

# Migrate user's existing AppData preferences into portable Settings\settings.json of personal copy
$appDataSettings = Join-Path $env:LOCALAPPDATA "Orbinexis Studio\settings.json"
$personalSettingsPath = Join-Path $PersonalInstallDir "Settings\settings.json"
if (Test-Path $appDataSettings) {
    $sObj = Get-Content $appDataSettings -Raw -Encoding UTF8 | ConvertFrom-Json
} else {
    $sObj = [pscustomobject]@{}
}
$sObj | Add-Member -NotePropertyName "onboardingCompleted" -NotePropertyValue $true -Force
$sObj | Add-Member -NotePropertyName "autoCheckUpdates" -NotePropertyValue $true -Force
$sObj | Add-Member -NotePropertyName "lastProjectPath" -NotePropertyValue (Join-Path $PersonalInstallDir "Projects\UserProfile\studio.json") -Force
[System.IO.File]::WriteAllText($personalSettingsPath, ($sObj | ConvertTo-Json -Depth 12), $utf8NoBom)

Write-Host "Release build and personal installation completed successfully!"
Get-ChildItem $releaseDir | Select-Object Name, Length
