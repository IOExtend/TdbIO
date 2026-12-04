$ErrorActionPreference = 'Stop'

$source = 'https://api.nuget.org/v3/index.json'
$version = $env:GITHUB_REF_NAME.Substring(1)
$packageIds = @('TdbIO', 'TdbIO.Cli', 'TdbIO.Scene')
$packages = foreach ($id in $packageIds) { Get-Item -LiteralPath "artifacts/$id.$version.nupkg" }

foreach ($package in $packages) {
  dotnet nuget push $package.FullName --api-key $env:NUGET_API_KEY --source $source --skip-duplicate
  if ($LASTEXITCODE -ne 0) { throw "dotnet nuget push failed for $($package.Name) with exit code $LASTEXITCODE" }
}

# A successful push can still be pending NuGet.org validation. Wait for the exact versions to be downloadable.
$index = Invoke-RestMethod -Uri $source -TimeoutSec 30
$baseAddress = $index.resources | Where-Object { $_.'@type' -eq 'PackageBaseAddress/3.0.0' } | Select-Object -First 1
if (-not $baseAddress) { throw 'NuGet.org service index has no PackageBaseAddress resource.' }
$baseUrl = $baseAddress.'@id'.TrimEnd('/')
$version = $version.ToLowerInvariant()
$deadline = [DateTimeOffset]::UtcNow.AddMinutes(15)
$pending = $packageIds
do {
  $pending = @(foreach ($id in $pending) {
    $lowerId = $id.ToLowerInvariant()
    $uri = "$baseUrl/$lowerId/$version/$lowerId.$version.nupkg"
    $response = Invoke-WebRequest -Uri $uri -Method Head -TimeoutSec 30 -SkipHttpErrorCheck
    if ($response.StatusCode -eq 404) { $id }
    elseif ($response.StatusCode -ne 200) { throw "NuGet.org returned HTTP $($response.StatusCode) for $id $version." }
  })
  if ($pending.Count -eq 0) { break }
  if ([DateTimeOffset]::UtcNow -ge $deadline) {
    throw "NuGet.org has not published version $version of: $($pending -join ', ')."
  }
  Start-Sleep -Seconds 15
} while ($true)
