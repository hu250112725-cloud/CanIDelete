# Optional external format checks. Fixtures stay in obj and are never packaged.
$ErrorActionPreference='Stop'
if (!(Test-Path 'CanIDelete.csproj')) {throw 'Ejecuta desde la raíz del proyecto.'}
$dir=New-Item -ItemType Directory obj/AdobeSamples -Force
function Get-CheckedSample([string]$name,[string]$relative,[string]$hash) {
    $out=Join-Path $dir.FullName $name
    $tmp=Join-Path $dir.FullName ([guid]::NewGuid().ToString()+'.part')
    Invoke-WebRequest -Uri ("https://raw.githubusercontent.com/"+$relative) -OutFile $tmp -TimeoutSec 40
    if ((Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash -ne $hash) {throw "Contenido inesperado en $name"}
    Copy-Item -LiteralPath $tmp -Destination $out -Force
    Remove-Item -LiteralPath $tmp
}
$base='psd-tools/psd-tools/a1525d4730bef6cdd4abbe210c6043966f64f7ae/tests/psd_files'
Get-CheckedSample 'placed.psb' "$base/placedLayer.psb" '066EEB1BCE9C123FFCB57F380D9A51E0687024FDD264904ED3A44C3D5666490C'
Get-CheckedSample 'placed.psd' "$base/placedLayer.psd" '69EA01BF88CB85C48D3A78C3BB9E06AE141C9C9FC6A88267EAE95C315E16180E'
Get-CheckedSample 'object.psb' "$base/smart-object-slice.psb" '4DFEA68F5D42BD663BB8E9A375A5EB19622FB06B340ACC22C6DE1536B878F9F3'
Get-CheckedSample 'v8.psd' "$base/smart-object-v8.psd" '7952B3052B262510A0984AB2DBD2AF08B02DCD989AB5FBF0307B0E676AE6E9B5'
Get-CheckedSample 'linked.psd' 'Agamnentzar/ag-psd/bb2d86a1cf270a54dd866106ce80869513685d51/test/read/linked-layers/src.psd' '1522D2B37AB3CB19275DD82B671FBBF429C7CC38D0230A582069332792FB0013'
Get-CheckedSample 'test.prproj' 'supercuts/prproj-rs/e5fc5e59e9d838f4a8439603e23b574407d36306/test_files/test.zipped.prproj' '32C1A5D342D2310B5259392E830CC66BA63307DC291DB2D872D5A3EE03FBCD75'
