param([string]$Dotnet='dotnet',[Parameter(Mandatory)][string]$WixBin,[string]$Destino=(Join-Path $PSScriptRoot '../dist'))
$ErrorActionPreference='Stop'
$src=(Resolve-Path "$PSScriptRoot/..").Path
$dest=[IO.Path]::GetFullPath($Destino)
$publish=Join-Path $dest 'publicacao'
New-Item -ItemType Directory -Path $dest -Force | Out-Null
function Executar([string]$programa,[string[]]$argumentos){& $programa @argumentos;if($LASTEXITCODE -ne 0){throw "Falha em $programa (código $LASTEXITCODE)."}}
Executar $Dotnet @('publish',"$src/Desktop/Desktop.csproj",'-c','Release','-r','win-x64','--self-contained','true','-m:1','-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true','-p:EnableCompressionInSingleFile=true','-p:DebugType=None','-p:UseSharedCompilation=false','-o',$publish)
Executar "$WixBin/candle.exe" @('-nologo',"-dSource=$src","-dPublish=$publish",'-out',"$dest/Produto.wixobj","$src/installer/Produto.wxs")
Executar "$WixBin/light.exe" @('-nologo','-sval','-spdb','-out',"$dest/Triticum.msi","$dest/Produto.wixobj")
Executar "$WixBin/candle.exe" @('-nologo','-ext',"$WixBin/WixBalExtension.dll","-dSource=$src","-dInstaller=$dest",'-out',"$dest/Setup.wixobj","$src/installer/Setup.wxs")
Executar "$WixBin/light.exe" @('-nologo','-spdb','-ext',"$WixBin/WixBalExtension.dll",'-out',"$dest/Triticum-Administratio-v1.12-Setup.exe","$dest/Setup.wixobj")
Get-FileHash "$dest/Triticum-Administratio-v1.12-Setup.exe","$publish/Triticum.exe"
