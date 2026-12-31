import bpy
from pathlib import Path
folder=Path.cwd()/'obj'/'blendtest'
folder.mkdir(parents=True, exist_ok=True)
pic=bpy.data.images.new("Muestra",width=8,height=8)
pic.filepath_raw=str(folder/'foto.png')
pic.file_format="PNG"
pic.save()
bpy.data.images.remove(pic)
pic=bpy.data.images.load(str(folder/'foto.png'))
pic.use_fake_user=True
pic.filepath="//foto.png"
for name,compress in [('plain',False),('zstd',True)]:
    bpy.ops.wm.save_as_mainfile(filepath=str(folder/(name+'.blend')),compress=compress,relative_remap=False)
