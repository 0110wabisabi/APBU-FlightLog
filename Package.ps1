# Build a full, self-contained release from an explicit source list.
$ErrorActionPreference = 'Stop'
$version = '1.2.6'
$name = "FlightLog-v$version-win-x64-full"
$dist = Join-Path $PSScriptRoot 'dist'
$stage = Join-Path $dist ([Guid]::NewGuid().ToString('N'))
$build = Join-Path $stage 'build'
$bundle = Join-Path $stage 'FlightLog'
$files = @('README.md','FlightLog.svg','FlightLog.ico','CHANGELOG.md','使用说明.md','Career.cs','SteamInstall.cs','Panel.cs','Journal.cs','SaveSlot.cs','Appearance.cs','Preferences.cs','Shortcuts.cs','ChatNotice.cs','FloatingLog.cs','Tests.cs','Build.cmd','Package.ps1')
New-Item -ItemType Directory -Path $build,$bundle -Force | Out-Null
foreach ($file in $files) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $build
}
Push-Location $build
try {
    & .\Build.cmd
    if ($LASTEXITCODE -ne 0) { throw "Build or tests failed ($LASTEXITCODE)" }
    $productVersion = (Get-Item -LiteralPath '.\FlightLog.exe').VersionInfo.ProductVersion
    if ($productVersion -ne $version) { throw "Version mismatch in FlightLog.exe ($productVersion)" }
    foreach ($file in ($files + 'FlightLog.exe')) {
        Copy-Item -LiteralPath (Join-Path $build $file) -Destination $bundle
    }
} finally { Pop-Location }

Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
function New-FlightLogArchive([string]$archiveName, [string[]]$contents) {
    $archive = Join-Path $dist "$archiveName.zip"
    $temp = Join-Path $stage "$archiveName.zip"
    $zip = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create, [Text.Encoding]::UTF8)
    try {
        foreach ($file in $contents) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $bundle $file), "FlightLog/$file") | Out-Null
        }
    } finally { $zip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead($temp)
    try {
        $expected = $contents | ForEach-Object { "FlightLog/$_" }
        $entries = $zip.Entries | ForEach-Object { $_.FullName.Replace('\','/') }
        if (Compare-Object $expected $entries) { throw "Unexpected archive contents" }
    } finally { $zip.Dispose() }
    Copy-Item -LiteralPath $temp -Destination $archive -Force
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $archiveName.zip" | Set-Content -LiteralPath "$archive.sha256" -Encoding ascii
    Write-Output "$archive ($hash)"
}
New-FlightLogArchive $name ($files + 'FlightLog.exe')
New-FlightLogArchive "FlightLog-v$version-win-x64-portable" @('FlightLog.exe','使用说明.md')
