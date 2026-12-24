param([Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference='Stop';New-Item -ItemType Directory -Force -Path $Output|Out-Null
$repo=Split-Path (Split-Path $PSScriptRoot -Parent) -Parent;$net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319';$meta=Join-Path $env:WINDIR 'System32\WinMetadata'
$refs=@('Windows.Foundation','Windows.Media','Windows.Storage','Windows.Graphics','Windows.UI')|ForEach-Object{'/reference:'+(Join-Path $meta ($_+'.winmd'))}
$refs+=@('System.Runtime.WindowsRuntime.dll','System.Runtime.dll','System.Threading.Tasks.dll','System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll')|ForEach-Object{'/reference:'+(Join-Path $net $_)}
& (Join-Path $net 'csc.exe') /nologo /target:exe /platform:x64 ('/out:'+(Join-Path $Output 'VideoCutTests.exe')) $refs (Join-Path $repo 'VideoCut.cs') (Join-Path $PSScriptRoot 'VideoCutTests.cs')
if($LASTEXITCODE -ne 0){throw 'Cut test build failed'}
Get-ChildItem -LiteralPath $Output -Filter 'film*'|Remove-Item
& (Join-Path $Output 'VideoCutTests.exe') $Output
exit $LASTEXITCODE
