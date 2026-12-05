function Read-Nuspec([System.IO.Compression.ZipArchive]$Package, [string]$Id) {
    $entry = $Package.GetEntry("$Id.nuspec")
    if (-not $entry) { throw "$Id package has no $Id.nuspec" }
    $reader = [System.IO.StreamReader]::new($entry.Open())
    try { return [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
}

function Assert-SceneDependencies([xml]$Nuspec, [string]$Version, [string[]]$Frameworks) {
    if ($Frameworks.Count -eq 0) { throw 'TdbIO.Scene contains no library assemblies' }
    $groups = $Nuspec.SelectNodes("//*[local-name()='dependencies']/*[local-name()='group']")
    foreach ($framework in $Frameworks) {
        $group = @($groups | Where-Object { $_.GetAttribute('targetFramework') -eq $framework })
        if ($group.Count -ne 1) { throw "TdbIO.Scene needs one dependency group for $framework" }
        $dependencies = $group[0].SelectNodes("*[local-name()='dependency']")

        # The exact version is set by a private NuGet target and can silently fall back to a range.
        $engine = @($dependencies | Where-Object { $_.GetAttribute('id') -eq 'TdbIO' })
        if ($engine.Count -ne 1 -or $engine[0].GetAttribute('version') -cne "[$Version]") {
            throw "TdbIO.Scene for $framework must depend on exactly TdbIO [$Version]"
        }

        # NU5104 is disabled for the prerelease upper bound. Check that the lower bound is stable.
        $scene = @($dependencies | Where-Object { $_.GetAttribute('id') -eq 'IOScene' })
        if ($scene.Count -ne 1) { throw "TdbIO.Scene for $framework must depend on IOScene" }
        $range = $scene[0].GetAttribute('version')
        $lower = $range.TrimStart('[', '(').Split(',')[0].Trim()
        if ($lower -eq '' -or $lower.Contains('-')) {
            throw "TdbIO.Scene for $framework depends on IOScene '$range', whose lower bound is missing or a preview"
        }
    }

    # nuget.org refuses metadata and some one-part prerelease labels that dotnet pack accepts.
    foreach ($dependency in $Nuspec.SelectNodes("//*[local-name()='dependency']")) {
        $range = $dependency.GetAttribute('version')
        foreach ($bound in $range.Trim('[', ']', '(', ')').Split(',')) {
            $bound = $bound.Trim()
            $label = if ($bound.Contains('-')) { $bound.Substring($bound.IndexOf('-') + 1) } else { '' }
            if ($bound.Contains('+') -or ($label -ne '' -and -not $label.Contains('.') -and $label -notmatch '^[a-z][0-9a-z-]*$')) {
                throw "TdbIO.Scene depends on $($dependency.GetAttribute('id')) '$range', whose bound '$bound' nuget.org refuses"
            }
        }
    }
}

function Assert-PackageDependencies([string]$Output, [string]$Version) {
    $enginePackage = [System.IO.Compression.ZipFile]::OpenRead((Join-Path $Output "TdbIO.$Version.nupkg"))
    try {
        $engineManifest = Read-Nuspec $enginePackage 'TdbIO'
        if ($engineManifest.SelectNodes("//*[local-name()='dependency']").Count -ne 0) {
            throw 'The TdbIO engine package must have no runtime package dependencies'
        }
    } finally {
        $enginePackage.Dispose()
    }

    $scenePackage = [System.IO.Compression.ZipFile]::OpenRead((Join-Path $Output "TdbIO.Scene.$Version.nupkg"))
    try {
        $frameworks = @(foreach ($entry in $scenePackage.Entries) {
            if ($entry.FullName -match '^lib/([^/]+)/TdbIO\.Scene\.dll$') { $Matches[1] }
        })
        Assert-SceneDependencies (Read-Nuspec $scenePackage 'TdbIO.Scene') $Version $frameworks
    } finally {
        $scenePackage.Dispose()
    }
}
