using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.Nodleihi.MapSelection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>A deliberately composed miniature archipelago; source game art remains untouched.</summary>
    public static class MapSelectionWorldBuilder
    {
        private const string Art = "Assets/_Project/Art/UI/MapSelection/WorldV2";
        private const string Synty = "Assets/Synty/PolygonNatureBiomes/PNB_Tropical_Jungle/Prefabs/";
        private const string Egypt = "Assets/CGM_EgyptPack/Prefabs/";
        private const int WorldLayer = 29;
        private static readonly Dictionary<Material, Material> MaterialCopies = new Dictionary<Material, Material>();
        private static System.Random random;
        private static Material sand, grass, stone, dune, duneShade, gold, timber, foam;
        private static int meshId;

        public static MapDioramaRig Build()
        {
            Directory.CreateDirectory(Art + "/Materials");
            Directory.CreateDirectory(Art + "/Meshes");
            AssetDatabase.Refresh();
            random = new System.Random(180182);
            meshId = 0;
            MaterialCopies.Clear();
            sand = Lit("River champagne sand", new Color(.60f, .52f, .35f));
            grass = Lit("Jungle moss floor", new Color(.16f, .35f, .085f));
            stone = Lit("Warm sculpted limestone", new Color(.48f, .49f, .35f));
            dune = Lit("Sunlit honey dunes", new Color(.68f, .47f, .29f));
            duneShade = Lit("Pyramid sandstone", new Color(.65f, .43f, .25f));
            gold = Lit("Helios gold", new Color(1, .72f, .16f), .36f, .55f);
            timber = Lit("Warm raft timber", new Color(.32f, .15f, .065f));
            foam = Lit("Falls whitewater", new Color(.72f, .96f, .92f), .1f);

            var root = new GameObject("Map selection • the gods' archipelago");
            var rig = root.AddComponent<MapDioramaRig>();
            Transform world = root.transform;
            BuildAtmosphere(world);
            Transform river = Group("01 • Poseidon's river • actual Synty tropical art", world, new Vector3(-9, 0, 1));
            BuildRiver(river, rig);
            Transform desert = Group("02 • Helios' dunes • Egyptian expedition", world, new Vector3(18, 0, 15));
            BuildDesert(desert);
            BuildMysteryIsland(world);

            var cameraObject = Group("Presentation camera • layer 29 only", world, Vector3.zero).gameObject;
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.58f, .83f, .88f);
            camera.cullingMask = 1 << WorldLayer;
            camera.fieldOfView = 46;
            camera.nearClipPlane = .15f;
            camera.farClipPlane = 480;
            camera.allowHDR = true;
            camera.allowMSAA = true;
            camera.depth = -20;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.requiresDepthTexture = true;
            data.requiresColorTexture = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            data.volumeLayerMask = 1 << WorldLayer;
            rig.lens = camera;
            rig.overview = Pose(world, "Overview • both destinations", new Vector3(-5, 33, -54), new Vector3(-4, 2, 8));
            rig.closeups = new[]
            {
                Pose(world, "River • enter the waterfall cove", new Vector3(-13, 13, -23), new Vector3(-15, 2.6f, 6)),
                Pose(world, "Desert • beneath the sun pyramid", new Vector3(13, 14, -16), new Vector3(10, 3.5f, 15))
            };
            camera.transform.SetPositionAndRotation(rig.overview.position, rig.overview.rotation);
            SetLayer(world);
            MapSelectionEnvironment.Apply(rig);
            MapSelectionComposition.Apply(rig);
            MapSelectionDesertLandmarks.Apply(rig);
            MapSelectionCoastRefinement.Apply(rig);
            MapSelectionBuilder.ConfigureWorldPicking(rig);
            return rig;
        }

        private static void BuildAtmosphere(Transform root)
        {
            var sunObject = Group("Warm sun • isolated shadow casting", root, new Vector3(-25, 38, -20)).gameObject;
            sunObject.transform.localRotation = Quaternion.Euler(43, -32, 0);
            var sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, .90f, .73f);
            sun.intensity = 1.35f;
            sun.cullingMask = 1 << WorldLayer;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .78f;
            sun.shadowBias = .035f;
            sun.shadowNormalBias = .20f;
            sun.shadowCustomResolution = 2048;
            Fill(root, "Cool sky bounce", new Vector3(-18, 14, -10), new Color(.58f, .83f, 1), 9, 48);
            Fill(root, "Sand reflected warmth", new Vector3(18, 12, -1), new Color(1, .84f, .65f), 6, 42);
            var grade = Group("Only the diorama camera • filmic colour", root, Vector3.zero).gameObject.AddComponent<Volume>();
            grade.isGlobal = true;
            grade.priority = 20;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var colorGrade = profile.Add<ColorAdjustments>();
            colorGrade.saturation.Override(-8);colorGrade.contrast.Override(5);
            string profilePath=Art+"/World colour.asset";
            // Profile components are sub-assets so the camera grade survives prefab reloads.
            var savedProfile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if(savedProfile)
            {
                foreach(var component in savedProfile.components.ToArray())Object.DestroyImmediate(component,true);
                savedProfile.components.Clear();
                foreach(var component in profile.components){savedProfile.components.Add(component);AssetDatabase.AddObjectToAsset(component,savedProfile);}
                Object.DestroyImmediate(profile);EditorUtility.SetDirty(savedProfile);
            }
            else
            {
                AssetDatabase.CreateAsset(profile,profilePath);
                foreach(var component in profile.components)AssetDatabase.AddObjectToAsset(component,profile);
                savedProfile=profile;
            }
            grade.sharedProfile=savedProfile;

            var sky = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sky.name = "Local sky dome • no global sky settings";
            sky.transform.SetParent(root, false);
            sky.transform.localScale = Vector3.one * 600;
            Object.DestroyImmediate(sky.GetComponent<Collider>());
            var skyMat = new Material(Shader.Find("Noddsay/MapSelection/World Sky"));
            sky.GetComponent<Renderer>().sharedMaterial = Save(skyMat, Art + "/Materials/Local sky.mat");
            sky.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            sky.GetComponent<Renderer>().receiveShadows = false;

            var ocean = new Material(Shader.Find("Noddsay/MapSelection/Quiet Sea"));
            var sea = Grid("Horizon ocean", root, 360, 360, 70, 70, (x,z)=>-.22f, (x,z)=>0,
                new[] { Save(ocean, Art + "/Materials/Ocean.mat") });
            sea.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void Fill(Transform root, string name, Vector3 position, Color color, float intensity, float range)
        {
            var light = Group(name, root, position).gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.cullingMask = 1 << WorldLayer;
            light.shadows = LightShadows.None;
        }

        private static float RiverX(float z) => Mathf.Sin(z * .24f) * 1.8f + z * .18f;
        private static float RiverWidth(float z) => 2.0f + .38f * Mathf.Cos(z * .3f);
        private static float RiverHeight(float x, float z)
        {
            float radius = Mathf.Sqrt(x * x / 169 + z * z / 144);
            float coast = 1 - Smooth(.72f, 1.04f, radius);
            float channel = Mathf.Abs(x - RiverX(z)) - RiverWidth(z);
            float bank = Smooth(-.15f, 1.2f, channel);
            float mound = 1.1f + Mathf.PerlinNoise(x * .14f + 19, z * .14f + 11) * 1.8f;
            float back = Mathf.Exp(-((x - 6)*(x - 6)/38 + (z - 5)*(z - 5)/26)) * 3.7f;
            return -1.1f + coast * (.65f + (mound + back) * bank);
        }

        private static void BuildRiver(Transform root, MapDioramaRig rig)
        {
            Grid("Sculpted jungle landform • sand and moss", root, 28, 27, 84, 81, RiverHeight,
                (x,z)=>0,new[] { TerrainMaterial("Soft jungle shoreline",new Color(.63f,.53f,.35f),new Color(.13f,.26f,.055f)) },
                (x,z)=>Smooth(.6f,1.6f,RiverHeight(x,z))*Smooth(RiverWidth(z)+.6f,RiverWidth(z)+1.9f,Mathf.Abs(x-RiverX(z))));
            var riverWater = new Material(Shader.Find("Noddsay/StartScreen/River Water"));
            riverWater.SetColor("_ShallowColor", new Color(.03f, .72f, .63f));
            riverWater.SetColor("_DeepColor", new Color(.015f, .37f, .43f));
            riverWater.SetFloat("_WaveAmplitude", .035f);
            riverWater.SetFloat("_WaveSpeed", .53f);
            riverWater.SetFloat("_WaveScale", 1.25f);
            riverWater.SetFloat("_FoamAmount", .28f);
            var riverPoints = new List<Vector3>();
            for(int i=0;i<=100;i++){float z=Mathf.Lerp(-12,9,i/100f);riverPoints.Add(new Vector3(RiverX(z),.12f-Smooth(9,12,Mathf.Abs(z))*.52f,z));}
            Ribbon("Turquoise waterway",root,riverPoints,3.0f,Save(riverWater, Art + "/Materials/River lagoon.mat"));
            Transform rocks = Group("Layered rock banks and cathedral cliffs", root, Vector3.zero);
            Transform plants = Group("Jungle canopy, leaning palms and understory", root, Vector3.zero);
            for (int side=-1;side<=1;side+=2)
            {
                for (int i=0;i<14;i++)
                {
                    float z=-9.5f+i*1.45f;
                    float x=RiverX(z)+side*(RiverWidth(z)+R(.45f,1.1f));
                    PlaceSynty("SM_Env_Rock_0"+(1+i%6), rocks, new Vector3(x, RiverHeight(x,z)-.7f,z), R(.75f,1.6f), R(0,360), R(1.2f,1.7f));
                    if(i%2==0)
                    {
                        float px=x+side*R(1.3f,2.5f), pz=z+R(-.35f,.35f);
                        PlaceSynty("SM_Env_Bush_Tropical_0"+(1+i%3),plants,new Vector3(px,RiverHeight(px,pz)-.08f,pz),R(1.15f,1.8f),R(0,360));
                    }
                }
            }
            // A layered, asymmetrical horseshoe makes the river feel like a place, not a disk.
            for(int i=0;i<11;i++)
            {
                float angle=Mathf.Lerp(-.05f,Mathf.PI*1.1f,i/10f);
                float x=Mathf.Cos(angle)*8.1f, z=4.2f+Mathf.Sin(angle)*5.7f;
                // Reserve the centre of the horseshoe for the visible waterfall curtain.
                if(z>5.0f && Mathf.Abs(x-2.5f)<6.6f)continue;
                float height=R(3.5f,6.0f)+(x>2?1.3f:0);
                var cliff=PlaceSynty("SM_Env_Rock_Cliff_0"+(i%3+1),rocks,new Vector3(x,RiverHeight(x,z)-1.3f,z),height,R(0,360),R(.8f,1.2f));
                ConstrainCliff(cliff,root,x<2.5f?0:1);
                if(i%2==0 && cliff)
                {
                    Bounds cliffBounds=RendererBounds(cliff);
                    Vector3 top=root.InverseTransformPoint(new Vector3(cliffBounds.center.x,cliffBounds.max.y-.2f,cliffBounds.center.z));
                    PlaceSynty("SM_Env_Tree_Forest_02",plants,top,R(4,5.8f),R(0,360));
                }
            }
            for(int i=0;i<30;i++)
            {
                float z=R(-8.5f,9.8f), side=i%2==0?-1:1;
                float x=RiverX(z)+side*R(4.7f,9.1f);
                if(x*x/145+z*z/125>.85f)continue;
                if(z<4 && Mathf.Abs(x-RiverX(z))<6.8f)continue;
                float y=RiverHeight(x,z);
                if(i%3==0) PlaceSynty("SM_Env_Tree_Forest_0"+(i%2+1),plants,new Vector3(x,y-.15f,z),R(5.1f,7.8f),R(0,360));
                else PlaceSynty("SM_Env_Tree_Palm_0"+(i%4+1),plants,new Vector3(x,y-.1f,z),R(5.4f,8.4f),R(0,360));
                PlaceSynty("SM_Env_Tree_Banana_0"+(i%3+1),plants,new Vector3(x+R(-1.3f,1.3f),y,z+R(-1,1)),R(2.1f,3.5f),R(0,360));
            }
            for(int i=0;i<65;i++)
            {
                float z=R(-10,10), side=i%2==0?-1:1;
                float x=RiverX(z)+side*R(3.15f,8.2f);
                if(x*x/150+z*z/130>.87f)continue;
                float y=RiverHeight(x,z);
                string name=i%5==0?"SM_Env_Flowers_02":"SM_Env_Fern_0"+(1+i%4);
                PlaceSynty(name,plants,new Vector3(x,y-.04f,z),R(.65f,1.3f),R(0,360));
            }

            // Authored Synty waterfall mesh: curved lip, flowing curtain, actual surface material.
            var waterfall = PlaceSynty("SM_Waterfall_Mesh_01",root,new Vector3(2.5f,.12f,7.7f),7.2f,180,1.08f);
            if(waterfall)
            {
                // This mesh's authored pivot is the upper lip, not its bounding-box centre.
                float cascadeScale=7.2f/6.35f;
                waterfall.transform.localPosition=new Vector3(2.5f,7.32f,8.45f);
                waterfall.transform.localScale=new Vector3(cascadeScale*1.6f,cascadeScale,cascadeScale);
                waterfall.transform.localRotation=Quaternion.Euler(0,180,0);
            }
            var falling = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Maps/JungleRiver/Materials/Waterfall_Synty.mat");
            if(waterfall && falling) foreach(var renderer in waterfall.GetComponentsInChildren<Renderer>())
                renderer.sharedMaterials = Enumerable.Repeat(falling,renderer.sharedMaterials.Length).ToArray();
            var leftCliff=PlaceSynty("SM_Env_Rock_Cliff_01", rocks, new Vector3(-4.5f,-.3f,10.8f),7.7f,150,.38f);
            var rightCliff=PlaceSynty("SM_Env_Rock_Cliff_03", rocks, new Vector3(9.5f,.2f,10.4f),8.0f,210,.38f);
            // Bounds, not prefab pivots, define the open corridor. These Synty cliffs are much
            // wider than their height suggests; an apparent flank could cover the entire curtain.
            ConstrainCliff(leftCliff,root,0);
            ConstrainCliff(rightCliff,root,1);
            var backCliff=PlaceSynty("SM_Env_Rock_Cliff_02", rocks, new Vector3(2.5f,-.25f,16.0f),7.6f,0,.55f);
            ConstrainCliff(backCliff,root,2);
            PlaceSynty("SM_Env_Bush_Palm_01", plants, new Vector3(1.2f,7.5f,9.5f),2.6f,15);
            for(int i=0;i<4;i++) FoamArc(root,new Vector3(2.5f,.19f,6.5f-i*.32f),1.1f+i*.2f,.025f+i*.008f);
            PlaceSynty("SM_Bld_Ruins_Archway_01",root,new Vector3(-6.3f,RiverHeight(-6.3f,4),4),3.7f,30);
            PlaceSynty("SM_Bld_Ruins_Column_01",root,new Vector3(-5.8f,RiverHeight(-5.8f,-1),-1),2.9f,-15);

            rig.boat = BuildRaft(root,new Vector3(.2f,.21f,1.0f));
            CleanupRaftPreview(rig);
        }

        private static float DesertHeight(float x,float z)
        {
            float edge=1-Smooth(.75f,1.08f,Mathf.Sqrt(x*x/225+z*z/169));
            float waves=Mathf.Pow(.5f+.5f*Mathf.Sin(x*.32f+z*.21f+.7f),1.5f)*2.15f;
            float duneBack=Mathf.Exp(-((x+3)*(x+3)/70+(z-7)*(z-7)/16))*2.2f;
            float oasis=Mathf.Exp(-((x+4.7f)*(x+4.7f)/8+(z+3.8f)*(z+3.8f)/13));
            float ground=-1.25f+edge*(2.0f+waves+duneBack);
            return Mathf.Lerp(ground,.30f,Smooth(.18f,.55f,oasis));
        }

        private static void BuildDesert(Transform root)
        {
            Grid("Wind sculpted dune ridges",root,33,29,110,100,DesertHeight,(x,z)=>0,
                new[]{TerrainMaterial("Dune warm ivory gradient",new Color(.66f,.44f,.25f),new Color(.82f,.65f,.41f))},
                (x,z)=>Smooth(.2f,3.8f,DesertHeight(x,z))*.7f+.15f);
            BuildOasis(root);
            Pyramid(root,"Great pyramid • sunlit cut stone",new Vector3(3.8f,DesertHeight(3.8f,4)-.2f,4),8.7f,8.1f,12);
            Pyramid(root,"Companion pyramid",new Vector3(-3.8f,DesertHeight(-3.8f,8)-.15f,8),5.7f,5.5f,-13);
            Pyramid(root,"Distant buried pyramid",new Vector3(8.0f,DesertHeight(8,9)-.4f,9),3.9f,3.6f,8);
            var palace = PlaceAsset(Egypt+"Buildings/LVL_3/Present_House_LVL_3/CGM_ENV_BLD_LVL3_palace1.prefab", root,
                new Vector3(-5.8f,DesertHeight(-5.8f,1),1),3.4f,10,1);
            if(palace)palace.name="Weathered turquoise Egyptian sanctuary";
            for(int i=0;i<16;i++)
            {
                float x=R(-11,11),z=R(-9,10);
                if(x>-2 && x<8 && z>0)continue;
                string path=i%3==0?"Assets/GameReady3D/Stylized_Rocks_and Cactus/Built-in/Prefabs/SM_Cactus_2.prefab":
                    "Assets/GameReady3D/Stylized_Rocks_and Cactus/Built-in/Prefabs/SM_cactus.prefab";
                PlaceAsset(path,root,new Vector3(x,DesertHeight(x,z)-.08f,z),R(.9f,2.2f),R(0,360),1);
            }
            for(int i=0;i<14;i++)
            {
                float x=R(-12,12),z=R(-10,10);
                if(x>-2 && x<8 && z>0)continue;
                PlaceAsset(Egypt+"Ground/CGM_ENV_GRD_rock4.prefab",root,new Vector3(x,DesertHeight(x,z)-.22f,z),R(.45f,1.25f),R(0,360),1.3f);
            }
            for(int i=0;i<5;i++)
            {
                float x=-7.2f+R(-1.6f,1.8f),z=2.5f+R(-2,3);
                PlaceAsset(Egypt+"Vegetation/CGM_ENV_VEG_palm"+(i%2==0?"1":"2")+".prefab",root,
                    new Vector3(x,DesertHeight(x,z),z),R(4.3f,6.0f),R(0,360),1);
            }
            // Half-buried obelisks and a procession give the desert a sense of scale.
            for(int i=0;i<2;i++)
            {
                float x=1.2f+i*2.0f,z=-3.2f;
                Transform obelisk=Group("Gold tipped wayfinder",root,new Vector3(x,DesertHeight(x,z),z));
                Frustum("Tapered shaft",obelisk,Vector3.zero,.46f,.24f,2.6f,duneShade);
                Frustum("Gilded point",obelisk,new Vector3(0,2.6f,0),.24f,0,.4f,gold);
            }
        }

        private static void BuildOasis(Transform root)
        {
            var water=new Material(Shader.Find("Noddsay/MapSelection/Quiet Sea"));
            water.SetColor("_Deep",new Color(.015f,.38f,.39f));
            water.SetColor("_Shallow",new Color(.045f,.67f,.56f));
            water.SetColor("_Horizon",new Color(.17f,.66f,.60f));
            water=Save(water,Art+"/Materials/Oasis turquoise.mat");
            Vector3 center=new Vector3(-4.7f,.64f,-3.8f);
            var vertices=new List<Vector3>{center};var triangles=new List<int>();
            const int segments=80;
            for(int i=0;i<=segments;i++)
            {
                float a=i*Mathf.PI*2/segments;
                float variation=1+Mathf.Sin(a*3)*.06f+Mathf.Cos(a*5)*.025f;
                vertices.Add(center+new Vector3(Mathf.Cos(a)*2.45f*variation,0,Mathf.Sin(a)*3.2f*variation));
                if(i<segments)triangles.AddRange(new[]{0,i+2,i+1});
            }
            var mesh=new Mesh{name="Water in the sculpted oasis basin"};
            mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            MeshObject("Still turquoise oasis",root,mesh,new[]{water});
            Vector2[] palms={new Vector2(-8,-3),new Vector2(-6.8f,-7),new Vector2(-2.1f,-6.4f),new Vector2(-2.0f,-1.6f)};
            for(int i=0;i<palms.Length;i++)
            {
                Vector2 p=palms[i];
                PlaceSynty("SM_Env_Tree_Palm_0"+(i%3+1),root,new Vector3(p.x,DesertHeight(p.x,p.y)-.05f,p.y),4.3f+i*.3f,i*95,1);
                PlaceSynty("SM_Env_Bush_Palm_01",root,new Vector3(p.x+.35f,DesertHeight(p.x+.35f,p.y),p.y),.75f,i*85);
            }
            for(int i=0;i<9;i++)
            {
                float a=i*Mathf.PI*2/9;
                float x=center.x+Mathf.Cos(a)*2.65f,z=center.z+Mathf.Sin(a)*3.5f;
                PlaceAsset(Egypt+"Ground/CGM_ENV_GRD_rock4.prefab",root,new Vector3(x,DesertHeight(x,z)-.12f,z),R(.25f,.5f),R(0,360),1.2f);
            }
        }

        private static void BuildMysteryIsland(Transform world)
        {
            Transform root=Group("03 • An undiscovered coast • locked future destination",world,new Vector3(16,0,43));
            Material hidden=Lit("Unrevealed coastline",new Color(.42f,.47f,.50f));
            Grid("Only the distant coastline is visible",root,15,12,30,24,(x,z)=>
            {
                float radius=Mathf.Sqrt(x*x/42+z*z/25);
                return -1.1f+(1-Smooth(.55f,1.1f,radius))*(1.5f+Mathf.PerlinNoise(x*.3f+71,z*.3f+29)*.45f);
            },(x,z)=>0,new[]{hidden});
            var material=new Material(Shader.Find("Noddsay/MapSelection/Mystery Fog"));
            material.SetColor("_BaseColor",new Color(1.45f,1.42f,1.55f,.46f));
            material=Save(material,Art+"/Materials/Uncharted lilac mist.mat");
            for(int i=0;i<13;i++)
            {
                var cloud=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                cloud.name="Soft fog bank • undiscovered";cloud.transform.SetParent(root,false);
                cloud.transform.localPosition=new Vector3(R(-5.5f,5.5f),R(1.0f,2.7f),R(-3,3));
                cloud.transform.localScale=new Vector3(R(7,11),R(2.7f,4.0f),R(5,8));
                Object.DestroyImmediate(cloud.GetComponent<Collider>());
                var renderer=cloud.GetComponent<Renderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            }
        }

        private static void Pyramid(Transform parent,string name,Vector3 position,float width,float height,float yaw)
        {
            Transform root=Group(name,parent,position);
            root.localRotation=Quaternion.Euler(0,yaw,0);
            // Tight stone courses retain the monumental slope and cast readable fine shadows.
            int courses=18;
            for(int i=0;i<courses;i++)
            {
                float a=i/(float)courses,b=(i+1)/(float)courses;
                Frustum("Sandstone course "+i,root,new Vector3(0,height*a,0),width*(1-a),width*(1-b)+.015f,height/courses+.008f,duneShade);
            }
            Frustum("Polished sun cap",root,new Vector3(0,height*.88f,0),width*.12f,0,height*.12f+.018f,gold);
            var door = Lit("Temple entrance shade",new Color(.13f,.11f,.075f));
            Box("Deep inset doorway",root,new Vector3(0,.62f,-width*.495f),new Vector3(.85f,1.3f,.14f),door);
            for(int i=0;i<6;i++) Box("Processional stair "+i,root,new Vector3(0,.07f+i*.085f,-width*.5f-.85f+i*.12f),new Vector3(1.4f,.14f,.85f),duneShade);
        }

        private static Transform BuildRaft(Transform parent,Vector3 position)
        {
            var raft=Group("Raft • twin oars on the water",parent,position);
            raft.localRotation=Quaternion.Euler(0,-18,0);
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Boats/KeyboardRaft.prefab");
            if(source)
            {
                var instance=PlaceAsset(AssetDatabase.GetAssetPath(source),raft,Vector3.zero,.8f,0,1);
                if(instance)instance.name="Actual game raft";
            }
            else
            {
                for(int i=0;i<6;i++)
                {
                    var log=GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    log.name="Buoyant timber";log.transform.SetParent(raft,false);
                    log.transform.localPosition=new Vector3((i-2.5f)*.24f,0,0);
                    log.transform.localRotation=Quaternion.Euler(90,0,0);
                    log.transform.localScale=new Vector3(.25f,1.0f,.25f);
                    log.GetComponent<Renderer>().sharedMaterial=timber;Object.DestroyImmediate(log.GetComponent<Collider>());
                }
            }
            return raft;
        }

        /// <summary>Keep only the authored raft and two stowed paddles; never ship gameplay dummies in the menu.</summary>
        public static void CleanupRaftPreview(MapDioramaRig rig)
        {
            if(!rig || !rig.boat)return;
            Transform raft=rig.boat;
            var paddles=raft.GetComponentsInChildren<Transform>(true)
                .Where(t=>t.name=="Noddsay carved wood paddle" || t.name.StartsWith("Stowed carved paddle "))
                .Take(2).ToArray();
            // Move the real paddle meshes out before removing their gameplay pivots.
            foreach(var paddle in paddles)paddle.SetParent(raft,true);
            foreach(var child in raft.GetComponentsInChildren<Transform>(true).Where(t=>
                t.name=="Left rower" || t.name=="Right rower" ||
                t.name=="LeftSeat" || t.name=="RightSeat" ||
                t.name=="Left oar" || t.name=="Right oar" ||
                t.name=="Resting oar" || t.name.StartsWith("Padel 1")).ToArray())
                if(child)Object.DestroyImmediate(child.gameObject);

            // The old stationary boat had a bright, semicircular wake unrelated to water motion.
            // Preserve the four waterfall foam arcs farther upstream.
            foreach(var wake in raft.parent.GetComponentsInChildren<MeshFilter>(true)
                .Where(f=>f.name=="Curved whitewater wake" && f.sharedMesh).ToArray())
            {
                Vector3 offset=wake.transform.TransformPoint(wake.sharedMesh.bounds.center)-raft.position;
                offset.y=0;
                if(offset.sqrMagnitude<9)Object.DestroyImmediate(wake.gameObject);
            }

            Transform hull=raft.Find("Actual game raft/Low Poly Raft");
            if(!hull)return;
            Transform art=hull.parent;
            Bounds deck=RaftLocalBounds(hull,raft);
            float length=Mathf.Max(deck.size.x,deck.size.z);
            if(length<.01f)return;
            art.localScale*=2.1f/length;
            deck=RaftLocalBounds(hull,raft);
            art.localPosition+=new Vector3(-deck.center.x,-.06f-deck.min.y,-deck.center.z);
            raft.localPosition=new Vector3(raft.localPosition.x,.12f,raft.localPosition.z);
            deck=RaftLocalBounds(hull,raft);
            raft.name="Raft • empty timber deck and two stowed paddles";
            for(int i=0;i<paddles.Length;i++)
            {
                Transform paddle=paddles[i];
                var filter=paddle.GetComponent<MeshFilter>();
                if(!filter || !filter.sharedMesh)continue;
                float side=i==0?-1:1;
                paddle.name="Stowed carved paddle "+(i+1);
                paddle.localRotation=Quaternion.Euler(0,i==0?-10:170,0);
                paddle.localScale=Vector3.one*(deck.size.z*.78f/filter.sharedMesh.bounds.size.z);
                paddle.localPosition=Vector3.zero;
                Bounds paddleBounds=RaftLocalBounds(paddle,raft);
                paddle.localPosition=new Vector3(side*deck.size.x*.24f-paddleBounds.center.x,
                    deck.max.y+.015f-paddleBounds.min.y,-paddleBounds.center.z);
            }
            SetLayer(raft);
        }

        private static Bounds RaftLocalBounds(Transform art,Transform relativeTo)
        {
            Bounds combined=default;
            bool first=true;
            foreach(var renderer in art.GetComponentsInChildren<Renderer>().Where(r=>r.enabled))
            {
                Bounds local=renderer.localBounds;
                for(int corner=0;corner<8;corner++)
                {
                    Vector3 point=local.center+Vector3.Scale(local.extents,
                        new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1));
                    point=relativeTo.InverseTransformPoint(renderer.transform.TransformPoint(point));
                    if(first){combined=new Bounds(point,Vector3.zero);first=false;}
                    else combined.Encapsulate(point);
                }
            }
            return combined;
        }

        private static GameObject PlaceSynty(string name,Transform parent,Vector3 position,float height,float yaw,float width=1)
        {
            string path=Synty+name+".prefab";
            if(!AssetDatabase.LoadAssetAtPath<GameObject>(path))
                path=AssetDatabase.FindAssets(name+" t:Prefab",new[]{"Assets/Synty"}).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p=>Path.GetFileNameWithoutExtension(p)==name);
            return PlaceAsset(path,parent,position,height,yaw,width);
        }

        private static void ConstrainCliff(GameObject cliff,Transform river,int side)
        {
            if(!cliff)return;
            Bounds bounds=RendererBounds(cliff);
            // Retain the vertical rock face while limiting its horizontal footprint.
            float squeeze=Mathf.Min(1,5.0f/Mathf.Max(bounds.size.x,bounds.size.z));
            cliff.transform.localScale=Vector3.Scale(cliff.transform.localScale,new Vector3(squeeze,1,squeeze));
            bounds=RendererBounds(cliff);
            Vector3 delta=Vector3.zero;
            if(side==0)delta.x=Mathf.Min(0,river.position.x-1.8f-bounds.max.x);
            if(side==1)delta.x=Mathf.Max(0,river.position.x+7.0f-bounds.min.x);
            // The wall behind the waterfall must be entirely behind its upper lip at z=8.45.
            if(side==2)delta.z=Mathf.Max(0,river.position.z+11.0f-bounds.min.z);
            cliff.transform.position+=delta;
        }

        private static Bounds RendererBounds(GameObject go)
        {
            var renderers=go.GetComponentsInChildren<Renderer>(true).Where(r=>r.enabled).ToArray();
            if(renderers.Length==0)return new Bounds(go.transform.position,Vector3.zero);
            Bounds bounds=renderers[0].bounds;
            foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        private static GameObject PlaceAsset(string path,Transform parent,Vector3 position,float height,float yaw,float width)
        {
            if(string.IsNullOrEmpty(path))return null;
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(!source){Debug.LogWarning("Map preview prop unavailable: "+path);return null;}
            var go=(GameObject)PrefabUtility.InstantiatePrefab(source);
            PrefabUtility.UnpackPrefabInstance(go,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
            go.transform.SetParent(parent,false);
            go.transform.localPosition=Vector3.zero;
            go.transform.localRotation=Quaternion.Euler(0,yaw,0);
            foreach(var group in go.GetComponentsInChildren<LODGroup>(true))
            {
                var lods=group.GetLODs();
                if(lods.Length>0)
                {
                    var keep=new HashSet<Renderer>(lods[0].renderers);
                    foreach(var lod in lods)foreach(var renderer in lod.renderers)if(renderer)renderer.enabled=keep.Contains(renderer);
                }
                Object.DestroyImmediate(group);
            }
            foreach(var script in go.GetComponentsInChildren<MonoBehaviour>(true))if(script)Object.DestroyImmediate(script);
            foreach(var joint in go.GetComponentsInChildren<Joint>(true))Object.DestroyImmediate(joint);
            foreach(var body in go.GetComponentsInChildren<Rigidbody>(true))Object.DestroyImmediate(body);
            foreach(var collider in go.GetComponentsInChildren<Collider>(true))Object.DestroyImmediate(collider);
            foreach(var listener in go.GetComponentsInChildren<AudioListener>(true))Object.DestroyImmediate(listener);
            foreach(var camera in go.GetComponentsInChildren<Camera>(true))Object.DestroyImmediate(camera);
            var renderers=go.GetComponentsInChildren<Renderer>(true).Where(r=>r.enabled && r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
            if(renderers.Length==0)return go;
            Bounds bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
            float scale=height/Mathf.Max(.05f,bounds.size.y);
            if(path.Contains("Palm_02"))scale=Mathf.Min(scale,7.5f/Mathf.Max(bounds.size.x,bounds.size.z));
            go.transform.localScale*=scale;
            go.transform.localScale=Vector3.Scale(go.transform.localScale,new Vector3(width,1,width));
            bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
            go.transform.position+=parent.TransformPoint(position)-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            foreach(var renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                var materials=renderer.sharedMaterials;
                for(int i=0;i<materials.Length;i++)if(materials[i])materials[i]=WorldMaterial(materials[i]);
                renderer.sharedMaterials=materials;
                renderer.shadowCastingMode=ShadowCastingMode.On;
                renderer.receiveShadows=true;
            }
            return go;
        }

        private static Material WorldMaterial(Material source)
        {
            if(MaterialCopies.TryGetValue(source,out var result))return result;
            string sourcePath=AssetDatabase.GetAssetPath(source);
            // Keep the authored Synty shader: its vertex colors are wind masks, not paint.
            var material=new Material(source);
            if(source.HasProperty("_Use_Global_Weather_Controller"))
            {
                Set(material,"_Use_Global_Weather_Controller",0);Set(material,"_Gale_Bend",0);
                Set(material,"_Enable_Strong_Wind",0);Set(material,"_Strong_Wind_Strength",0);
                Set(material,"_Enable_Wind_Twist",0);Set(material,"_Wind_Twist_Strength",0);
                Set(material,"_Enable_Light_Wind",1);Set(material,"_Light_Wind_Strength",.055f);
                Set(material,"_Light_Wind_Y_Strength",.045f);Set(material,"_Breeze_Strength",.025f);
                // The menu garden is a fresh, green tropical cove rather than the vendor's dry-leaf variation.
                if(material.HasProperty("_Leaf_Noise_Large_Color"))material.SetColor("_Leaf_Noise_Large_Color",new Color(.60f,.90f,.35f));
                if(material.HasProperty("_Leaf_Noise_Color"))material.SetColor("_Leaf_Noise_Color",new Color(.72f,1,.48f));
            }
            else if(source.shader && (!source.shader.name.Contains("Universal") &&
                (source.shader.name=="Standard" || source.shader.name.Contains("Legacy") || source.shader.name.Contains("Mobile"))))
            {
                var texture=source.HasProperty("_MainTex")?source.GetTexture("_MainTex"):null;
                if(!texture && source.HasProperty("_BaseMap"))texture=source.GetTexture("_BaseMap");
                var color=source.HasProperty("_Color")?source.GetColor("_Color"):Color.white;
                Object.DestroyImmediate(material);material=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.SetTexture("_BaseMap",texture);material.SetColor("_BaseColor",color);
                material.SetFloat("_Smoothness",.12f);
                if(source.HasProperty("_MainTex")){material.SetTextureScale("_BaseMap",source.GetTextureScale("_MainTex"));material.SetTextureOffset("_BaseMap",source.GetTextureOffset("_MainTex"));}
                if(source.HasProperty("_Cutoff") && source.GetFloat("_Cutoff")>0)
                {material.SetFloat("_AlphaClip",1);material.SetFloat("_Cutoff",.35f);material.EnableKeyword("_ALPHATEST_ON");}
                material.SetFloat("_Cull",0);
            }
            string guid=AssetDatabase.AssetPathToGUID(sourcePath);
            string safeName=string.Concat(source.name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));
            result=Save(material,Art+"/Materials/"+safeName+"_"+(guid.Length>8?guid.Substring(0,8):guid)+".mat");
            MaterialCopies.Add(source,result);return result;
        }

        private static void Set(Material material,string property,float value){if(material.HasProperty(property))material.SetFloat(property,value);}
        private static Material Lit(string name,Color color,float smoothness=.08f,float metallic=0)
        {
            var material=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor",color);material.SetFloat("_Smoothness",smoothness);material.SetFloat("_Metallic",metallic);
            return Save(material,Art+"/Materials/"+name+".mat");
        }

        private static Material TerrainMaterial(string name,Color low,Color high)
        {
            var material=new Material(Shader.Find("Noddsay/MapSelection/Sculpted Terrain"));
            material.SetColor("_LowColor",low);material.SetColor("_HighColor",high);
            return Save(material,Art+"/Materials/"+name+".mat");
        }

        private static GameObject Grid(string name,Transform parent,float width,float depth,int nx,int nz,Func<float,float,float> height,Func<float,float,int> material,Material[] materials,Func<float,float,float> blend=null)
        {
            var vertices=new Vector3[(nx+1)*(nz+1)];var uv=new Vector2[vertices.Length];
            var colors=new Color[vertices.Length];
            var triangles=Enumerable.Range(0,materials.Length).Select(_=>new List<int>()).ToArray();
            for(int z=0;z<=nz;z++)for(int x=0;x<=nx;x++)
            {int i=z*(nx+1)+x;float px=(x/(float)nx-.5f)*width,pz=(z/(float)nz-.5f)*depth;vertices[i]=new Vector3(px,height(px,pz),pz);uv[i]=new Vector2(px*.25f,pz*.25f);colors[i]=new Color(blend!=null?blend(px,pz):0,0,0,1);}
            for(int z=0;z<nz;z++)for(int x=0;x<nx;x++)
            {int a=z*(nx+1)+x,b=a+1,c=a+nx+1,d=c+1;int index=Mathf.Clamp(material((vertices[a].x+vertices[d].x)*.5f,(vertices[a].z+vertices[d].z)*.5f),0,materials.Length-1);triangles[index].AddRange(new[]{a,c,b,b,c,d});}
            var mesh=new Mesh{name=name,indexFormat=IndexFormat.UInt32};mesh.vertices=vertices;mesh.uv=uv;mesh.colors=colors;mesh.subMeshCount=materials.Length;
            for(int i=0;i<materials.Length;i++)mesh.SetTriangles(triangles[i],i);mesh.RecalculateNormals();mesh.RecalculateBounds();
            return MeshObject(name,parent,mesh,materials);
        }

        private static void Frustum(string name,Transform parent,Vector3 position,float bottom,float top,float height,Material material)
        {
            var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();
            for(int side=0;side<4;side++)
            {
                float a=side*Mathf.PI*.5f+Mathf.PI*.25f,b=(side+1)*Mathf.PI*.5f+Mathf.PI*.25f;
                Vector3 p=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*.7071068f,q=new Vector3(Mathf.Cos(b),0,Mathf.Sin(b))*.7071068f;
                int n=v.Count;v.Add(position+p*bottom);v.Add(position+q*bottom);v.Add(position+p*top+Vector3.up*height);v.Add(position+q*top+Vector3.up*height);
                uv.AddRange(new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one});t.AddRange(new[]{n,n+2,n+1,n+1,n+2,n+3});
            }
            var mesh=new Mesh{name=name};mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateBounds();MeshObject(name,parent,mesh,new[]{material});
        }

        private static void Box(string name,Transform parent,Vector3 position,Vector3 scale,Material material)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=position;go.transform.localScale=scale;
            Object.DestroyImmediate(go.GetComponent<Collider>());go.GetComponent<Renderer>().sharedMaterial=material;
        }

        private static void FoamArc(Transform parent,Vector3 center,float radius,float width)
        {
            var points=new List<Vector3>();for(int i=0;i<36;i++){float angle=Mathf.Lerp(-Mathf.PI*.90f,-Mathf.PI*.08f,i/35f);points.Add(center+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius*.48f));}
            Ribbon("Curved whitewater wake",parent,points,width,foam);
        }

        private static void Ribbon(string name,Transform parent,List<Vector3> points,float width,Material material)
        {
            var vertices=new List<Vector3>();var triangles=new List<int>();
            for(int i=0;i<points.Count;i++)
            {Vector3 d=points[Mathf.Min(i+1,points.Count-1)]-points[Mathf.Max(0,i-1)];Vector3 side=Vector3.Cross(d.normalized,Vector3.up)*width;vertices.Add(points[i]+side);vertices.Add(points[i]-side);if(i<points.Count-1){int n=i*2;triangles.AddRange(new[]{n,n+2,n+1,n+1,n+2,n+3});}}
            var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();MeshObject(name,parent,mesh,new[]{material});
        }

        private static GameObject MeshObject(string name,Transform parent,Mesh mesh,Material[] materials)
        {
            string safe=string.Concat(name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));
            mesh=Save(mesh,Art+"/Meshes/"+(meshId++).ToString("000")+"_"+safe+".asset");
            var go=Group(name,parent,Vector3.zero).gameObject;go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterials=materials;return go;
        }
        private static Transform Group(string name,Transform parent,Vector3 position){var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=position;return go.transform;}
        private static Transform Pose(Transform parent,string name,Vector3 position,Vector3 target){var pose=Group(name,parent,position);pose.localRotation=Quaternion.LookRotation(target-position,Vector3.up);return pose;}
        private static void SetLayer(Transform transform){transform.gameObject.layer=WorldLayer;foreach(Transform child in transform)SetLayer(child);}
        private static float R(float min,float max)=>Mathf.Lerp(min,max,(float)random.NextDouble());
        private static float Smooth(float min,float max,float value)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(min,max,value));
        private static T Save<T>(T asset,string path)where T:Object
        {var existing=AssetDatabase.LoadAssetAtPath<T>(path);if(!existing){AssetDatabase.CreateAsset(asset,path);return asset;}EditorUtility.CopySerialized(asset,existing);Object.DestroyImmediate(asset);EditorUtility.SetDirty(existing);return existing;}
    }
}
