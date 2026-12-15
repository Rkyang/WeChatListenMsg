param([string]$Destination = (Join-Path (Split-Path -Parent $PSScriptRoot) 'listenMsg.exe'))

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | ForEach-Object FullName)
$manifest = Join-Path $PSScriptRoot 'listenMsg.manifest'
$framework = Split-Path $compiler
$metadata = Join-Path $env:WINDIR 'System32\WinMetadata'
$references = @('/reference:System.Xml.Linq.dll', '/reference:System.Runtime.WindowsRuntime.dll', "/reference:$framework\System.Runtime.dll")
foreach ($name in @('Media', 'Graphics', 'Foundation', 'Globalization', 'Storage')) {
    $references += "/reference:$metadata\Windows.$name.winmd"
}
foreach ($name in @('UIAutomationClient', 'UIAutomationTypes', 'WindowsBase')) {
    $assembly = Get-ChildItem -LiteralPath "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\$name" -Filter "$name.dll" -Recurse | Select-Object -First 1
    $references += "/reference:$($assembly.FullName)"
}
& $compiler /nologo /warn:4 /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$Destination" "/win32manifest:$manifest" @references @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'listenMsg.exe.config') -Destination "$Destination.config" -Force
