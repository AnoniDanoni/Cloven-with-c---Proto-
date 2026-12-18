# Instala o Cloven com todos os comandos e suporte ao ATLAS no AppData do usuario atual.
param([int[]]$Versoes, [switch]$Compilar)
$ErrorActionPreference = 'Stop'
$bin = Join-Path $PSScriptRoot 'bin'
if ($Compilar) {
    $autodesk = Join-Path $env:ProgramW6432 'Autodesk'
    if (!$Versoes) {
        $Versoes = @(Get-ChildItem -LiteralPath $autodesk -Directory | ForEach-Object {
            if ($_.Name -match '^Revit (\d{4})$' -and (Test-Path -LiteralPath (Join-Path $_.FullName 'RevitAPI.dll'))) {
                [int]$Matches[1]
            }
        })
    }
    if (!$Versoes) { throw 'Nenhuma versao instalada do Revit com RevitAPI.dll foi encontrada.' }
    $project = Join-Path $PSScriptRoot 'src\Cloven.Revit\Cloven.Revit.csproj'
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $msbuild = if (Test-Path -LiteralPath $vswhere) {
        & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    }
    if (!$msbuild) { $msbuild = (Get-Command msbuild.exe -ErrorAction Stop).Source }
    foreach ($year in $Versoes) {
        $revit = Join-Path $autodesk "Revit $year"
        if (!(Test-Path -LiteralPath (Join-Path $revit 'RevitAPI.dll'))) { throw "API do Revit $year nao encontrada em $revit." }
        $intermediate = Join-Path $bin "obj\Revit$year"
        & $msbuild $project /nologo /v:minimal /p:Configuration=Release /p:Platform=x64 "/p:RevitVersion=$year" "/p:IntermediateOutputPath=$intermediate/"
        if ($LASTEXITCODE -ne 0) { throw "Falha na compilacao do Revit $year." }
    }
}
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
