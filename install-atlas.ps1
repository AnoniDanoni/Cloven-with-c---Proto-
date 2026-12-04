param([int[]]$Versoes = @(2016, 2018, 2024))
$ErrorActionPreference = 'Stop'
foreach ($year in $Versoes) {
    $source = Join-Path $PSScriptRoot "bin\Revit$year"
    $assembly = "Cloven.Revit$year.dll"
    if (!(Test-Path -LiteralPath (Join-Path $source $assembly))) { throw "Compile o Cloven para Revit $year antes de instalar." }
    if (!(Test-Path -LiteralPath (Join-Path $env:ProgramFiles "Autodesk\Revit $year\Revit.exe"))) { continue }
    $addins = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$year"
    $destination = Join-Path $addins 'Cloven\AtlasBridge'
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $source $assembly) -Destination $destination -Force
    Copy-Item -LiteralPath (Join-Path $source 'Resources') -Destination $destination -Recurse -Force
    $manifestPath = Join-Path $addins 'Cloven.Revit.addin'
    if (Test-Path -LiteralPath $manifestPath) {
        [xml]$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8
        if (!(Test-Path -LiteralPath "$manifestPath.before-atlas")) {
            Copy-Item -LiteralPath $manifestPath -Destination "$manifestPath.before-atlas"
        }
    } else {
        [xml]$manifest = '<RevitAddIns><AddIn Type="Application"><Name>Cloven Exporters</Name><Assembly/><AddInId>7FCD8F12-9242-4E73-8B1E-1B5D7ED99E91</AddInId><FullClassName>Cloven.Revit.App</FullClassName><VendorId>NEXUS</VendorId><VendorDescription>NEXUS</VendorDescription></AddIn></RevitAddIns>'
    }
    $entry = $manifest.SelectSingleNode("/RevitAddIns/AddIn[FullClassName='Cloven.Revit.App']")
    if (!$entry) { throw "Manifesto Cloven invalido: $manifestPath" }
    $entry.SelectSingleNode('Assembly').InnerText = [string](Join-Path $destination $assembly)
    [IO.File]::WriteAllText($manifestPath, $manifest.OuterXml, (New-Object Text.UTF8Encoding($false)))
    Write-Output "Revit $year atualizado. Reinicie essa versao para carregar o Cloven com ATLAS."
}
