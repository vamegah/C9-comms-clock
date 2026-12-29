[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PublishDirectory,

    [string]$InstallDirectory = (Join-Path $env:LOCALAPPDATA 'Programs\C9CommsClock'),

    [string]$ShortcutDirectory = (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs')
)

$ErrorActionPreference = 'Stop'

$source = (Resolve-Path -LiteralPath $PublishDirectory).Path
$target = [System.IO.Path]::GetFullPath($InstallDirectory)
$shortcutRoot = [System.IO.Path]::GetFullPath($ShortcutDirectory)

$sourcePrefix = $source.TrimEnd('\') + '\'
$targetPrefix = $target.TrimEnd('\') + '\'
$pathsOverlap = [string]::Equals(
    $source.TrimEnd('\'),
    $target.TrimEnd('\'),
    [System.StringComparison]::OrdinalIgnoreCase
) -or $target.StartsWith($sourcePrefix, [System.StringComparison]::OrdinalIgnoreCase) `
    -or $source.StartsWith($targetPrefix, [System.StringComparison]::OrdinalIgnoreCase)

if ($pathsOverlap) {
    throw 'The publish and install directories must not overlap.'
}

$requiredFiles = @(
    'C9-CommsClock.exe',
    'src\appsettings.json',
    'locales\en.json',
    'data\fixtures\manifest.json'
)

foreach ($relativePath in $requiredFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $source $relativePath) -PathType Leaf)) {
        throw "The publish directory is missing required file: $relativePath"
    }
}

New-Item -ItemType Directory -Path $target -Force | Out-Null
Get-ChildItem -LiteralPath $source -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $target -Recurse -Force
}

$dataDirectory = Join-Path $target 'data'
New-Item -ItemType Directory -Path $dataDirectory -Force | Out-Null
New-Item -ItemType Directory -Path $shortcutRoot -Force | Out-Null

$shortcutPath = Join-Path $shortcutRoot 'C9 CommsClock.lnk'
$shell = $null
try {
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = Join-Path $target 'C9-CommsClock.exe'
    $shortcut.WorkingDirectory = $target
    $shortcut.Save()
}
finally {
    if ($null -ne $shell) {
        [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
    }
}

Write-Output "Installed C9 CommsClock for the current user at $target."
