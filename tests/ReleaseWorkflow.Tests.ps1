$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$workflow = Get-Content -Raw -LiteralPath (Join-Path $root '.github/workflows/release.yml')
$publish = $workflow.IndexOf('run: ./tools/publish-nuget.ps1', [StringComparison]::Ordinal)
$release = $workflow.IndexOf('run: ./tools/publish-github-release.ps1', [StringComparison]::Ordinal)
if ($publish -lt 0 -or $release -le $publish) {
    throw 'The GitHub release step must follow the NuGet publication and verification step.'
}
# Nothing may publish a GitHub release ahead of the NuGet step, whatever tool does it.
$earlyRelease = [regex]::Match($workflow.Substring(0, $publish), 'gh release|action-gh-release|create-release|upload-release-asset')
if ($earlyRelease.Success) {
    throw "'$($earlyRelease.Value)' appears before the NuGet publication and verification step."
}
# The same run is re-run for the same tag; an upload that cannot replace the artifact of the earlier attempt
# would fail before the retry reaches the NuGet push.
foreach ($upload in [regex]::Matches($workflow, '(?s)uses: actions/upload-artifact@.*?(?=\r?\n      - |\z)')) {
    if ($upload.Value -cnotmatch '(?m)^\s+overwrite: true\s*$') {
        throw 'Every artifact upload in the release workflow must set overwrite: true so a re-run can replace it.'
    }
}
$publishScript = Join-Path $root 'tools/publish-nuget.ps1'
$releaseScript = Join-Path $root 'tools/publish-github-release.ps1'
$mock = @{}

function Send-Fixture([string]$File) {
    $mock.calls.Add("push:$File")
    $global:LASTEXITCODE = [int]($File -eq $mock.pushFailure)
    if ($LASTEXITCODE -ne 0) { return $false }
    if ($mock.accepted.Add($File)) { return $true }
    $mock.calls.Add("duplicate:$File")
    return $false
}

function dotnet {
    if ($args[0] -ne 'nuget' -or $args[1] -ne 'push' -or $args -notcontains '--skip-duplicate') {
        throw 'A package push must support retries with --skip-duplicate.'
    }
    $file = [IO.Path]::GetFileName($args[2])
    $isSymbols = $file.EndsWith('.snupkg')
    if ($isSymbols -and $args -contains '--no-symbols') { throw '--no-symbols drops a symbol package push.' }
    # Like dotnet: the symbols beside a package go with it, and are skipped when the package is a duplicate.
    if ((Send-Fixture $file) -and !$isSymbols -and $args -notcontains '--no-symbols') {
        $null = Send-Fixture ($file -replace '\.nupkg$', '.snupkg')
    }
}

function Invoke-RestMethod {
    param([string]$Uri, [int]$TimeoutSec)
    if ($Uri -ne 'https://api.nuget.org/v3/index.json') { throw 'Unexpected package source index.' }
    $mock.calls.Add('index')
    @{ resources = @(@{ '@type' = 'PackageBaseAddress/3.0.0'; '@id' = 'https://fixture.invalid/content/' }) }
}

function Invoke-WebRequest {
    param([string]$Uri, [string]$Method, [int]$TimeoutSec, [switch]$SkipHttpErrorCheck)
    if ($Method -ne 'Head' -or !$SkipHttpErrorCheck -or
        $Uri -cnotmatch '^https://fixture\.invalid/content/(tdbio(?:\.cli|\.scene)?)/0\.2\.0-rc\.1/\1\.0\.2\.0-rc\.1\.nupkg$') {
        throw "Unexpected package verification request: $Method $Uri."
    }
    $id = $Matches[1]
    $mock.calls.Add("verify:$id")
    if ($mock.verifyError) { return @{ StatusCode = 403 } }
    if ($mock.delayScene -and $id -eq 'tdbio.scene') {
        $mock.delayScene = $false
        return @{ StatusCode = 404 }
    }
    @{ StatusCode = 200 }
}

function Start-Sleep {
    param([int]$Seconds)
    $mock.calls.Add("wait:$Seconds")
}

function gh {
    if ($args[0] -ne 'release' -or $args[2] -cne $env:GITHUB_REF_NAME) { throw 'Unexpected GitHub command.' }
    $action = $args[1]
    $mock.calls.Add("release:$action")
    $global:LASTEXITCODE = 0

    switch ($action) {
        'view' {
            if ($args -notcontains 'isDraft') { throw 'The release lookup must request draft status.' }
            switch ($mock.releaseState) {
                'missing' { $global:LASTEXITCODE = 1; 'release not found' }
                'forbidden' { $global:LASTEXITCODE = 1; 'HTTP 403' }
                'draft' { '{"isDraft":true}' }
                'published' { '{"isDraft":false}' }
                default { throw "Unexpected release state $($mock.releaseState)." }
            }
        }
        'create' {
            if ($mock.releaseState -ne 'missing' -or $args -notcontains '--verify-tag' -or
                $args -notcontains '--prerelease') { throw 'Wrong create flags or release state.' }
            $mock.releaseState = 'published'
        }
        'upload' {
            if ($args -notcontains '--clobber') { throw 'The retry must be able to replace existing assets.' }
            if ($mock.uploadFailure) { $global:LASTEXITCODE = 1 }
        }
        'edit' {
            if (($args -contains '--draft=false') -ne ($mock.releaseState -eq 'draft')) {
                throw 'Only an existing draft should be promoted.'
            }
            if ($args -notcontains '--prerelease') { throw 'Missing prerelease flag.' }
            $mock.releaseState = 'published'
        }
        default { throw "Unexpected GitHub action: $action." }
    }
}

function Assert-Run([string]$ExpectedFailure, [string[]]$ExpectedCalls) {
    $mock.calls = [Collections.Generic.List[string]]::new()
    $failure = ''
    $trace = ''
    try {
        & $publishScript
        & $releaseScript
    } catch {
        $failure = $_.Exception.Message
        $trace = $_.ScriptStackTrace
    }
    if ($failure -cnotlike $ExpectedFailure) { throw "Expected '$ExpectedFailure', got '$failure'.`n$trace" }
    if (($mock.calls -join ';') -cne ($ExpectedCalls -join ';')) {
        throw "Unexpected call sequence: $($mock.calls -join ';')"
    }
}

# The pushes of a run that finds the first $Published files already on NuGet.org.
function Get-Pushes([int]$Published) {
    foreach ($i in 0..($packages.Count - 1)) {
        "push:$($packages[$i])"
        if ($i -lt $Published) { "duplicate:$($packages[$i])" }
    }
}

$fixture = [IO.Directory]::CreateTempSubdirectory('tdbio-release-check-')
$oldTag = $env:GITHUB_REF_NAME
$oldKey = $env:NUGET_API_KEY
Push-Location -LiteralPath $fixture.FullName
try {
    $env:GITHUB_REF_NAME = 'v0.2.0-RC.1'
    $env:NUGET_API_KEY = 'test-only'
    $null = New-Item -ItemType Directory -Path artifacts
    # Every package and its symbols, in the order they are pushed.
    $packages = @(foreach ($id in 'TdbIO', 'TdbIO.Cli', 'TdbIO.Scene') {
        "$id.0.2.0-RC.1.nupkg"
        "$id.0.2.0-RC.1.snupkg"
    })
    foreach ($package in $packages) {
        $null = New-Item -ItemType File -Path (Join-Path artifacts $package)
    }

    $verify = @('index', 'verify:tdbio', 'verify:tdbio.cli', 'verify:tdbio.scene')
    $mock.accepted = [Collections.Generic.HashSet[string]]::new()
    $mock.releaseState = 'missing'
    $mock.pushFailure = $packages[2]
    $mock.verifyError = $false
    $mock.delayScene = $false
    $mock.uploadFailure = $false
    Assert-Run 'dotnet nuget push failed for TdbIO.Cli.*.nupkg *' @((Get-Pushes 0)[0..2])

    $mock.pushFailure = $packages[3]
    Assert-Run 'dotnet nuget push failed for TdbIO.Cli.*.snupkg *' @((Get-Pushes 2)[0..5])

    $mock.pushFailure = ''
    $mock.delayScene = $true
    Assert-Run '' (@(Get-Pushes 3) + $verify + @('wait:15', 'verify:tdbio.scene', 'release:view', 'release:create'))
    if (!$mock.accepted.SetEquals([string[]]$packages)) {
        throw 'A retry must deliver every package and its symbols.'
    }

    $mock.accepted.Clear()
    $mock.releaseState = 'draft'
    $mock.uploadFailure = $true
    Assert-Run 'gh release upload failed*' (@(Get-Pushes 0) + $verify + @('release:view', 'release:upload'))
    if ($mock.releaseState -ne 'draft') { throw 'A failed upload must leave the release in draft.' }

    $mock.uploadFailure = $false
    $retry = @(Get-Pushes $packages.Count)
    Assert-Run '' ($retry + $verify + @('release:view', 'release:upload', 'release:edit'))
    if ($mock.releaseState -ne 'published') { throw 'A successful retry must promote the draft.' }

    Assert-Run '' ($retry + $verify + @('release:view', 'release:upload', 'release:edit'))

    $mock.releaseState = 'forbidden'
    Assert-Run 'gh release view failed*HTTP 403*' ($retry + $verify + @('release:view'))

    $mock.verifyError = $true
    Assert-Run 'NuGet.org returned HTTP 403*' ($retry + @('index', 'verify:tdbio'))

    # A missing symbol package or package stops the run before anything is pushed. The built-in error names
    # the file; its wording depends on the host language, so match the name.
    foreach ($missing in $packages[5], $packages[4]) {
        [IO.File]::Delete((Join-Path $fixture.FullName "artifacts/$missing"))
        Assert-Run "*$missing*" @()
    }
} finally {
    Pop-Location
    $env:GITHUB_REF_NAME = $oldTag
    $env:NUGET_API_KEY = $oldKey
    $artifacts = Join-Path $fixture.FullName 'artifacts'
    if ([IO.Directory]::Exists($artifacts)) {
        foreach ($package in $packages) { [IO.File]::Delete((Join-Path $artifacts $package)) }
        [IO.Directory]::Delete($artifacts)
    }
    $fixture.Delete()
}

Write-Output 'Release ordering and retry tests passed.'
