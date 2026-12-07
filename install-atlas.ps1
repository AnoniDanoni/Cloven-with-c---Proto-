# Instala o Cloven com suporte ao ATLAS no AppData do usuario atual.
param([int[]]$Versoes)
$ErrorActionPreference = 'Stop'
$bin = Join-Path $PSScriptRoot 'bin'
if (!$Versoes) {
    $Versoes = @(Get-ChildItem -LiteralPath $bin -Directory -ErrorAction SilentlyContinue | ForEach-Object {
        if ($_.Name -match '^Revit(\d{4})$' -and (Test-Path -LiteralPath (Join-Path $_.FullName "Cloven.$($_.Name).dll"))) {
            [int]$Matches[1]
        }
    })
}
if (!$Versoes) { throw 'Nenhuma DLL do ClovenRevit foi encontrada em bin.' }

function Find-ClovenManifest($folder) {
    Get-ChildItem -LiteralPath $folder -Filter '*.addin' -File -ErrorAction SilentlyContinue |
        Where-Object { Select-String -LiteralPath $_.FullName -Pattern '<FullClassName>\s*Cloven\.Revit\.App\s*</FullClassName>' -Quiet } |
        Select-Object -First 1
}

foreach ($year in $Versoes) {
    $source = Join-Path $bin "Revit$year"
    $assembly = Join-Path $source "Cloven.Revit$year.dll"
    if (!(Test-Path -LiteralPath $assembly -PathType Leaf)) { throw "DLL do Cloven para Revit $year nao encontrada: $assembly" }

    $addins = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$year"
    $hash = (Get-FileHash -LiteralPath $assembly).Hash
    $destination = Join-Path $addins "Cloven\AtlasBridge\$($hash.Substring(0, 16))"
    $icons = Join-Path $destination 'Resources'
    New-Item -ItemType Directory -Path $icons -Force | Out-Null
    $installed = Join-Path $destination (Split-Path -Leaf $assembly)
    if (!(Test-Path -LiteralPath $installed) -or (Get-FileHash -LiteralPath $installed).Hash -ne $hash) {
        Copy-Item -LiteralPath $assembly -Destination $installed -Force
    }
    Get-ChildItem -LiteralPath (Join-Path $source 'Resources') -File | Copy-Item -Destination $icons -Force

    $local = Find-ClovenManifest $addins
    $shared = Find-ClovenManifest (Join-Path $env:ProgramData "Autodesk\Revit\Addins\$year")
    $manifestPath = Join-Path $addins 'Cloven.Revit.addin'
    if ($shared) { $manifestPath = Join-Path $addins $shared.Name }
    if ($local) { $manifestPath = $local.FullName }
    if (Test-Path -LiteralPath $manifestPath) {
        [xml]$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8
        if (!(Test-Path -LiteralPath "$manifestPath.before-atlas")) {
            Copy-Item -LiteralPath $manifestPath -Destination "$manifestPath.before-atlas"
        }
    } elseif ($shared) {
        [xml]$manifest = Get-Content -LiteralPath $shared.FullName -Raw -Encoding UTF8
    } else {
        [xml]$manifest = '<RevitAddIns><AddIn Type="Application"><Name>Cloven Exporters</Name><Assembly/><AddInId>7FCD8F12-9242-4E73-8B1E-1B5D7ED99E91</AddInId><FullClassName>Cloven.Revit.App</FullClassName><VendorId>NEXUS</VendorId><VendorDescription>NEXUS</VendorDescription></AddIn></RevitAddIns>'
    }
    $entry = $manifest.SelectSingleNode("/RevitAddIns/AddIn[FullClassName='Cloven.Revit.App']")
    if (!$entry) { throw "Manifesto Cloven invalido: $manifestPath" }
    $entry.SelectSingleNode('Assembly').InnerText = $installed

    $pending = Join-Path $addins ('.cloven-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        $manifest.Save($pending)
        if (Test-Path -LiteralPath $manifestPath) {
            [IO.File]::Replace($pending, $manifestPath, [NullString]::Value, $true)
        } else {
            [IO.File]::Move($pending, $manifestPath)
        }
    } finally {
        if (Test-Path -LiteralPath $pending) { Remove-Item -LiteralPath $pending }
    }
    Write-Output "Revit $year atualizado no AppData. Abra ou reinicie o Revit para carregar o Cloven."
}
