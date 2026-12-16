param([string]$Destination = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference='Stop'
$project=Join-Path $PSScriptRoot 'FlectenGateway.csproj'
$publish=Join-Path $PSScriptRoot 'bin\jullyapi-1.5.1-x64'
$archive=Join-Path $PSScriptRoot 'bin\payload.zip'
$null=New-Item -ItemType Directory -Force -Path $Destination
$exe=Join-Path (Resolve-Path $Destination).Path 'JullyApi-Setup-1.5.1-x64.exe'
dotnet publish $project -c Release -r win-x64 --self-contained true -p:DebugType=None -p:SatelliteResourceLanguages=ru -o $publish
if($LASTEXITCODE){throw 'Publish failed'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
if(Test-Path $archive){Remove-Item -LiteralPath $archive}
[IO.Compression.ZipFile]::CreateFromDirectory($publish,$archive)
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/win32icon:$PSScriptRoot\gateway.ico" "/resource:$archive,payload" /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.CSharp.dll "/out:$exe" "$PSScriptRoot\Setup.cs"
if($LASTEXITCODE){throw 'Setup build failed'}
& $exe /verify | Out-Null
if($LASTEXITCODE){throw 'Setup extraction failed'}
Get-FileHash $exe










