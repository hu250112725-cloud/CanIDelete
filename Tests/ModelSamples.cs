using System;
using System.Collections.Generic;
internal static class ModelSamples
{
    internal static readonly Dictionary<string,string> Data = CreateSamples();
    private static Dictionary<string, string> CreateSamples()
    {
        const string fbx = """
            ; FBX 7.4.0 project file
            FBXHeaderExtension:  {
                FBXHeaderVersion: 1003
            }
            Objects:  {
                Video: 1000, "Video::asset", "Clip" {
                    Type: "Clip"
                    Properties70:  {
                        P: "Path", "KString", "XRefUrl", "", "art/asset.png"
                    }
                    UseMipMap: 0
                    Filename: "art/asset.png"
                    RelativeFilename: "art/asset.png"
                }
            }
            """;

        const string usda = """
            #usda 1.0
            (
                defaultPrim = "Root"
            )

            def Xform "Root"
            {
                asset inputs:file = @art/asset.png@
            }
            """;

        const string vrml = """
            #VRML V2.0 utf8
            Shape {
              appearance Appearance {
                texture ImageTexture { url "art/asset.png" }
              }
              geometry Box { }
            }
            """;

        const string inventor = """
            #Inventor V2.1 ascii
            Separator {
              Texture2 { filename "art/asset.png" }
              Cube { }
            }
            """;

        const string pov = """
            // POV-Ray scene
            camera { location <0, 1, -4> look_at <0, 0, 0> }
            plane { y, 0
              pigment { image_map { png "art/asset.png" map_type 0 } }
            }
            """;

        const string inc = """
            // POV-Ray include file
            #declare AssetPigment = pigment { image_map { png "art/asset.png" } }
            """;

        const string scad = """
            // OpenSCAD model
            surface(file = "art/asset.png", center = true, invert = true);
            """;

        const string pbrt = """
            # pbrt scene
            LookAt 0 0 5  0 0 0  0 1 0
            Camera "perspective"
            WorldBegin
            Texture "albedo" "spectrum" "imagemap" "string filename" "art/asset.png"
            """;

        const string rib = """
            ##RenderMan RIB
            WorldBegin
              ReadArchive "art/asset.png"
            WorldEnd
            """;

        const string mi = """
            # mental ray scene
            color texture "asset_tex" "art/asset.png"
            """;

        const string lux = """
            # LuxRender scene
            WorldBegin
            Texture "albedo" "color" "imagemap" "string filename" ["art/asset.png"]
            WorldEnd
            """;

        const string rad = """
            # Radiance scene
            void colorpict asset_pic
            7 noop noop noop art/asset.png . pic_u pic_v
            0
            0
            """;

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [".fbx"] = fbx,
            [".usd"] = usda,
            [".wrl"] = vrml,
            [".vrml"] = vrml,
            [".iv"] = inventor,
            [".pov"] = pov,
            [".inc"] = inc,
            [".scad"] = scad,
            [".pbrt"] = pbrt,
            [".rib"] = rib,
            [".mi"] = mi,
            [".lux"] = lux,
            [".lxs"] = lux,
            [".rad"] = rad,
        };
    }
}
