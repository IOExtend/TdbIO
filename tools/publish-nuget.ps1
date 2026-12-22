$ErrorActionPreference = 'Stop'

$source = 'https://api.nuget.org/v3/index.json'
$symbolPackages = 'https://globalcdn.nuget.org/symbol-packages'
$version = $env:GITHUB_REF_NAME.Substring(1)
$packageIds = @('TdbIO', 'TdbIO.Cli', 'TdbIO.Scene')
# Every package ships with its symbols; a missing file stops the run before anything is pushed.
$files = foreach ($id in $packageIds) {
  foreach ($extension in 'nupkg', 'snupkg') { Get-Item -LiteralPath "artifacts/$id.$version.$extension" }
}

# dotnet skips the symbols of a package that NuGet.org already has, so each symbol package is pushed on its own:
# a retry after a failed symbol upload still delivers it.
# --skip-duplicate passes HTTP 409 only. For symbols that can also mean an earlier upload is still being validated,
# so the verification below waits until they are downloadable.
foreach ($file in $files) {
  $options = @('--skip-duplicate')
  if ($file.Extension -eq '.nupkg') { $options += '--no-symbols' }
  dotnet nuget push $file.FullName --api-key $env:NUGET_API_KEY --source $source @options
  if ($LASTEXITCODE -ne 0) { throw "dotnet nuget push failed for $($file.Name) with exit code $LASTEXITCODE" }
}

# A successful push can still be pending NuGet.org validation. Wait for the exact versions to be downloadable.
$index = Invoke-RestMethod -Uri $source -TimeoutSec 30
$baseAddress = $index.resources | Where-Object { $_.'@type' -eq 'PackageBaseAddress/3.0.0' } | Select-Object -First 1
if (-not $baseAddress) { throw 'NuGet.org service index has no PackageBaseAddress resource.' }
$baseUrl = $baseAddress.'@id'.TrimEnd('/')
$version = $version.ToLowerInvariant()
$deadline = (Get-Date).AddMinutes(15)
$pending = @(foreach ($id in $packageIds) {
  $lowerId = $id.ToLowerInvariant()
  @{ Name = $id; Uri = "$baseUrl/$lowerId/$version/$lowerId.$version.nupkg" }
  @{ Name = "$id symbols"; Uri = "$symbolPackages/$lowerId.$version.snupkg" }
})
do {
  $pending = @(foreach ($target in $pending) {
    $response = Invoke-WebRequest -Uri $target.Uri -Method Head -TimeoutSec 30 -SkipHttpErrorCheck
    if ($response.StatusCode -eq 404) { $target }
    elseif ($response.StatusCode -ne 200) { throw "NuGet.org returned HTTP $($response.StatusCode) for $($target.Name) $version." }
  })
  if ($pending.Count -eq 0) { break }
  if ((Get-Date) -ge $deadline) {
    $names = $pending | ForEach-Object { $_.Name }
    throw "NuGet.org has not published version $version of: $($names -join ', ')."
  }
  Start-Sleep -Seconds 15
} while ($true)
