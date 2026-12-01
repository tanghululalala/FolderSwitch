param(
    [switch]$Test,
    [string]$Output = (Join-Path $PSScriptRoot 'FolderSwitch.exe')
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The .NET Framework C# compiler is unavailable.'
}

# Windows includes the framework compiler and the assemblies used here.
$source = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File | ForEach-Object FullName)
$icon = Join-Path $PSScriptRoot 'assets\FolderSwitch.ico'
$pausedIcon = Join-Path $PSScriptRoot 'assets\FolderSwitch-Paused.ico'
$updateIcon = Join-Path $PSScriptRoot 'assets\FolderSwitch-Update.ico'
$pausedUpdateIcon = Join-Path $PSScriptRoot 'assets\FolderSwitch-Paused-Update.ico'
$version = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'VERSION') -Raw).Trim()
if ($version -notmatch '^(0|[1-9][0-9]{0,4})(\.(0|[1-9][0-9]{0,4})){2}$' -or
    ($version.Split('.') | Where-Object { [int]$_ -gt 65534 })) {
    throw 'VERSION must contain a valid major.minor.patch version.'
}

# Embed the Explorer file icon and the tray states with and without an update badge.
$options = @('/nologo', '/codepage:65001', '/langversion:5', '/warnaserror+', '/optimize+', '/platform:anycpu',
    '/reference:System.Net.Http.dll', '/reference:System.Runtime.Serialization.dll',
    "/win32icon:$icon", "/resource:$icon,FolderSwitch.TrayIcon.ico,private",
    "/resource:$pausedIcon,FolderSwitch.PausedTrayIcon.ico,private",
    "/resource:$updateIcon,FolderSwitch.UpdateTrayIcon.ico,private",
    "/resource:$pausedUpdateIcon,FolderSwitch.PausedUpdateTrayIcon.ico,private")
$versionSource = Join-Path $env:TEMP ('FolderSwitchVersion-' + [Guid]::NewGuid().ToString('N') + '.cs')
try {
    # The app and Windows file properties read the same build-time version from the EXE.
    @"
using System.Reflection;
[assembly: AssemblyVersion("$version.0")]
[assembly: AssemblyFileVersion("$version.0")]
[assembly: AssemblyInformationalVersion("$version")]
"@ | Set-Content -LiteralPath $versionSource -Encoding UTF8
    $source += $versionSource
    & $compiler @options /target:winexe "/out:$Output" @source
    if ($LASTEXITCODE -ne 0) { throw "Application build failed ($LASTEXITCODE)." }
    Write-Output $Output

    if ($Test) {
        $testOutput = Join-Path $env:TEMP ('FolderSwitchTests-' + [Guid]::NewGuid().ToString('N') + '.exe')
        $checks = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'tests') -Filter '*.cs' -File | ForEach-Object FullName)
        try {
            & $compiler @options /target:exe /main:FolderSwitch.FocusSequenceTests "/out:$testOutput" @source @checks
            if ($LASTEXITCODE -ne 0) { throw "Test build failed ($LASTEXITCODE)." }
            & $testOutput
            if ($LASTEXITCODE -ne 0) { throw "Tests failed ($LASTEXITCODE)." }
        } finally {
            # A scanner can briefly lock the test executable after it exits.
            for ($attempt = 0; $attempt -lt 6 -and (Test-Path -LiteralPath $testOutput); $attempt++) {
                try {
                    Remove-Item -LiteralPath $testOutput
                } catch [System.IO.IOException] {
                    if ($attempt -eq 5) { throw }
                    Start-Sleep -Milliseconds 100
                }
            }
        }
    }
} finally {
    if (Test-Path -LiteralPath $versionSource) { Remove-Item -LiteralPath $versionSource }
}
