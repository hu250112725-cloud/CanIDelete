# Optional public test files, never distributed in the application or source archive.
$ErrorActionPreference='Stop'
if (!(Test-Path 'CanIDelete.csproj')) {throw 'Ejecuta desde la raíz del proyecto.'}
$folder=(New-Item -ItemType Directory obj/FormatSamples08 -Force).FullName
function Get-VerifiedFixture([string]$name,[string]$relative,[string]$sha) {
    $path=Join-Path $folder $name
    if (Test-Path -LiteralPath $path) {
        if ((Get-FileHash -LiteralPath $path).Hash -ne $sha) {throw "Huella inesperada en $name"}
        return
    }
    $temp=Join-Path $folder ([guid]::NewGuid().ToString('N') + '.tmp')
    try {
        Invoke-WebRequest -Uri "https://raw.githubusercontent.com/$relative" -OutFile $temp -TimeoutSec 60
        if ((Get-FileHash -LiteralPath $temp).Hash -ne $sha) {throw "Huella inesperada en $name"}
        Move-Item -LiteralPath $temp -Destination $path
    } finally {
        if(Test-Path -LiteralPath $temp){Remove-Item -LiteralPath $temp}
    }
}
Get-VerifiedFixture 'test-data_document_hyperlink.doc' 'apache/poi/081f4e6a1cde9da263685dc973002e6656845598/test-data/document/hyperlink.doc' '090C1E410CF91552C91E50585031900C48C659FBB9EFE54BF12A35137B86B7E6'
Get-VerifiedFixture 'test-data_document_test-fields.doc' 'apache/poi/081f4e6a1cde9da263685dc973002e6656845598/test-data/document/test-fields.doc' '28BDBDDDC080402133BC5267133962FF99415BF060BD966B7B3CF8A847633CA3'
Get-VerifiedFixture 'test-data_slideshow_WithLinks.ppt' 'apache/poi/081f4e6a1cde9da263685dc973002e6656845598/test-data/slideshow/WithLinks.ppt' '9FCE2AA1EAFEAB3AF09C1B715B9B5BB102B1725737391B8BE35A8A0CED7CCCBA'
Get-VerifiedFixture 'test-data_spreadsheet_HyperlinksOnManySheets.xls' 'apache/poi/081f4e6a1cde9da263685dc973002e6656845598/test-data/spreadsheet/HyperlinksOnManySheets.xls' 'E03DDD49D757AF31B897FFCC394D733131DC28AB484F9CCA484351810D0935AF'
Get-VerifiedFixture 'test-data_spreadsheet_WithHyperlink.xls' 'apache/poi/081f4e6a1cde9da263685dc973002e6656845598/test-data/spreadsheet/WithHyperlink.xls' 'C85CC593FC2FDB5BB4F0E35B0F150C7F79D9772B13DAC2FA3F25EC162D2CFD5A'
Get-VerifiedFixture 'test-data_spreadsheet_WithTwoHyperLinks.xls' 'apache/poi/081f4e6a1cde9da263685dc973002e6656845598/test-data/spreadsheet/WithTwoHyperLinks.xls' '139A3ACE5945FD0A1E498DD6482365B4F7F2281C879B8DCD15E10B5FB0963AA9'
Get-VerifiedFixture 'test_models_Collada_duck.dae' 'assimp/assimp/e25729f2a0d3ba1678c01493c32ec0a22de460f1/test/models/Collada/duck.dae' '3545F5D7E99AE38A961B615BE26BB64F1D5AE2B38F94D522ACCF48EF6161D815'
Get-VerifiedFixture 'test_models_Collada_cube_UTF16LE.dae' 'assimp/assimp/e25729f2a0d3ba1678c01493c32ec0a22de460f1/test/models/Collada/cube_UTF16LE.dae' '38A573CA9E4C609D005D98699CCC94CC78C12474267C0534D0087F56D71A0A32'
Get-VerifiedFixture 'test_models_Collada_earthCylindrical.DAE' 'assimp/assimp/e25729f2a0d3ba1678c01493c32ec0a22de460f1/test/models/Collada/earthCylindrical.DAE' '161530E2FDB0F0BAADE0CA841CD9F1742600899C738B3FCE81381E60248290FC'
Get-VerifiedFixture 'test_models_FBX_embedded_ascii_box.FBX' 'assimp/assimp/e25729f2a0d3ba1678c01493c32ec0a22de460f1/test/models/FBX/embedded_ascii/box.FBX' '88CE2946D940FF4D532D2C80CEF6AF1C0B3D67C527BB854C29E8AFA37ABDB87C'
Get-VerifiedFixture 'test_models_FBX_box.fbx' 'assimp/assimp/e25729f2a0d3ba1678c01493c32ec0a22de460f1/test/models/FBX/box.fbx' 'AD2D79FE89D4D646BC7930DC952EB28E69976A321B387BF7851ECD3F37E667F8'
