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
foreach ($file in $files) {
  if ($file.Extension -eq '.nupkg') {
    dotnet nuget push $file.FullName --api-key $env:NUGET_API_KEY --source $source --skip-duplicate --no-symbols
    if ($LASTEXITCODE -ne 0) { throw "dotnet nuget push failed for $($file.Name) with exit code $LASTEXITCODE" }
    continue
  }
  # NuGet.org answers 409 while an earlier upload of the same symbols is still being validated; unlike a duplicate
  # package, that does not mean the symbols are available. Let the verification below wait for them.
  $pushOutput = dotnet nuget push $file.FullName --api-key $env:NUGET_API_KEY --source $source 2>&1
  $exitCode = $LASTEXITCODE
  $pushOutput | ForEach-Object { Write-Host $_ }
  if ($exitCode -ne 0 -and ($pushOutput | Out-String) -notmatch '\b409\b') {
    throw "dotnet nuget push failed for $($file.Name) with exit code $exitCode"
  }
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
