using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Noddsay.StartScreen.Editor
{
    /// <summary>Builds persistent, individually editable 3D scenery, not a background image.</summary>
    public static class StartScreenSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox/StartScreen_River.unity";
        private const string Root = "Assets/_Project/StartScreen";
        private const string Generated = Root + "/Generated";
        private static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Mesh> Meshes = new Dictionary<string, Mesh>();
        private static Transform world;
        private static int rockIndex;

        [MenuItem("noddsay/Start Screen/Create River Scene")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play mode before creating the title scene.");
            if (File.Exists(ScenePath))
                throw new InvalidOperationException("StartScreen_River already exists. Open the existing scene; creation never overwrites it.");
            // Keep any unsaved user scene loaded. Clean scenes can safely be replaced in the editor view.
            bool hasDirtyScene = Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, hasDirtyScene ? NewSceneMode.Additive : NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);
            Directory.CreateDirectory(Generated + "/Materials");
            Directory.CreateDirectory(Generated + "/Meshes");
            AssetDatabase.Refresh();
            Random.State previousRandom = Random.state;
            Random.InitState(2062026);
            try
            {
                Mats.Clear(); Meshes.Clear(); rockIndex = 0;
                CreateMaterials();
                world = Group("01 · River world", null);
                Camera camera = CreateLightingAndCamera();
                CreateWater();
                CreateRiverBanks();
                CreateDistantLandscape();
                CreateCliffsAndFalls();
                CreateVegetation();
                Transform boat = CreateBoat(new Vector3(5.2f, .05f, -2f), out Transform leftOar, out Transform rightOar);
                boat.localScale = Vector3.one * 1.18f;
                Canvas canvas = StartScreenUIBuilder.Build(camera);
                var motion = new GameObject("03 · Title ambience and river preview").AddComponent<StartScreenMotion>();
                motion.boat = boat; motion.leftOar = leftOar; motion.rightOar = rightOar; motion.titleCamera = camera;
                var menu = canvas.GetComponentInChildren<StartScreenMenu>(true);
                if (menu == null) menu = Object.FindAnyObjectByType<StartScreenMenu>(FindObjectsInactive.Include);
                motion.menu = menu;
                if (menu != null)
                {
                    UnityEventTools.AddPersistentListener(menu.adventureStarted, motion.BeginRiverPreview);
                    UnityEventTools.AddPersistentListener(menu.returnedToMenu, motion.ReturnToTitle);
                }
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(scene, ScenePath);
                Selection.activeGameObject = camera.gameObject;
                if (SceneView.lastActiveSceneView != null)
                    SceneView.lastActiveSceneView.LookAt(new Vector3(0, 3, 18), Quaternion.Euler(26, 0, 0), 43);
                Debug.Log("NODDSAY_TITLE_CREATED " + ScenePath + " | Persistent 3D river, waterfall, palms, boat, two rowers and UI.");
            }
            finally { Random.state = previousRandom; }
        }

        [MenuItem("noddsay/Start Screen/Open River Scene")]
        public static void Open()
        {
            if (!File.Exists(ScenePath)) { Build(); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("noddsay/Start Screen/Capture Camera Preview")]
        public static void Capture()
        {
            Camera camera = GameObject.Find("Title Camera")?.GetComponent<Camera>();
            if (camera == null) throw new InvalidOperationException("Open StartScreen_River first.");
            Directory.CreateDirectory("output/unity-start-screen");
            var target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            var capture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                capture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                capture.Apply();
                File.WriteAllBytes("output/unity-start-screen/river-title-preview.png", capture.EncodeToPNG());
                Debug.Log("NODDSAY_TITLE_CAPTURED output/unity-start-screen/river-title-preview.png");
            }
            finally
            {
                camera.targetTexture = previousTarget; RenderTexture.active = previousActive;
                Object.DestroyImmediate(capture); target.Release(); Object.DestroyImmediate(target);
            }
        }

        [MenuItem("noddsay/Start Screen/Validate River Scene")]
        public static void Validate()
        {
            Scene scene = SceneManager.GetActiveScene();
            var all = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<Transform>(true)).ToArray();
            var missing = all.Where(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0).Select(t => t.name).ToArray();
            var renderers = all.Select(t => t.GetComponent<MeshRenderer>()).Where(r => r != null).ToArray();
            var badMaterials = renderers.Where(r => r.sharedMaterials.Any(m => m == null || m.shader == null || m.shader.name.Contains("InternalError"))).Select(r => r.name).ToArray();
            var meshes = all.Select(t => t.GetComponent<MeshFilter>()).Where(f => f != null).ToArray();
            var report = new ValidationReport { scene = scene.path, objects = all.Length, meshRenderers = renderers.Length, meshVertices = meshes.Where(m => m.sharedMesh != null).Sum(m => m.sharedMesh.vertexCount), missingScripts = missing, invalidMaterials = badMaterials, cameras = all.Count(t => t.GetComponent<Camera>() != null), buttons = all.Count(t => t.GetComponent<UnityEngine.UI.Button>() != null) };
            Directory.CreateDirectory("output/unity-start-screen");
            File.WriteAllText("output/unity-start-screen/scene-validation.json", JsonUtility.ToJson(report, true));
            Debug.Log("NODDSAY_TITLE_VALIDATED " + JsonUtility.ToJson(report));
            if (missing.Length > 0 || badMaterials.Length > 0) throw new InvalidOperationException("Title scene validation found missing references.");
        }
        [Serializable] private class ValidationReport { public string scene; public int objects, meshRenderers, meshVertices, cameras, buttons; public string[] missingScripts, invalidMaterials; }

        [MenuItem("noddsay/Start Screen/Refine River Composition")]
        public static void RefineComposition()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open StartScreen_River first.");
            Mats.Clear(); Meshes.Clear();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[]{Generated + "/Materials"}))
            { var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)); Mats[mat.name] = mat; }
            foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[]{Generated + "/Meshes"}))
            { var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(AssetDatabase.GUIDToAssetPath(guid)); if(!Meshes.ContainsKey(mesh.name)) Meshes[mesh.name] = mesh; }
            world = scene.GetRootGameObjects().First(go => go.name.StartsWith("01")).transform;
            if (!world.Find("Jungle mass and grounded cliffs"))
            {
                Random.State previous = Random.state; Random.InitState(346);
                Transform mass = Group("Jungle mass and grounded cliffs", world);
                for(int side=-1;side<=1;side+=2)
                {
                    for(int i=0;i<6;i++)
                    {
                        float z=16+i*5.2f;
                        Rock("Cliff foundation",new Vector3(side*19,4.7f,z),new Vector3(9.4f,13.5f,8.7f),mass,"Rock honey");
                        Rock("Forest floor",new Vector3(side*22,11.3f,z),new Vector3(12,2.7f,9),mass,"Grass");
                        for(int j=0;j<3;j++)
                        {
                            Vector3 p=new Vector3(side*(22+Random.Range(0f,9)),12.7f+Random.Range(0f,4),z+Random.Range(-3f,3f));
                            Rock("Broadleaf forest canopy",p,new Vector3(6,5,6),mass,j%2==0?"Leaf green":"Leaf dark");
                        }
                    }
                    for(int i=0;i<28;i++)
                    {
                        float z=Random.Range(-5f,95f),distance=Random.Range(2f,6f);
                        Rock("Dense riverbank foliage",new Vector3(Center(z)+side*(BankEdge(z)+distance),1.8f+distance*.22f,z),new Vector3(3.8f,2.8f,3.4f),mass,i%3==0?"Leaf lime":"Leaf green");
                    }
                }
                Random.state=previous;
            }
            Transform boat=world.Find("Boat · two rowers");
            boat.localPosition=new Vector3(5.2f,.05f,-2);boat.localScale=Vector3.one*1.18f;
            Transform wake=world.Find("Boat wake");
            if(wake)wake.gameObject.SetActive(false);
            Mats["River"].SetFloat("_WaveAmplitude",.18f);
            Mats["River"].SetFloat("_FoamAmount",.24f);
            Mats["Sky"].SetColor("_TopColor",new Color(.025f,.38f,.91f,1));
            // Preserve the clear central passage; mountains belong behind the distant river bend.
            Transform distant=world.Find("Distant jungle peaks");
            foreach(Transform peak in distant)
                if(Mathf.Abs(peak.localPosition.x)<23)peak.localPosition+=new Vector3(peak.localPosition.x<0?-24:24,0,18);
            var camera=GameObject.Find("Title Camera").GetComponent<Camera>();
            camera.GetUniversalAdditionalCameraData().antialiasing=AntialiasingMode.None;
            foreach(string key in new[]{"Palm frond","Banana leaf","Blue cape","Coral cape"})
            {
                if(!Meshes.TryGetValue(key,out Mesh m))continue;
                Vector3[] old=m.vertices;Vector2[] oldUV=m.uv;int[] indices=m.triangles;
                Vector3[] separated=new Vector3[indices.Length];Vector2[] separatedUV=new Vector2[indices.Length];
                for(int i=0;i<indices.Length;i++){separated[i]=old[indices[i]];if(oldUV.Length==old.Length)separatedUV[i]=oldUV[indices[i]];indices[i]=i;}
                m.Clear();m.vertices=separated;m.uv=separatedUV;m.triangles=indices;m.RecalculateNormals();m.RecalculateBounds();EditorUtility.SetDirty(m);
            }
            var volume=Object.FindAnyObjectByType<Volume>();
            var profile=volume.sharedProfile;
            profile.components.RemoveAll(c=>c==null);
            if(!profile.TryGet(out Bloom bloom)){bloom=profile.Add<Bloom>();bloom.intensity.Override(.16f);bloom.threshold.Override(1.3f);bloom.scatter.Override(.5f);}
            if(!profile.TryGet(out ColorAdjustments color)){color=profile.Add<ColorAdjustments>();color.saturation.Override(9);color.contrast.Override(7);color.postExposure.Override(.1f);}
            if(!profile.TryGet(out Tonemapping tone)){tone=profile.Add<Tonemapping>();tone.mode.Override(TonemappingMode.ACES);}
            foreach(var component in profile.components)if(!AssetDatabase.Contains(component))AssetDatabase.AddObjectToAsset(component,profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }

        private static void CreateMaterials()
        {
            Lit("Sand", "#E5BA70", .1f); Lit("Wet sand", "#AA925A", .25f);
            Lit("Rock honey", "#BB9463", .08f); Lit("Rock amber", "#D1AC78", .1f); Lit("Rock shadow", "#857A58", .08f); Lit("Rock warm", "#E5C593", .1f);
            Lit("Grass", "#5D9137", .08f); Lit("Moss", "#45743D", .1f);
            Lit("Leaf dark", "#1D5C37", .12f); Lit("Leaf green", "#418638", .18f); Lit("Leaf lime", "#8CB83C", .2f); Lit("Leaf light", "#BCD54A", .22f);
            Lit("Trunk", "#916139", .1f); Lit("Trunk ring", "#D3A569", .1f);
            Lit("Flower coral", "#F94849", .25f); Lit("Flower orange", "#FFAA2E", .25f); Lit("Flower pink", "#CF3785", .22f);
            Lit("Wood dark", "#63402D", .2f); Lit("Wood", "#B47A3D", .25f); Lit("Wood light", "#E6B46A", .28f); Lit("Rope", "#EDD2A0", .16f); Lit("Iron", "#354959", .5f, .5f);
            Lit("Skin", "#F1BC83", .28f); Lit("Hair", "#493022", .2f); Lit("Hair highlight", "#68442D", .25f); Lit("Tunic", "#FFF0CA", .15f); Lit("Trousers", "#263B52", .22f);
            Lit("Cape blue", "#1FA8C2", .3f); Lit("Cape coral", "#F2735C", .28f); Lit("Wave cream", "#FFF6D6", .25f);
            Lit("Mountain", "#528D83", .1f); Lit("Mountain distant", "#80B2A9", .08f);
            Material water = ShaderMaterial("River", "Noddsay/StartScreen/River Water");
            Material falls = ShaderMaterial("Waterfall", "Noddsay/StartScreen/Waterfall");
            Material sky = ShaderMaterial("Sky", "Noddsay/StartScreen/Tropical Sky");
            var foam = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            foam.SetColor("_BaseColor", new Color(.83f, .99f, 1, .72f));
            foam.SetFloat("_Surface", 1); foam.SetFloat("_Blend", 0); foam.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); foam.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); foam.SetFloat("_ZWrite", 0);
            foam.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); foam.renderQueue = 3000;
            SaveMat("Foam", foam);
        }

        private static Camera CreateLightingAndCamera()
        {
            Transform lighting = Group("00 · Camera and light", null);
            var go = new GameObject("Title Camera", typeof(Camera), typeof(AudioListener)); go.transform.SetParent(lighting);
            Camera camera = go.GetComponent<Camera>(); camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0, 6.8f, -18); camera.transform.LookAt(new Vector3(0, 4.5f, 24));
            camera.fieldOfView = 50; camera.nearClipPlane = .1f; camera.farClipPlane = 300;
            camera.clearFlags = CameraClearFlags.Skybox; camera.allowHDR = true;
            var data = camera.GetUniversalAdditionalCameraData(); data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            var sun = new GameObject("Warm morning sun", typeof(Light)); sun.transform.SetParent(lighting); sun.transform.rotation = Quaternion.Euler(42, -32, 0);
            var light = sun.GetComponent<Light>(); light.type = LightType.Directional; light.color = new Color(1, .91f, .73f); light.intensity = 2.2f; light.shadows = LightShadows.Soft; light.shadowStrength = .75f; light.shadowBias = .035f;
            RenderSettings.sun = light; RenderSettings.skybox = Mats["Sky"];
            Mats["Sky"].SetVector("_SunDirection", -sun.transform.forward);
            RenderSettings.ambientMode = AmbientMode.Trilight; RenderSettings.ambientSkyColor = new Color(.6f, .8f, .95f); RenderSettings.ambientEquatorColor = new Color(.49f, .62f, .56f); RenderSettings.ambientGroundColor = new Color(.3f, .38f, .31f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogColor = new Color(.6f, .81f, .84f); RenderSettings.fogDensity = .0035f;
            var volumeGO = new GameObject("Subtle tropical colour grading", typeof(Volume)); volumeGO.transform.SetParent(lighting);
            var volume = volumeGO.GetComponent<Volume>(); volume.isGlobal = true; volume.priority = 2;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(); bloom.intensity.Override(.16f); bloom.threshold.Override(1.3f); bloom.scatter.Override(.5f);
            var color = profile.Add<ColorAdjustments>(); color.saturation.Override(9); color.contrast.Override(7); color.postExposure.Override(.1f);
            var tone = profile.Add<Tonemapping>(); tone.mode.Override(TonemappingMode.ACES);
            AssetDatabase.CreateAsset(profile, AssetDatabase.GenerateUniqueAssetPath(Generated + "/TropicalVolume.asset"));
            foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile); volume.sharedProfile = profile;
            return camera;
        }

        private static void CreateWater()
        {
            Transform river = Group("River · moving turquoise water", world);
            CreateMeshObject("River surface · 3D wave mesh", GridMesh("River grid", 130, 140, 82, 90, (x,z) => new Vector3(x, 0, z + 42)), Mats["River"], river);
            // Irregular rings and streaks around banks catch white sunlight near the shore.
            for (int i = 0; i < 42; i++)
            {
                float z = -6 + i * 2.2f;
                float x = BankEdge(z) * ((i % 2 == 0) ? -1 : 1);
                FoamArc("Shore foam " + i, new Vector3(x, .08f, z), new Vector2(Random.Range(.8f, 2.5f), Random.Range(.3f, .7f)), river, Random.Range(0, 360));
            }
        }

        private static float Center(float z) { return Mathf.Sin(z * .041f) * 2.5f; }
        private static float BankEdge(float z) { return 10.5f + Mathf.Sin(z * .085f) * 1.6f + Mathf.Max(0, 8 - z) * .2f; }

        private static void CreateRiverBanks()
        {
            Transform banks = Group("Banks · sculpted sandstone and grass", world);
            for (int side = -1; side <= 1; side += 2)
            {
                var verts = new List<Vector3>(); var tris = new List<int>(); var uvs = new List<Vector2>();
                const int rows = 50, cols = 9;
                for (int j = 0; j <= rows; j++)
                {
                    float z = -22 + j * 2.8f;
                    for (int i = 0; i <= cols; i++)
                    {
                        float along = i / (float)cols;
                        float x = Center(z) + side * (BankEdge(z) + along * 32);
                        float y = -.25f + Mathf.Pow(along, .65f) * 5 + Mathf.PerlinNoise(x * .1f + 20, z * .05f + 5) * along * 4;
                        verts.Add(new Vector3(x,y,z)); uvs.Add(new Vector2(along,j/(float)rows));
                    }
                }
                for (int j = 0; j < rows; j++) for (int i = 0; i < cols; i++)
                {
                    int a = j*(cols+1)+i, b=a+cols+1;
                    if (side > 0) { tris.AddRange(new[]{a,b,a+1,a+1,b,b+1}); }
                    else { tris.AddRange(new[]{a,a+1,b,a+1,b+1,b}); }
                }
                Mesh mesh = MeshAsset("Bank " + side, verts, tris, uvs, true);
                CreateMeshObject(side < 0 ? "Left sand bank" : "Right sand bank", mesh, Mats["Sand"], banks);
            }
            for (int i = 0; i < 88; i++)
            {
                int side = i%2==0 ? -1:1;
                float z = Random.Range(-9f,100f);
                float x = Center(z) + side * (BankEdge(z) + Random.Range(-.5f, 4.6f));
                float size=Random.Range(1.2f,3.4f);
                Rock("Waterline rock",new Vector3(x,.15f+size*.23f,z),new Vector3(size,size*.8f,size*.9f),banks);
            }
        }

        private static void CreateDistantLandscape()
        {
            Transform distant=Group("Distant jungle peaks",world);
            for(int i=0;i<12;i++)
            {
                float x=-72+i*13;
                float z=105+Random.Range(-9f,25f);
                Rock("Jungle peak",new Vector3(x,6,z),new Vector3(Random.Range(13f,23f),Random.Range(19f,39f),Random.Range(14f,26f)),distant,i%2==0?"Mountain":"Mountain distant");
            }
            for(int i=0;i<35;i++)
            {
                float x=Random.Range(-70f,70f),z=Random.Range(83f,110f);
                if(Mathf.Abs(x)<7)continue;
                Rock("Distant forest crown",new Vector3(x,Random.Range(6f,13f),z),new Vector3(7,7,7),distant,"Moss");
            }
        }

        private static void CreateCliffsAndFalls()
        {
            Transform cliffs=Group("Cliffs and right-bank waterfall",world);
            for(int side=-1;side<=1;side+=2)
            {
                for(int tier=0;tier<3;tier++)
                for(int i=0;i<6;i++)
                {
                    float z=14+i*5.1f+Random.Range(-1f,1f);
                    float x=side*(16.5f+tier*2.2f)+Random.Range(-.5f,.5f);
                    float height=3.8f+Random.Range(0f,2.8f);
                    if(side<0)height*=.77f;
                    Vector3 pos=new Vector3(x,1.5f+tier*3.7f,z);
                    Rock("Sandstone cliff layer",pos,new Vector3(7.5f,height,7),cliffs);
                    if(tier==2)
                    {
                        Rock("Moss covered ledge",pos+new Vector3(0,height*.48f,0),new Vector3(7.3f,.6f,6.7f),cliffs,"Grass");
                        Palm(new Vector3(x, pos.y+height*.5f,z),Random.Range(4.3f,6.4f),cliffs);
                    }
                }
            }
            // A broad sheet steps down the right cliff; each fall is a curved, actual 3D surface.
            Waterfall("Upper veil",new Vector3(15.4f,13.8f,20.5f),new Vector3(14.2f,7.2f,16.4f),5.5f,cliffs);
            Waterfall("Lower waterfall",new Vector3(14.1f,7.8f,16.9f),new Vector3(12.8f,.2f,12.2f),6.8f,cliffs);
            for(int i=0;i<7;i++)
                Rock("Cascade ledge",new Vector3(11.3f+i*.85f,7,16.5f),new Vector3(2.4f,1,2.8f),cliffs,"Rock shadow");
            for(int i=0;i<15;i++)
                FoamArc("Waterfall pool ripple",new Vector3(12.5f+Random.Range(-2.8f,3),.12f+i*.003f,11.9f+Random.Range(-2f,1.5f)),new Vector2(Random.Range(1f,3.2f),Random.Range(.3f,1.3f)),cliffs,Random.Range(0,360));
            Spray(new Vector3(12.7f,.3f,12.3f),cliffs);
        }

        private static void CreateVegetation()
        {
            Transform plants=Group("Jungle · palms, banana leaves and flowers",world);
            for(int side=-1;side<=1;side+=2)
            {
                for(int i=0;i<23;i++)
                {
                    float z=-7+i*4.2f+Random.Range(-1.7f,1.7f);
                    float distance=Random.Range(2.3f,7.5f);
                    float x=Center(z)+side*(BankEdge(z)+distance);
                    Palm(new Vector3(x,distance*.13f+.7f,z),Random.Range(5.3f,9.8f),plants);
                }
                for(int i=0;i<68;i++)
                {
                    float z=Random.Range(-13f,97f);
                    float distance=Random.Range(.7f,8f);
                    float x=Center(z)+side*(BankEdge(z)+distance);
                    Vector3 p=new Vector3(x,.2f+distance*.22f,z);
                    if(i%3==0)Banana(p,Random.Range(1.4f,2.7f),plants);
                    else Bush(p,Random.Range(.7f,1.9f),plants,i%9==0);
                }
            }
            // Close framing leaves stay at the image edges, leaving the logo and boat readable.
            Banana(new Vector3(-10.8f,1.4f,-9),3.8f,plants);
            Banana(new Vector3(13,1.2f,-7),3.4f,plants);
            Bush(new Vector3(-9,1,-7),2.4f,plants,true);
            Bush(new Vector3(11,1,-6),2.1f,plants,true);
        }

        private static Transform CreateBoat(Vector3 position,out Transform leftOar,out Transform rightOar)
        {
            Transform boat=Group("Boat · two rowers",world);boat.position=position;boat.rotation=Quaternion.Euler(0,-8,0);
            Mesh hull=HullMesh();
            CreateMeshObject("Carved wooden hull",hull,Mats["Wood"],boat);
            // The open hull has an interior floor, separate ribs, rails and benches.
            for(int i=0;i<9;i++)
                Box("Floor plank",new Vector3((i-4)*.32f,.28f,0),new Vector3(.29f,.13f,3.7f),Mats[i%2==0?"Wood light":"Wood"],boat);
            for(int i=0;i<3;i++)
                Box("Cross bench",new Vector3(0,.76f,-1.2f+i*1.2f),new Vector3(2.95f,.18f,.44f),Mats["Wood light"],boat);
            for(int side=-1;side<=1;side+=2)
            {
                var rail=new List<Vector3>();
                for(int i=0;i<=20;i++)
                {
                    float z=-2.6f+i*.26f;
                    float w=1.64f*Mathf.Sqrt(Mathf.Max(.04f,1-Mathf.Pow(z/2.8f,2)));
                    rail.Add(new Vector3(side*w,1.02f+Mathf.Pow(Mathf.Abs(z)/2.6f,3)*.15f,z));
                }
                Tube("Gunwale",rail,.11f,Mats["Wood light"],boat,7);
                for(int i=0;i<6;i++)
                {
                    float z=-2.05f+i*.8f;
                    float w=1.57f*Mathf.Sqrt(1-Mathf.Pow(z/2.8f,2));
                    Beam("Hull rib",new Vector3(side*w*.72f,.12f,z),new Vector3(side*w,1.03f,z),.12f,Mats["Wood dark"],boat);
                    Ellipsoid("Bronze pin",new Vector3(side*(w+.04f),.89f,z),new Vector3(.09f,.09f,.09f),Mats["Iron"],boat);
                }
            }
            for(int j=0;j<3;j++)
            {
                var seam=new List<Vector3>();
                float y=.12f+j*.27f;
                for(int i=0;i<=40;i++)
                {
                    float a=i*Mathf.PI*2/40;
                    seam.Add(new Vector3(Mathf.Sin(a)*(1.14f+j*.17f),y,Mathf.Cos(a)*(2.15f+j*.18f)));
                }
                Tube("Plank seam",seam,.024f,Mats["Wood dark"],boat,4);
            }
            Box("Stern brace",new Vector3(0,.56f,-2.43f),new Vector3(.24f,.96f,.18f),Mats["Wood dark"],boat);
            Rower(new Vector3(-.72f,.83f,.15f),false,boat);
            Rower(new Vector3(.72f,.83f,.15f),true,boat);
            leftOar=Oar(-1,boat);rightOar=Oar(1,boat);
            Transform wake=Group("Boat wake",world);
            for(int i=0;i<9;i++)
                FoamArc("Stern ripple",position+new Vector3(0,-.21f,-2.9f-i*.47f),new Vector2(1.7f+i*.13f,.4f+i*.07f),wake,0);
            return boat;
        }

        private static void Rower(Vector3 origin,bool coral,Transform parent)
        {
            Transform person=Group(coral?"Rower coral · shell band":"Rower blue · wave band",parent);person.localPosition=origin;
            Material cape=Mats[coral?"Cape coral":"Cape blue"];
            Ellipsoid("Seated trousers",new Vector3(0,.16f,.08f),new Vector3(.93f,.43f,.78f),Mats["Trousers"],person);
            Ellipsoid("Cream tunic",new Vector3(0,.64f,.08f),new Vector3(.93f,1.05f,.67f),Mats["Tunic"],person);
            Ellipsoid("Head",new Vector3(0,1.59f,.08f),new Vector3(.99f,1.07f,.94f),Mats["Skin"],person);
            for(int side=-1;side<=1;side+=2)
            {
                Ellipsoid("Ear",new Vector3(side*.49f,1.51f,.08f),new Vector3(.19f,.29f,.21f),Mats["Skin"],person);
                Beam("Upper arm",new Vector3(side*.4f,.88f,.1f),new Vector3(side*.68f,.59f,.23f),.22f,Mats["Skin"],person);
                Beam("Forearm",new Vector3(side*.68f,.59f,.23f),new Vector3(side*.89f,.65f,.5f),.19f,Mats["Skin"],person);
                Ellipsoid("Hand",new Vector3(side*.9f,.65f,.5f),new Vector3(.25f,.22f,.24f),Mats["Skin"],person);
            }
            // Sculpted locks overlap around the head instead of using a flat portrait.
            for(int ring=0;ring<3;ring++)for(int i=0;i<11;i++)
            {
                float a=i*2*Mathf.PI/11+(ring%2)*.2f;
                float radius=ring==2?.32f:.45f;
                Vector3 p=new Vector3(Mathf.Sin(a)*radius,1.5f+ring*.27f, .08f+Mathf.Cos(a)*radius);
                if(coral) p.y-=ring==0?.12f:0;
                GameObject lockObject=Ellipsoid("Sculpted hair lock",p,new Vector3(coral?.35f:.37f,coral?.57f:.38f,.37f),Mats[i%4==0?"Hair highlight":"Hair"],person);
                lockObject.transform.localRotation=Quaternion.Euler(Random.Range(-20,20),a*Mathf.Rad2Deg,Random.Range(-15,15));
            }
            Ellipsoid("Hair crown",new Vector3(0,2.1f,.08f),new Vector3(.7f,.3f,.72f),Mats["Hair"],person);
            // Cape faces the title camera (negative Z).
            var v=new List<Vector3>{new Vector3(-.36f,1.05f,-.23f),new Vector3(.36f,1.05f,-.23f),new Vector3(-.48f,.2f,-.37f),new Vector3(.48f,.2f,-.37f),new Vector3(0,.55f,-.47f)};
            CreateMeshObject("Fabric cape",MeshAsset(coral?"Coral cape":"Blue cape",v,new List<int>{0,2,4,0,4,1,1,4,3,2,3,4,0,4,2,0,1,4,1,3,4,2,4,3},null,true),cape,person);
            var wave=new List<Vector3>();
            for(int i=0;i<14;i++){float x=-.32f+i*.05f;wave.Add(new Vector3(x,.55f+Mathf.Sin(i*.37f)*.12f,-.488f));}
            Tube("Cream wave emblem",wave,.048f,Mats["Wave cream"],person,6);
            var band=new List<Vector3>();for(int i=0;i<=28;i++){float a=i*2*Mathf.PI/28;band.Add(new Vector3(Mathf.Sin(a)*.51f,1.77f,.08f+Mathf.Cos(a)*.51f));}
            Tube("Headband",band,.06f,coral?Mats["Wood light"]:cape,person,6);
            if(coral)
            {
                for(int i=-1;i<=1;i++)
                {
                    var shell=Ellipsoid("Shell ornament",new Vector3(i*.29f,1.77f,-.47f),new Vector3(.22f,.24f,.09f),Mats[i==0?"Wave cream":"Cape coral"],person);
                    shell.transform.localRotation=Quaternion.Euler(0,0,-i*18);
                }
            }
            else
                Box("Golden band clasp",new Vector3(0,1.78f,-.48f),new Vector3(.13f,.15f,.07f),Mats["Wood light"],person);
        }

        private static Transform Oar(int side,Transform boat)
        {
            Transform pivot=Group(side<0?"Left oar pivot":"Right oar pivot",boat);pivot.localPosition=new Vector3(side*1.44f,.95f,.45f);
            Vector3 inner=new Vector3(-side*.8f,.12f,.3f),outer=new Vector3(side*2.7f,-.65f,-1.8f);
            Beam("Oar shaft",inner,outer,.1f,Mats["Wood light"],pivot);
            var blade=Ellipsoid("Carved paddle blade",outer,new Vector3(.55f,.12f,1.25f),Mats["Wood"],pivot);
            blade.transform.localRotation=Quaternion.Euler(0,side*-45f,side*-13f);
            Ellipsoid("Oarlock",Vector3.zero,new Vector3(.16f,.25f,.18f),Mats["Iron"],pivot);
            return pivot;
        }

        private static void Palm(Vector3 position,float height,Transform parent)
        {
            Transform tree=Group("Coconut palm",parent);tree.localPosition=position;tree.localRotation=Quaternion.Euler(0,Random.Range(0,360),0);
            var points=new List<Vector3>();
            for(int i=0;i<=9;i++){float t=i/9f;points.Add(new Vector3(Mathf.Sin(t*1.5f)*height*.13f,t*height,t*t*height*.055f));}
            Tube("Curved palm trunk",points,height*.034f,Mats["Trunk"],tree,7,.52f);
            for(int i=1;i<9;i++)
            {
                Vector3 p=points[i];
                var ring=new List<Vector3>();for(int k=0;k<=8;k++){float a=k*Mathf.PI/4;ring.Add(p+new Vector3(Mathf.Cos(a)*height*.033f,0,Mathf.Sin(a)*height*.033f));}
                Tube("Trunk growth ring",ring,height*.006f,Mats["Trunk ring"],tree,4);
            }
            Vector3 crown=points[9];
            for(int i=0;i<9;i++)
            {
                Transform stem=Group("Palm frond",tree);stem.localPosition=crown;stem.localRotation=Quaternion.Euler(Random.Range(-8f,12f),i*40f+Random.Range(-10,10),0);
                var leaf=CreateMeshObject("Curved split leaf",LeafMesh("Palm frond",true),Mats[i%3==0?"Leaf lime":"Leaf green"],stem);
                float size=height*.58f;leaf.transform.localScale=new Vector3(size,size,size);
            }
            for(int i=0;i<3;i++)Ellipsoid("Coconut",crown+new Vector3((i-1)*.22f,-.15f,.05f),new Vector3(.35f,.41f,.33f),Mats["Trunk"],tree);
        }

        private static void Banana(Vector3 position,float size,Transform parent)
        {
            Transform plant=Group("Broad tropical leaves",parent);plant.localPosition=position;
            for(int i=0;i<7;i++)
            {
                Transform pivot=Group("Leaf stem",plant);pivot.localRotation=Quaternion.Euler(Random.Range(-26f,4f),i*51.4f+Random.Range(-8,8),0);
                var leaf=CreateMeshObject("Banana leaf",LeafMesh("Banana leaf",false),Mats[i%2==0?"Leaf lime":"Leaf green"],pivot);
                leaf.transform.localScale=Vector3.one*size*Random.Range(.75f,1.15f);
                Beam("Leaf midrib",Vector3.zero,new Vector3(0,size*.45f,size*.55f),size*.018f,Mats["Leaf light"],pivot);
            }
        }

        private static void Bush(Vector3 position,float size,Transform parent,bool flower)
        {
            Transform bush=Group(flower?"Red ginger and jungle leaves":"Riverbank fern",parent);bush.localPosition=position;
            for(int i=0;i<6;i++)
            {
                var leaf=CreateMeshObject("Pointed leaf",LeafMesh("Banana leaf",false),Mats[i%2==0?"Leaf dark":"Leaf green"],bush);
                leaf.transform.localRotation=Quaternion.Euler(-8,i*60,0);leaf.transform.localScale=new Vector3(size*.7f,size*.7f,size);
            }
            if(flower)
            {
                Beam("Flower stem",Vector3.zero,new Vector3(0,size,0),.035f,Mats["Leaf green"],bush);
                for(int i=0;i<6;i++)
                {
                    var petal=CreateMeshObject("Coral bract",LeafMesh("Banana leaf",false),Mats[i%2==0?"Flower coral":"Flower orange"],bush);
                    petal.transform.localPosition=new Vector3(0,size*.65f,0);petal.transform.localRotation=Quaternion.Euler(-44,i*60,0);petal.transform.localScale=Vector3.one*size*.5f;
                }
            }
        }

        private static void Waterfall(string name,Vector3 top,Vector3 bottom,float width,Transform parent)
        {
            var v=new List<Vector3>();var uv=new List<Vector2>();var tri=new List<int>(); const int rows=20,cols=16;
            for(int j=0;j<=rows;j++)
            {
                float t=j/(float)rows;Vector3 p=Vector3.Lerp(top,bottom,t);p.z-=Mathf.Sin(t*Mathf.PI)*.65f;
                for(int i=0;i<=cols;i++)
                {
                    float u=i/(float)cols;
                    v.Add(p+new Vector3((u-.5f)*width*(1+t*.1f),0,Mathf.Sin(u*23)*.11f));uv.Add(new Vector2(u,1-t));
                }
            }
            for(int j=0;j<rows;j++)for(int i=0;i<cols;i++){int a=j*(cols+1)+i,b=a+cols+1;tri.AddRange(new[]{a,a+1,b,a+1,b+1,b});}
            CreateMeshObject(name,MeshAsset(name,v,tri,uv,false),Mats["Waterfall"],parent);
        }

        private static void Spray(Vector3 position,Transform parent)
        {
            var go=new GameObject("Waterfall spray",typeof(ParticleSystem));go.transform.SetParent(parent);go.transform.localPosition=position;
            var ps=go.GetComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.duration=5;main.loop=true;main.startLifetime=new ParticleSystem.MinMaxCurve(.7f,1.6f);main.startSpeed=new ParticleSystem.MinMaxCurve(1.8f,4.6f);main.startSize=new ParticleSystem.MinMaxCurve(.04f,.13f);main.startColor=new Color(.85f,1,1,.6f);main.gravityModifier=.6f;main.maxParticles=250;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=ps.emission;emission.rateOverTime=80;
            var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Cone;shape.angle=58;shape.radius=2.5f;shape.rotation=new Vector3(-90,0,0);
            var color=ps.colorOverLifetime;color.enabled=true;var grad=new Gradient();grad.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.5f,.15f),new GradientAlphaKey(0,1)});color.color=grad;
            var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=Mats["Foam"];renderer.renderMode=ParticleSystemRenderMode.Billboard;
            ps.Play();
        }

        private static void FoamArc(string name,Vector3 position,Vector2 radius,Transform parent,float angle)
        {
            const int segments=30;
            var v=new List<Vector3>();var tri=new List<int>();var uv=new List<Vector2>();
            for(int i=0;i<=segments;i++)
            {
                float a=i/(float)segments*Mathf.PI*1.8f;
                float wobble=1+Mathf.Sin(a*5)*.065f;
                for(int edge=0;edge<2;edge++)
                {
                    float r=wobble+edge*.045f;
                    v.Add(new Vector3(Mathf.Cos(a)*radius.x*r,0,Mathf.Sin(a)*radius.y*r));uv.Add(new Vector2(i/(float)segments,edge));
                }
            }
            for(int i=0;i<segments;i++){int a=i*2;tri.AddRange(new[]{a,a+2,a+1,a+1,a+2,a+3});}
            GameObject obj=CreateMeshObject(name,MeshAsset("Foam arc "+MeshesCount(),v,tri,uv,false),Mats["Foam"],parent);obj.transform.localPosition=position;obj.transform.localRotation=Quaternion.Euler(0,angle,0);
        }

        private static int MeshesCount(){return Meshes.Count;}

        private static GameObject Rock(string name,Vector3 pos,Vector3 scale,Transform parent,string material=null)
        {
            int variant=rockIndex++%9;
            string key="Faceted rock "+variant;
            if(!Meshes.ContainsKey(key))
            {
                var v=new List<Vector3>();var tri=new List<int>();const int rings=5,segments=9;
                for(int j=0;j<=rings;j++)
                {
                    float y=j/(float)rings;
                    float r=j==0?.7f:j==rings?.38f:.86f+Mathf.Sin(y*Mathf.PI)*.18f;
                    for(int i=0;i<segments;i++)
                    {
                        float a=(i+(j%2)*.25f)*Mathf.PI*2/segments;
                        float noise=.88f+Mathf.PerlinNoise(i*2.1f+variant*9,j*2.3f)*.26f;
                        v.Add(new Vector3(Mathf.Cos(a)*r*noise*.5f,y-.5f+Mathf.Sin(i*2.7f+variant)*.035f,Mathf.Sin(a)*r*noise*.5f));
                    }
                }
                for(int j=0;j<rings;j++)for(int i=0;i<segments;i++)
                {int a=j*segments+i,b=j*segments+(i+1)%segments,c=a+segments,d=b+segments;tri.AddRange(new[]{a,c,b,b,c,d});}
                v.Add(new Vector3(0,.51f,0));int top=v.Count-1;for(int i=0;i<segments;i++)tri.AddRange(new[]{rings*segments+i,top,rings*segments+(i+1)%segments});
                MeshAsset(key,v,tri,null,true);
            }
            string[] colors={"Rock honey","Rock amber","Rock shadow","Rock warm"};
            var go=CreateMeshObject(name,Meshes[key],Mats[material??colors[variant%4]],parent);go.transform.localPosition=pos;go.transform.localScale=scale;go.transform.localRotation=Quaternion.Euler(Random.Range(-6f,6f),Random.Range(0,360),Random.Range(-6f,6f));return go;
        }

        private static Mesh LeafMesh(string key,bool palm)
        {
            if(Meshes.TryGetValue(key,out Mesh existing))return existing;
            var v=new List<Vector3>();var uv=new List<Vector2>();var tri=new List<int>();const int steps=12;
            for(int j=0;j<=steps;j++)
            {
                float t=j/(float)steps;float width=Mathf.Sin(t*Mathf.PI)* (palm?.2f:.31f);
                if(palm&&j%2==1)width*=.76f;
                float y=palm?Mathf.Sin(t*Mathf.PI*.92f)*.3f-t*t*.21f:Mathf.Sin(t*Mathf.PI*.78f)*.55f;
                v.Add(new Vector3(-width,y-.035f,t));v.Add(new Vector3(0,y+.035f,t));v.Add(new Vector3(width,y-.035f,t));
                uv.Add(new Vector2(0,t));uv.Add(new Vector2(.5f,t));uv.Add(new Vector2(1,t));
            }
            for(int j=0;j<steps;j++)for(int k=0;k<2;k++)
            {
                int a=j*3+k,b=a+3;tri.AddRange(new[]{a,b,a+1,a+1,b,b+1,a,a+1,b,a+1,b+1,b});
            }
            return MeshAsset(key,v,tri,uv,true);
        }

        private static Mesh HullMesh()
        {
            var v=new List<Vector3>();var tri=new List<int>();var uv=new List<Vector2>();const int n=40;
            for(int ring=0;ring<4;ring++)
            {
                float y=ring==0?-.05f:ring==1?.36f:ring==2?1.03f:.94f;
                float w=ring==0?.65f:ring==1?1.22f:ring==2?1.64f:1.48f;
                float length=ring==0?1.8f:ring==1?2.35f:ring==2?2.75f:2.55f;
                for(int i=0;i<n;i++){float a=i*Mathf.PI*2/n;v.Add(new Vector3(Mathf.Sin(a)*w,y+Mathf.Pow(Mathf.Abs(Mathf.Cos(a)),8)*.12f,Mathf.Cos(a)*length));uv.Add(new Vector2(i/(float)n,ring/3f));}
            }
            for(int j=0;j<3;j++)for(int i=0;i<n;i++){int a=j*n+i,b=j*n+(i+1)%n,c=a+n,d=b+n;tri.AddRange(new[]{a,b,c,b,d,c,a,c,b,b,c,d});}
            return MeshAsset("Boat hull",v,tri,uv,true);
        }

        private static Mesh GridMesh(string key,float width,float length,int cols,int rows,Func<float,float,Vector3> point)
        {
            var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();
            for(int j=0;j<=rows;j++)for(int i=0;i<=cols;i++){float x=(i/(float)cols-.5f)*width,z=(j/(float)rows-.5f)*length;v.Add(point(x,z));uv.Add(new Vector2(i/(float)cols,j/(float)rows));}
            for(int j=0;j<rows;j++)for(int i=0;i<cols;i++){int a=j*(cols+1)+i,b=a+cols+1;t.AddRange(new[]{a,b,a+1,a+1,b,b+1});}
            return MeshAsset(key,v,t,uv,false);
        }

        private static void Tube(string name,IList<Vector3> points,float radius,Material material,Transform parent,int sides=6,float taper=1)
        {
            var v=new List<Vector3>();var tri=new List<int>();var uv=new List<Vector2>();
            for(int j=0;j<points.Count;j++)
            {
                Vector3 tangent=j==points.Count-1?points[j]-points[j-1]:points[j+1]-points[j];
                Quaternion rot=Quaternion.FromToRotation(Vector3.up,tangent.normalized);
                float r=radius*Mathf.Lerp(1,taper,j/(float)(points.Count-1));
                for(int i=0;i<sides;i++){float a=i*2*Mathf.PI/sides;v.Add(points[j]+rot*new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r));uv.Add(new Vector2(i/(float)sides,j/(float)(points.Count-1)));}
            }
            for(int j=0;j<points.Count-1;j++)for(int i=0;i<sides;i++){int a=j*sides+i,b=j*sides+(i+1)%sides,c=a+sides,d=b+sides;tri.AddRange(new[]{a,c,b,b,c,d});}
            CreateMeshObject(name,MeshAsset(name+" "+Meshes.Count,v,tri,uv,false),material,parent);
        }

        private static GameObject Beam(string name,Vector3 a,Vector3 b,float radius,Material mat,Transform parent)
        {
            GameObject obj=GameObject.CreatePrimitive(PrimitiveType.Cylinder);obj.name=name;obj.transform.SetParent(parent,false);obj.transform.localPosition=(a+b)*.5f;obj.transform.localRotation=Quaternion.FromToRotation(Vector3.up,b-a);obj.transform.localScale=new Vector3(radius*2,(b-a).magnitude*.5f,radius*2);obj.GetComponent<Renderer>().sharedMaterial=mat;Object.DestroyImmediate(obj.GetComponent<Collider>());return obj;
        }
        private static GameObject Box(string name,Vector3 position,Vector3 scale,Material mat,Transform parent)
        {GameObject obj=GameObject.CreatePrimitive(PrimitiveType.Cube);obj.name=name;obj.transform.SetParent(parent,false);obj.transform.localPosition=position;obj.transform.localScale=scale;obj.GetComponent<Renderer>().sharedMaterial=mat;Object.DestroyImmediate(obj.GetComponent<Collider>());return obj;}
        private static GameObject Ellipsoid(string name,Vector3 position,Vector3 scale,Material mat,Transform parent)
        {GameObject obj=GameObject.CreatePrimitive(PrimitiveType.Sphere);obj.name=name;obj.transform.SetParent(parent,false);obj.transform.localPosition=position;obj.transform.localScale=scale;obj.GetComponent<Renderer>().sharedMaterial=mat;Object.DestroyImmediate(obj.GetComponent<Collider>());return obj;}
        private static Transform Group(string name,Transform parent)
        {var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
        private static GameObject CreateMeshObject(string name,Mesh mesh,Material mat,Transform parent)
        {var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(parent,false);go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<MeshRenderer>().sharedMaterial=mat;return go;}
        private static Mesh MeshAsset(string name,IList<Vector3> vertices,IList<int> triangles,IList<Vector2> uv,bool faceted)
        {
            if(Meshes.TryGetValue(name,out Mesh old))return old;
            Mesh mesh=new Mesh {name=name};
            if(faceted)
            {
                Vector3[] v=new Vector3[triangles.Count];int[] t=new int[triangles.Count];Vector2[] u=new Vector2[triangles.Count];
                for(int i=0;i<t.Length;i++){v[i]=vertices[triangles[i]];t[i]=i;if(uv!=null)u[i]=uv[triangles[i]];}
                if(v.Length>65535)mesh.indexFormat=IndexFormat.UInt32;mesh.vertices=v;mesh.triangles=t;mesh.uv=u;
            }
            else{if(vertices.Count>65535)mesh.indexFormat=IndexFormat.UInt32;mesh.SetVertices(vertices.ToList());mesh.SetTriangles(triangles.ToList(),0);if(uv!=null)mesh.SetUVs(0,uv.ToList());}
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            string safe=string.Concat(name.Select(c=>char.IsLetterOrDigit(c)||c==' '||c=='-'?c:'_'));
            AssetDatabase.CreateAsset(mesh,AssetDatabase.GenerateUniqueAssetPath(Generated+"/Meshes/"+safe+".asset"));Meshes[name]=mesh;return mesh;
        }
        private static Material Lit(string name,string hex,float smooth,float metallic=0)
        {var m=new Material(Shader.Find("Universal Render Pipeline/Lit"));ColorUtility.TryParseHtmlString(hex,out Color c);m.SetColor("_BaseColor",c);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metallic);return SaveMat(name,m);}
        private static Material ShaderMaterial(string name,string shaderName)
        {Shader shader=Shader.Find(shaderName);if(shader==null)throw new InvalidOperationException("Required title shader is not imported: "+shaderName);return SaveMat(name,new Material(shader));}
        private static Material SaveMat(string name,Material m)
        {m.name=name;AssetDatabase.CreateAsset(m,AssetDatabase.GenerateUniqueAssetPath(Generated+"/Materials/"+name+".mat"));Mats[name]=m;return m;}
    }
}
