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
# Embed the Explorer file icon and both size-selectable tray states.
$options = @('/nologo', '/codepage:65001', '/langversion:5', '/warnaserror+', '/optimize+', '/platform:anycpu',
    "/win32icon:$icon", "/resource:$icon,FolderSwitch.TrayIcon.ico,private",
    "/resource:$pausedIcon,FolderSwitch.PausedTrayIcon.ico,private")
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
