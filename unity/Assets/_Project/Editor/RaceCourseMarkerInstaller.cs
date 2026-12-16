using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.EnvironmentPresentation;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Scoped start/finish scenery authoring. No full map rebuild or race-rule replacement.</summary>
    public static class RaceCourseMarkerInstaller
    {
        public const string Art = "Assets/_Project/Art/Maps/RaceMarkers";
        public const string Prefabs = "Assets/_Project/Prefabs/Environment/RaceMarkers";
        public const string SettingsPath = "Assets/_Project/Settings/RaceCourseMarkers.asset";
        public const string GroupName = "Race start and finish | course landmarks";
        private static Material wood, woodLight, rope, gold, cream, navy, cyan, lineCream, lineCyan, lineGold, lineNavy;
        private static RaceCourseMarkerStyle style;
        private static TMP_FontAsset font;

        [MenuItem("noddsay/Environment/Apply Start and Finish Markers")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play before authoring course markers.");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var stage = RaceStageRoot.FindIn(scene);
            if (!stage || !stage.IsComplete) throw new InvalidOperationException("Open the registered river stage with its explicit RaceStageRoot.");
            if (scene.path != "Assets/_Project/Scenes/Stage01_River.unity") throw new InvalidOperationException("This installer follows TropicalRiverCourse. Open Stage01_River before applying it.");
            if (scene.isDirty) throw new InvalidOperationException("Save existing scene edits before applying course markers.");
            EnsureAssets();
            float launch = 0;
            for (int team=0;team<stage.TeamCount;team++)
            {
                var position=stage.Boat(team).transform.position;var along=TropicalRiverCourse.Project(position);
                launch=Mathf.Max(launch,along.Distance);
            }
            launch += style.launchForwardOffset;
            float finish = TropicalRiverCourse.Checkpoints[^1].Distance;
            var gates = scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<CheckpointGate>(true)).ToArray();
            var previous = scene.GetRootGameObjects().FirstOrDefault(r=>r.name==GroupName);
            if (previous) Undo.DestroyObjectImmediate(previous);
            var group = new GameObject(GroupName); Undo.RegisterCreatedObjectUndo(group,"Add start/finish course markers");
            foreach (var kind in new[]{RaceCourseMarker.MarkerKind.Start,RaceCourseMarker.MarkerKind.Finish})
            {
                float distance = kind==RaceCourseMarker.MarkerKind.Start ? launch : finish-style.finishRunInDistance;
                float signDistance=kind==RaceCourseMarker.MarkerKind.Start ? distance : finish;
                float t = TropicalRiverCourse.ParameterAtDistance(distance);
                var prefab = BuildPrefab(kind,TropicalRiverCourse.HalfWidth(t));
                var marker = ((GameObject)PrefabUtility.InstantiatePrefab(prefab,group.transform)).GetComponent<RaceCourseMarker>();
                Undo.RegisterCreatedObjectUndo(marker.gameObject,"Place course marker");
                marker.routeDistance = distance;
                marker.signRouteDistance=signDistance;marker.completionDistance=kind==RaceCourseMarker.MarkerKind.Finish?finish:launch;
                marker.transform.SetPositionAndRotation(TropicalRiverCourse.Center(t),Quaternion.LookRotation(TropicalRiverCourse.Tangent(t)));
                marker.sign.SetPositionAndRotation(TropicalRiverCourse.CenterAtDistance(signDistance),Quaternion.LookRotation(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(signDistance))));
                if (kind==RaceCourseMarker.MarkerKind.Finish)
                {
                    var finalGate = gates.Single(g=>g.CheckpointIndex==TropicalRiverCourse.Checkpoints.Length-1);
                    marker.replacedVisuals=finalGate.GetComponentsInChildren<Renderer>(true);
                    foreach(var renderer in marker.replacedVisuals) { Undo.RecordObject(renderer,"Replace finish checkpoint scenery");renderer.enabled=false; }
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(marker);
                PrefabUtility.RecordPrefabInstancePropertyModifications(marker.transform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(marker.sign);
            }
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Debug.Log($"COURSE_MARKERS_READY start={launch:F2}m finish={finish:F2}m. Boat physics and checkpoint rules retained.");
        }

        private static void EnsureAssets()
        {
            Directory.CreateDirectory(Art);Directory.CreateDirectory(Prefabs);AssetDatabase.Refresh();
            style=AssetDatabase.LoadAssetAtPath<RaceCourseMarkerStyle>(SettingsPath);
            if(!style){style=ScriptableObject.CreateInstance<RaceCourseMarkerStyle>();AssetDatabase.CreateAsset(style,SettingsPath);}
            wood=Material("Warm timber",style.wood);woodLight=Material("Timber highlight",style.woodLight);
            rope=Material("Rope",style.rope);gold=Material("Gold trim",style.gold);cream=Material("Cream",style.cream);
            navy=Material("Navy plaque",style.navy);cyan=Material("Turquoise trim",style.turquoise);
            lineCream=Material("Water line cream",style.cream,true);lineCyan=Material("Water line turquoise",style.turquoise,true);
            lineGold=Material("Water line gold",style.gold,true);lineNavy=Material("Water line navy",style.navy,true);
            string path=Art+"/CourseMarkerFont.asset";
            font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if(!font)
            {
                var source=AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/StartScreen/UI/Fonts/Jalnan2TTF.ttf");
                font=TMP_FontAsset.CreateFontAsset(source,90,8,GlyphRenderMode.SDFAA,512,512,AtlasPopulationMode.Dynamic,false);
                font.name="CourseMarkerFont";
                if(!font.TryAddCharacters("STARTFINISH"))throw new InvalidOperationException("Start/finish font glyphs missing.");
                font.atlasPopulationMode=AtlasPopulationMode.Static;
                font.material.SetFloat(ShaderUtilities.ID_OutlineWidth,.12f);
                font.material.SetColor(ShaderUtilities.ID_OutlineColor,style.navy);
                AssetDatabase.CreateAsset(font,path);AssetDatabase.AddObjectToAsset(font.material,font);
                foreach(var texture in font.atlasTextures)AssetDatabase.AddObjectToAsset(texture,font);
            }
            font.name="CourseMarkerFont";
            font.material.SetColor(ShaderUtilities.ID_OutlineColor,style.navy);
            EditorUtility.SetDirty(font);EditorUtility.SetDirty(font.material);
        }
        private static Material Material(string name,Color tint,bool unlit=false)
        {
            string path=Art+"/"+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find(unlit?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            m.name=name;m.SetColor("_BaseColor",tint);if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.18f);
            EditorUtility.SetDirty(m);return m;
        }
        private static GameObject BuildPrefab(RaceCourseMarker.MarkerKind kind,float half)
        {
            bool start=kind==RaceCourseMarker.MarkerKind.Start;
            string title=start?"START":"FINISH";
            var root=new GameObject(title+" | jungle race gate");
            try
            {
                var marker=root.AddComponent<RaceCourseMarker>();marker.kind=kind;marker.riverHalfWidth=half;
                marker.sign=new GameObject("Gate board and posts").transform;marker.sign.SetParent(root.transform,false);
                var sign=marker.sign;
                var accent=start?cyan:gold;
                float span=half+style.bankInset, h=style.boardHeight;
                for(int side=-1;side<=1;side+=2)
                {
                    var foot=new Vector3(side*span, h*.5f-.5f,0);
                    Box(sign,"Timber post",foot,new Vector3(.72f,h+1,.72f),wood);
                    Box(sign,"Post front bevel",foot+new Vector3(0,0,-.38f),new Vector3(.46f,h+.6f,.08f),woodLight);
                    Box(sign,"Post cap",new Vector3(side*span,h+.15f,0),new Vector3(1.05f,.25f,1.05f),accent);
                    foreach(float y in new[]{1.2f,h-.65f})for(int strand=0;strand<3;strand++)
                        Shape(sign,"Rope binding",PrimitiveType.Cylinder,new Vector3(side*span,y+strand*.14f,0),new Vector3(.97f,.045f,.97f),rope);
                }
                Box(sign,"Crossbeam",new Vector3(0,h+.25f,0),new Vector3(span*2+1,.55f,.78f),woodLight);
                // Keep the shared plaque on the river centreline, independently of the boats' starting lanes.
                float width=start?style.startBoardWidth:style.boardWidth;
                var plaque=new GameObject("Race sign plaque").transform;plaque.SetParent(sign,false);
                Box(plaque,"Board timber",new Vector3(0,h-.25f,0),new Vector3(width+2.8f,style.boardSize+.4f,.65f),wood);
                Box(plaque,"Board gold border",new Vector3(0,h-.25f,-.35f),new Vector3(width+2.55f,style.boardSize+.18f,.12f),accent);
                Box(plaque,"Front navy panel",new Vector3(0,h-.25f,-.44f),new Vector3(width+2.25f,style.boardSize-.12f,.10f),navy);
                Box(plaque,"Back navy panel",new Vector3(0,h-.25f,.37f),new Vector3(width+2.25f,style.boardSize-.12f,.12f),navy);
                var front=Label(plaque,title,new Vector3(0,h-.25f,-.51f),false,width);
                var back=Label(plaque,title,new Vector3(0,h-.25f,.45f),true,width);
                marker.frontLabel=front;marker.backLabel=back;
                for(int side=-1;side<=1;side+=2)for(int row=0;row<3;row++)for(int col=0;col<3;col++)
                    Box(plaque,"Checkered badge",new Vector3(side*(width*.5f+.3f)+col*.27f-.27f,h-.52f+row*.27f,-.51f),new Vector3(.27f,.27f,.025f),((row+col)%2==0)?cream:accent);
                var line=new GameObject("Checkered water line",typeof(MeshFilter),typeof(MeshRenderer));line.transform.SetParent(root.transform,false);
                var mesh=BuildLine(half);
                mesh.name=title+"_CheckeredLine";
                string meshPath=Art+"/"+title+"_CheckeredLine.asset";
                var existing=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if(existing){EditorUtility.CopySerialized(mesh,existing);Object.DestroyImmediate(mesh);mesh=existing;}else AssetDatabase.CreateAsset(mesh,meshPath);
                line.GetComponent<MeshFilter>().sharedMesh=mesh;
                marker.waterLine=line.GetComponent<MeshRenderer>();marker.waterLine.sharedMaterials=new[]{start?lineCyan:lineNavy,start?lineCream:lineGold,lineGold};
                marker.waterLine.shadowCastingMode=ShadowCastingMode.Off;marker.waterLine.receiveShadows=false;
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,Prefabs+"/"+title+"_Gate.prefab");return prefab;
            }
            finally {Object.DestroyImmediate(root);}
        }
        private static Mesh BuildLine(float half)
        {
            var vertices=new List<Vector3>();var triangles=new[]{new List<int>(),new List<int>(),new List<int>()};
            void Quad(float x0,float x1,float z0,float z1,int slot)
            {
                int n=vertices.Count;float y=style.waterClearance;
                vertices.AddRange(new[]{new Vector3(x0,y,z0),new Vector3(x1,y,z0),new Vector3(x1,y,z1),new Vector3(x0,y,z1)});
                triangles[slot].AddRange(new[]{n,n+2,n+1,n,n+3,n+2});
            }
            for(int row=0;row<style.checkerRows;row++)for(int col=0;col<style.checkerColumns;col++)
                Quad(Mathf.Lerp(-half,half,col/(float)style.checkerColumns),Mathf.Lerp(-half,half,(col+1f)/style.checkerColumns),
                    -style.lineDepth*.5f+row*style.lineDepth/style.checkerRows,-style.lineDepth*.5f+(row+1f)*style.lineDepth/style.checkerRows,(row+col)%2);
            Quad(-half,half,-style.lineDepth*.5f-.10f,-style.lineDepth*.5f,2);
            Quad(-half,half,style.lineDepth*.5f,style.lineDepth*.5f+.10f,2);
            var mesh=new Mesh{name="Checkered river finish ribbon"};mesh.SetVertices(vertices);mesh.subMeshCount=3;
            for(int i=0;i<3;i++)mesh.SetTriangles(triangles[i],i);
            mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
        private static TMP_Text Label(Transform parent,string value,Vector3 position,bool back,float width)
        {
            var go=new GameObject(back?"Back lettering":"Front lettering",typeof(TextMeshPro));go.transform.SetParent(parent,false);
            go.transform.localPosition=position;go.transform.localRotation=Quaternion.Euler(0,back?180:0,0);
            var text=go.GetComponent<TextMeshPro>();text.font=font;text.fontSharedMaterial=font.material;text.text=value;
            text.color=style.cream;text.alignment=TextAlignmentOptions.Center;text.enableAutoSizing=true;text.fontSizeMin=8;text.fontSizeMax=60;
            text.rectTransform.sizeDelta=new Vector2(width-1.5f,style.boardSize-.2f);text.textWrappingMode=TextWrappingModes.NoWrap;
            text.ForceMeshUpdate();go.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
            return text;
        }
        private static void Box(Transform parent,string name,Vector3 position,Vector3 scale,Material material)=>Shape(parent,name,PrimitiveType.Cube,position,scale,material);
        private static void Shape(Transform parent,string name,PrimitiveType type,Vector3 position,Vector3 scale,Material material)
        {
            var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=position;go.transform.localScale=scale;
            Object.DestroyImmediate(go.GetComponent<Collider>());go.GetComponent<MeshRenderer>().sharedMaterial=material;
        }
    }
}
