$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

Write-Host "[1/2] Building sc_xinput_bridge.exe..."
& $csc /nologo /optimize+ /warn:4 /target:winexe "/win32icon:$root\assets\app.ico" `
    "/resource:$root\ui\configurator.html,configurator.html" `
    "/resource:$root\assets\app.ico,app.ico" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Numerics.dll "/out:$dist\sc_xinput_bridge.exe" `
    "$root\src\sc_xinput_bridge.cs" `
    "$root\src\multi_device.cs" `
    "$root\src\deck_pairing.cs" `
    "$root\src\virtual_steam_deck_usbip.cs" `
    "$root\src\virtual_aux_joystick_usbip.cs" `
    "$root\src\dsu_server.cs" `
    "$root\src\remote_touch_injector.cs" `
    "$root\src\steam_vdf.cs" `
    "$root\src\profile_model.cs" `
    "$root\src\profile_engine.cs" `
    "$root\src\web_ui_server.cs"
if ($LASTEXITCODE -ne 0) { throw "sc_xinput_bridge.exe build failed ($LASTEXITCODE)" }

Write-Host "[2/2] Building SteamControllerXInput-Setup.exe..."
& $csc /nologo /optimize+ /warn:4 /target:winexe "/win32icon:$root\assets\app.ico" /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    "/resource:$dist\sc_xinput_bridge.exe,sc_xinput_bridge.exe" `
    "/resource:$root\gremlin\steam_controller_triton.py,steam_controller_triton.py" `
    "/resource:$root\gremlin\dsu_gyro.py,dsu_gyro.py" `
    "/out:$dist\SteamControllerXInput-Setup.exe" `
    "$root\src\installer.cs"
if ($LASTEXITCODE -ne 0) { throw "SteamControllerXInput-Setup.exe build failed ($LASTEXITCODE)" }

Get-Item "$dist\sc_xinput_bridge.exe","$dist\SteamControllerXInput-Setup.exe" | Select-Object Name,Length,LastWriteTime | Format-Table -AutoSize
