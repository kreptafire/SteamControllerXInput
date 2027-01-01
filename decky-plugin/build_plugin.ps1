$ErrorActionPreference = "Stop"
$pluginRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$slug = "DeckyNetController"
$outDir = Join-Path $pluginRoot "out"
$zipPath = Join-Path $outDir "DeckyNetController.zip"
$legacyZipPath = Join-Path $outDir "DeckyFlightAux.zip"

Push-Location $pluginRoot
try {
    if (-not (Test-Path (Join-Path $pluginRoot "node_modules"))) {
        Write-Host "[1/3] Installing Decky UI dependencies..."
        if (Get-Command pnpm -ErrorAction SilentlyContinue) {
            & pnpm install --no-frozen-lockfile
        } else {
            & npm install --legacy-peer-deps --no-audit --no-fund
        }
        if ($LASTEXITCODE -ne 0) { throw "Dependency install failed ($LASTEXITCODE)" }
    }

    Write-Host "[2/3] Building dist/index.js..."
    & npm run build
    if ($LASTEXITCODE -ne 0) { throw "Rollup build failed ($LASTEXITCODE)" }

    $bundle = Join-Path $pluginRoot "dist\index.js"
    if (-not (Test-Path $bundle) -or (Get-Item $bundle).Length -lt 512) {
        throw "dist/index.js missing or unexpectedly small"
    }

    Write-Host "[3/3] Packaging $zipPath (POSIX forward slashes)..."
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
    if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
    if (Test-Path $legacyZipPath) { Remove-Item -Force $legacyZipPath }

    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $fs = [System.IO.File]::Open($zipPath, [System.IO.FileMode]::Create)
    $za = New-Object System.IO.Compression.ZipArchive($fs, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $files = @(
            @("plugin.json", "plugin.json"),
            @("package.json", "package.json"),
            @("main.py", "main.py"),
            @("LICENSE", "LICENSE"),
            @("README.md", "README.md"),
            @("dist\index.js", "dist/index.js")
        )
        Get-ChildItem (Join-Path $pluginRoot "py_modules\decky_net_controller\*.py") | ForEach-Object {
            $files += ,@("py_modules\decky_net_controller\$($_.Name)", "py_modules/decky_net_controller/$($_.Name)")
        }
        foreach ($f in $files) {
            $src = Join-Path $pluginRoot $f[0]
            $entryName = "$slug/$($f[1])"
            $entry = $za.CreateEntry($entryName, [System.IO.Compression.CompressionLevel]::Optimal)
            $es = $entry.Open()
            try {
                $inBytes = [System.IO.File]::ReadAllBytes($src)
                $es.Write($inBytes, 0, $inBytes.Length)
            } finally {
                $es.Dispose()
            }
        }
    } finally {
        $za.Dispose()
        $fs.Dispose()
    }

    Get-Item $bundle, $zipPath | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
} finally {
    Pop-Location
}
