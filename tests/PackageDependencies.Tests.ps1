param(
    [Parameter(Mandatory)] [string]$Output,
    [Parameter(Mandatory)] [string]$Version
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot '../tools/package-dependencies.ps1')

Assert-PackageDependencies $Output $Version

$package = [System.IO.Compression.ZipFile]::OpenRead((Join-Path $Output "TdbIO.Scene.$Version.nupkg"))
try {
    $valid = Read-Nuspec $package 'TdbIO.Scene'
} finally {
    $package.Dispose()
}

$frameworks = @('net8.0', 'net10.0')
$net8 = "//*[local-name()='group'][@targetFramework='net8.0']"
$dependency = "$net8/*[local-name()='dependency']"

function Assert-RejectsManifest([scriptblock]$Change, [string]$ExpectedMessage) {
    $manifest = [xml]$valid.OuterXml
    & $Change $manifest
    try {
        Assert-SceneDependencies $manifest $Version $frameworks
    } catch {
        if ($_.Exception.Message -notlike "*$ExpectedMessage*") { throw }
        return
    }
    throw "Invalid manifest accepted. Expected: $ExpectedMessage"
}

Assert-RejectsManifest {
    param($manifest)
    $node = $manifest.SelectSingleNode($net8)
    $null = $node.ParentNode.RemoveChild($node)
} 'one dependency group for net8.0'

$missingDependency = @{
    TdbIO = 'exactly TdbIO'
    IOScene = 'IOScene'
}
foreach ($id in $missingDependency.Keys) {
    Assert-RejectsManifest {
        param($manifest)
        $node = $manifest.SelectSingleNode("$dependency[@id='$id']")
        $null = $node.ParentNode.RemoveChild($node)
    } "net8.0 must depend on $($missingDependency[$id])"
}

Assert-RejectsManifest {
    param($manifest)
    $manifest.SelectSingleNode("$dependency[@id='TdbIO']").SetAttribute('version', $Version)
} 'net8.0 must depend on exactly TdbIO'

Write-Output 'Package dependency tests passed.'
