# Run from the repository root in PowerShell 7 on Windows.
param([string] $SigningThumbprint,[string] $TimestampServer)
$ErrorActionPreference='Stop'
function Set-ReleaseSignature([string] $file) {
    if (!$SigningThumbprint) { return }
    if (!$TimestampServer -or $SigningThumbprint -notmatch '^[A-Fa-f0-9]{40}$') { throw 'Se requiere la huella del certificado y la URL de sellado de tiempo.' }
    $cert=Get-Item -LiteralPath "Cert:\CurrentUser\My\$SigningThumbprint"
    $result=Set-AuthenticodeSignature -FilePath $file -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $TimestampServer
    if ($result.Status -ne 'Valid' -or !$result.TimeStamperCertificate) { throw "No se pudo validar la firma de $file." }
}
$PSNativeCommandUseErrorActionPreference=$true
if (!(Test-Path 'CanIDelete.csproj')) {throw 'Abre la raíz del proyecto.'}
# Always bundle in a clean directory. A pre-existing file can have a future timestamp.
$staging=Join-Path $PWD ("obj/publish-"+[guid]::NewGuid().ToString("N"))
dotnet publish CanIDelete.csproj -c Release -r win-x64 --self-contained true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $staging
$binary=Get-Item (Join-Path $staging 'CanIDelete.exe')
$expected=([xml](Get-Content CanIDelete.csproj -Raw)).Project.PropertyGroup.Version
if ($binary.VersionInfo.FileVersion -ne "$expected.0") {throw "El ejecutable no coincide con la versión $expected"}
New-Item -Force -ItemType Directory dist/win-x64 | Out-Null
Copy-Item -LiteralPath $binary.FullName -Destination dist/win-x64/CanIDelete.exe -Force
Set-ReleaseSignature 'dist/win-x64/CanIDelete.exe'
if (!(Test-Path 'obj/tools/wix.exe')) {dotnet tool install wix --version 5.0.2 --tool-path obj/tools --allow-roll-forward}
if (!(Test-Path '.wix/extensions/WixToolset.UI.wixext/5.0.2')) {obj/tools/wix extension add WixToolset.UI.wixext/5.0.2}
$nuget=if ($env:NUGET_PACKAGES) {$env:NUGET_PACKAGES} else {Join-Path $HOME '.nuget/packages'}
$runtime=(Get-Content obj/project.assets.json -Raw | ConvertFrom-Json -AsHashtable).project.frameworks.Values.downloadDependencies | Where-Object name -eq 'Microsoft.NETCore.App.Runtime.win-x64' | Select-Object -First 1
$version=([regex]::Match($runtime.version,'\d+\.\d+\.\d+')).Value
$license=Get-Content LICENSE -Raw
$notice=Get-Content NOTICE -Raw
$zstdMit=@'
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
'@
$rtf='{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}\f0\fs20 CanIDelete 0.6.0\par Instala la aplicaci\''f3n para el usuario actual y agrega Analizar con CanIDelete al men\''fa contextual de archivos y carpetas.\par\par '+($notice -replace '\r?\n','\par ')+'\par\par '+($license -replace '\r?\n','\par ')+'}'
Set-Content -Encoding ascii obj/License.rtf $rtf
@($notice,$license,"PdfPig 0.1.16 - https://github.com/UglyToad/PdfPig","Copyright PdfPig contributors. Apache License, Version 2.0.",(Get-Content Packaging/Apache-2.0.txt -Raw),"ZstdSharp.Port 0.8.8 - https://github.com/oleg-st/ZstdSharp","Copyright Oleg Stepanischev 2026",$zstdMit, (Get-Content "$nuget/microsoft.netcore.app.runtime.win-x64/$version/LICENSE.TXT" -Raw), (Get-Content "$nuget/microsoft.windowsdesktop.app.runtime.win-x64/$version/LICENSE" -Raw), (Get-Content "$nuget/microsoft.netcore.app.runtime.win-x64/$version/THIRD-PARTY-NOTICES.TXT" -Raw)) | Set-Content -Encoding utf8 dist/win-x64/NOTICE.txt
obj/tools/wix build Packaging/CanIDelete.wxs -arch x64 -ext WixToolset.UI.wixext -culture es-ES -intermediateFolder obj/installer -pdbtype none -o dist/CanIDelete-0.6.0-x64.msi
Set-ReleaseSignature 'dist/CanIDelete-0.6.0-x64.msi'
Copy-Item dist/win-x64/CanIDelete.exe "dist/CanIDelete-$expected.exe" -Force
Copy-Item dist/win-x64/NOTICE.txt dist/NOTICE.txt -Force
Compress-Archive -LiteralPath dist/win-x64/CanIDelete.exe,dist/win-x64/NOTICE.txt -DestinationPath dist/CanIDelete-0.6.0-portable.zip -Force
Get-FileHash -Algorithm SHA256 -LiteralPath dist/CanIDelete-0.6.0-x64.msi,dist/CanIDelete-0.6.0-portable.zip |
    ForEach-Object { "$($_.Hash.ToLowerInvariant())  $([IO.Path]::GetFileName($_.Path))" } | Set-Content -Encoding ascii dist/SHA256SUMS.txt
