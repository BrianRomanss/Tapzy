# Builds every Tapzy model with Blender, headless, then renders a round-trip preview of each FBX.
#   powershell -File Tools/Blender/build_all.ps1            (all models)
#   powershell -File Tools/Blender/build_all.ps1 carrom     (one script)
param([string]$Only = "")
$ErrorActionPreference = "Stop"
$blender = "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe"
if (-not (Test-Path $blender)) { $blender = (Get-Command blender -ErrorAction SilentlyContinue).Source }
if (-not $blender) { throw "Blender not found. Install Blender 5.3 or put blender on the PATH." }

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Resolve-Path (Join-Path $here "..\..")
$scripts = @("carrom", "pool", "fruit", "dice_tokens") | Where-Object { Test-Path (Join-Path $here "$_.py") }
if ($Only) { $scripts = @($Only) }

foreach ($s in $scripts) {
    Write-Host "== $s"
    & $blender -b --factory-startup -P (Join-Path $here "$s.py") 2>&1 | Where-Object { $_ -match "\[tapzy\]|Error|Traceback|File " }
    if ($LASTEXITCODE -ne 0) { throw "$s.py failed" }
}

# re-import each FBX and render it, to catch axis or scale mistakes before Unity sees them
Get-ChildItem (Join-Path $root "Assets\Tapzy\Models") -Recurse -Filter *.fbx | ForEach-Object {
    $folder = @{ fruit = "JuiceSlash" }[$Only]
    if (-not $folder) { $folder = "$Only*" }
    if ($Only -and $_.Directory.Name -notlike $folder) { return }
    & $blender -b --factory-startup -P (Join-Path $here "preview.py") -- $_.FullName 2>&1 | Where-Object { $_ -match "\[tapzy\]|Error|Traceback" }
}
