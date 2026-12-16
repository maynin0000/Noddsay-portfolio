using System.Collections.Generic;
using System.IO;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Editor
{
    public static class DesertUndergroundBuilder
    {
        private const string Art = "Assets/_Project/Art/Maps/DesertCarpet/Underground/";
        private const float Start = 45f, End = 265f, HalfWidth = 11f, Ceiling = 9.5f;
        private static readonly Dictionary<Material, Material> MaterialCopies = new Dictionary<Material, Material>();
        private struct Vertex { public Vector3 p; public Vector2 uv; }

        private sealed class Surface
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int> indices = new List<int>();
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u, float v0, float v1)
            {
                int i = vertices.Count;
                vertices.AddRange(new[] { a, b, c, d });
                uv.AddRange(new[] { new Vector2(0,v0), new Vector2(0,v1), new Vector2(u,v1), new Vector2(u,v0) });
                indices.AddRange(new[] { i,i+1,i+2,i,i+2,i+3 });
            }
            public Mesh Mesh(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32,
                    vertices = vertices.ToArray(), uv = uv.ToArray(), triangles = indices.ToArray() };
                mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
            }
        }

        private static GameObject MeshObject(string name, Mesh mesh, Material material, Transform parent, bool collision = true)
        {
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, Art + name + ".asset");
            var go = new GameObject(name); go.transform.SetParent(parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (collision) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        private static Material LocalMaterial(string name, Color color, float emission = 0, bool tiles = false)
        {
            string path = Art + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(Shader.Find("Noddsay/Desert/Underground Lit")) { name = name };
            material.SetColor("_BaseColor", color); material.SetColor("_EmissionColor", color * emission);
            material.SetFloat("_Pattern", tiles ? 1 : 0); material.enableInstancing = true;
            AssetDatabase.CreateAsset(material,path); return material;
        }

        internal static Material CopyMaterial(Material source)
        {
            if (MaterialCopies.TryGetValue(source, out var copy)) return copy;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
            string path = Art + source.name.Replace('/','_') + "_" + guid.Substring(0,8) + ".mat";
            copy = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!copy)
            {
                copy = new Material(Shader.Find("Noddsay/Desert/Underground Lit")) { name = source.name + " local lit" };
                string texture = source.HasProperty("_BaseMap") ? "_BaseMap" : source.HasProperty("_Albedo_Map") ? "_Albedo_Map" : "_MainTex";
                if (source.HasProperty(texture)) copy.SetTexture("_BaseMap", source.GetTexture(texture));
                Color color = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor")
                    : source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
                copy.SetColor("_BaseColor",color); copy.SetFloat("_Smoothness",0.6f);
                var serialized = new SerializedObject(source);
                var textures = serialized.FindProperty("m_SavedProperties.m_TexEnvs");
                foreach(string slot in new[]{"_BaseMap","_BaseColorMap","_MainTex","_Albedo_Map"})
                {
                    bool found=false;
                    for(int i=0;i<textures.arraySize;i++)
                    {
                        var pair=textures.GetArrayElementAtIndex(i);
                        if(pair.FindPropertyRelative("first").stringValue!=slot)continue;
                        var map=pair.FindPropertyRelative("second.m_Texture").objectReferenceValue as Texture;
                        if(!map)continue;copy.SetTexture("_BaseMap",map);found=true;break;
                    }
                    if(found)break;
                }
                var colors=serialized.FindProperty("m_SavedProperties.m_Colors");
                for(int i=0;i<colors.arraySize;i++)
                {
                    var pair=colors.GetArrayElementAtIndex(i);string key=pair.FindPropertyRelative("first").stringValue;
                    if(key=="_BaseColor"||key=="_Color")copy.SetColor("_BaseColor",pair.FindPropertyRelative("second").colorValue);
                }
                copy.enableInstancing = true; AssetDatabase.CreateAsset(copy,path);
            }
            MaterialCopies[source] = copy; return copy;
        }

        private static Bounds BoundsOf(GameObject g)
        {
            var renderers = g.GetComponentsInChildren<Renderer>(true);
            var b = renderers[0].bounds; foreach(var r in renderers) b.Encapsulate(r.bounds); return b;
        }

        private static GameObject Prop(string path, string name, float legacy, float offset, float width, Transform parent)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!source) throw new System.InvalidOperationException("Missing treasure: " + path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(source); go.name = name; go.transform.SetParent(parent);
            Quaternion authoredRotation=go.transform.rotation;
            float distance = DesertLoopCourse.FromLegacy(legacy);
            var point = DesertLoopCourse.At(distance) + DesertLoopCourse.Right(distance) * offset + Vector3.up * 0.12f;
            var b = BoundsOf(go); go.transform.localScale *= width / Mathf.Max(b.size.x,b.size.z);
            go.transform.rotation = Quaternion.LookRotation(DesertLoopCourse.Right(distance) * -Mathf.Sign(offset))*authoredRotation;
            b = BoundsOf(go); go.transform.position += new Vector3(point.x-b.center.x,point.y-b.min.y,point.z-b.center.z);
            foreach(var renderer in go.GetComponentsInChildren<Renderer>())
            {
                if(renderer.name.Contains("_COLL"))
                { renderer.enabled=false;PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);continue; }
                var materials = renderer.sharedMaterials;
                for(int i=0;i<materials.Length;i++) materials[i]=CopyMaterial(materials[i]);
                renderer.sharedMaterials=materials; PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            foreach(var collider in go.GetComponentsInChildren<Collider>())
            { collider.enabled=false; PrefabUtility.RecordPrefabInstancePropertyModifications(collider); }
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform); return go;
        }

        private static void BuildHall(Transform root)
        {
            var floor=new Surface(); var walls=new Surface(); var roof=new Surface(); var outside=new Surface();
            for(float legacy=Start;legacy<End;legacy+=1)
            {
                float a=DesertLoopCourse.FromLegacy(legacy), b=DesertLoopCourse.FromLegacy(legacy+1);
                var p=DesertLoopCourse.At(a)+Vector3.up*0.09f; var q=DesertLoopCourse.At(b)+Vector3.up*0.09f;
                var r=DesertLoopCourse.Right(a); var s=DesertLoopCourse.Right(b);
                var l0=p-r*HalfWidth; var l1=q-s*HalfWidth; var r0=p+r*HalfWidth; var r1=q+s*HalfWidth;
                var up=Vector3.up*Ceiling;
                floor.Quad(l0,l1,r1,r0,11,legacy/2,(legacy+1)/2);
                walls.Quad(l0,l0+up,l1+up,l1,Ceiling/2,legacy/3,(legacy+1)/3);
                walls.Quad(r0,r1,r1+up,r0+up,Ceiling/2,legacy/3,(legacy+1)/3);
                roof.Quad(l0+up,r0+up,r1+up,l1+up,11,legacy/3,(legacy+1)/3);
                var top=Vector3.up*(Ceiling+1);
                outside.Quad(p-r*13.5f+top,q-s*13.5f+top,q+s*13.5f+top,p+r*13.5f+top,4,legacy/5,(legacy+1)/5);
                outside.Quad(p-r*13.5f,q-s*13.5f,q-s*13.5f+top,p-r*13.5f+top,4,legacy/5,(legacy+1)/5);
                outside.Quad(p+r*13.5f,p+r*13.5f+top,q+s*13.5f+top,q+s*13.5f,4,legacy/5,(legacy+1)/5);
            }
            MeshObject("Deep palace floor",floor.Mesh("floor"),LocalMaterial("Deep floor",new Color(.38f,.3f,.21f),0,true),root);
            MeshObject("Deep palace walls",walls.Mesh("walls"),LocalMaterial("Deep walls",new Color(.3f,.25f,.2f),0,true),root);
            MeshObject("Deep palace ceiling",roof.Mesh("roof"),LocalMaterial("Deep ceiling",new Color(.13f,.16f,.19f),0,true),root);
            var stone=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Maps/DesertCarpet/SphinxStationStone.mat");
            MeshObject("Buried sandstone shell",outside.Mesh("shell"),stone,root);
        }

        internal static float LegacyProjection(Vector3 p, out Vector3 center, out float lateral)
        {
            float best=float.MaxValue, distance=0; center=Vector3.zero; lateral=0;
            for(int i=0;i<DesertLoopCourse.Samples;i++)
            {
                if(DesertLoopCourse.LegacyDistances[i]<30 || DesertLoopCourse.LegacyDistances[i]>280) continue;
                var a=DesertLoopCourse.SurfacePoints[i]; var v=DesertLoopCourse.SurfacePoints[i+1]-a;
                float t=Mathf.Clamp01(((p.x-a.x)*v.x+(p.z-a.z)*v.z)/(v.x*v.x+v.z*v.z));
                var q=a+v*t; float sq=(new Vector2(p.x-q.x,p.z-q.z)).sqrMagnitude;
                if(sq>=best)continue; best=sq; center=q;
                distance=Mathf.Lerp(DesertLoopCourse.LegacyDistances[i],DesertLoopCourse.LegacyDistances[i+1],t);
            }
            lateral=Vector3.Dot(p-center,DesertLoopCourse.Right(DesertLoopCourse.FromLegacy(distance)));
            return distance;
        }

        private static void Earth(Transform root)
        {
            var ground=GameObject.Find("Sand road and sculpted dunes");
            var old=ground.GetComponent<MeshFilter>().sharedMesh; var vertices=old.vertices; var original=old.vertices;
            for(int i=0;i<vertices.Length;i++)
            {
                float legacy=LegacyProjection(vertices[i],out _,out float side);
                float offset=Mathf.Abs(side);
                if(legacy<35 || legacy>275 || offset<12.8f || offset>34)continue;
                var p=DesertLoopCourse.At(DesertLoopCourse.FromLegacy(legacy));
                float weight=(1-Mathf.SmoothStep(0,1,(offset-15)/19))*Mathf.SmoothStep(0,1,(legacy-35)/10)
                    *(1-Mathf.SmoothStep(0,1,(legacy-265)/10));
                vertices[i].y=Mathf.Max(vertices[i].y,Mathf.Lerp(vertices[i].y,p.y+Ceiling+1,weight));
            }
            var indices=new List<int>(); var triangles=old.triangles;
            for(int i=0;i<triangles.Length;i+=3)
            {
                var p=(original[triangles[i]]+original[triangles[i+1]]+original[triangles[i+2]])/3;
                float legacy=LegacyProjection(p,out _,out float side);
                var road=DesertLoopCourse.At(DesertLoopCourse.FromLegacy(legacy));
                bool hole=legacy>44 && legacy<266 && Mathf.Abs(side)<12.8f && p.y<road.y+Ceiling+.7f;
                if(!hole)indices.AddRange(new[]{triangles[i],triangles[i+1],triangles[i+2]});
            }
            var mesh=Object.Instantiate(old); mesh.name="DeepDunes"; mesh.vertices=vertices; mesh.triangles=indices.ToArray();
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); AssetDatabase.CreateAsset(mesh,Art+"DeepDunes.asset");
            Undo.RecordObject(ground.GetComponent<MeshFilter>(),"Underground overburden");
            Undo.RecordObject(ground.GetComponent<MeshCollider>(),"Underground terrain openings");
            ground.GetComponent<MeshFilter>().sharedMesh=mesh; ground.GetComponent<MeshCollider>().sharedMesh=mesh;
        }

        private static void RebuildRoads()
        {
            foreach(int edge in new[]{0,-1,1})
            {
                string name=edge==0?"Eight road deck":edge<0?"Eight left parapet":"Eight right parapet";
                var go=GameObject.Find(name); var mesh=DesertEightBuilder.Ribbon(edge); mesh.name="Deep"+edge;
                if(edge!=0)for(int sub=0;sub<mesh.subMeshCount;sub++)
                {
                    var old=mesh.GetTriangles(sub); var kept=new List<int>();
                    for(int i=0;i<old.Length;i+=3)
                    {
                        int row=Mathf.Min(old[i],Mathf.Min(old[i+1],old[i+2]))/4;
                        float legacy=DesertLoopCourse.LegacyDistances[row];
                        if(legacy<44 || legacy>266)kept.AddRange(new[]{old[i],old[i+1],old[i+2]});
                    }
                    mesh.SetTriangles(kept,sub);
                }
                AssetDatabase.CreateAsset(mesh,Art+"DeepRoad"+edge+".asset");
                Undo.RecordObject(go.GetComponent<MeshFilter>(),"Deep road profile"); Undo.RecordObject(go.GetComponent<MeshCollider>(),"Deep road collision");
                go.GetComponent<MeshFilter>().sharedMesh=mesh; go.GetComponent<MeshCollider>().sharedMesh=mesh;
            }
            foreach(var t in Object.FindObjectsByType<Transform>())
            {
                if(t.name!="Eight route arrow")continue;
                var filter=t.GetComponent<MeshFilter>(); var mesh=Object.Instantiate(filter.sharedMesh); var vertices=mesh.vertices;
                for(int k=0;k<vertices.Length;k++)
                {
                    float best=float.MaxValue, legacy=0;
                    for(int i=0;i<DesertLoopCourse.Samples;i++)
                    {
                        var a=DesertLoopCourse.SurfacePoints[i];var v=DesertLoopCourse.SurfacePoints[i+1]-a;
                        float f=Mathf.Clamp01(Vector3.Dot(vertices[k]-a,v)/v.sqrMagnitude); float sq=(vertices[k]-a-v*f).sqrMagnitude;
                        if(sq>=best)continue;best=sq;legacy=Mathf.Lerp(DesertLoopCourse.LegacyDistances[i],DesertLoopCourse.LegacyDistances[i+1],f);
                    }
                    vertices[k].y-=DesertLoopCourse.Depth(legacy);
                }
                mesh.vertices=vertices; mesh.RecalculateBounds(); mesh.RecalculateNormals();
                AssetDatabase.CreateAsset(mesh,Art+"DeepArrow"+filter.sharedMesh.name+".asset");
                Undo.RecordObject(filter,"Deep route arrow");filter.sharedMesh=mesh;
            }
        }

        private static List<Vertex> Clip(List<Vertex> poly,int axis,float plane,float sign)
        {
            var output=new List<Vertex>();if(poly.Count==0)return output;
            var a=poly[poly.Count-1];float da=(a.p[axis]-plane)*sign;
            foreach(var b in poly)
            {
                float db=(b.p[axis]-plane)*sign;
                if((da>=0)!=(db>=0))
                {
                    float t=da/(da-db);output.Add(new Vertex{p=Vector3.Lerp(a.p,b.p,t),uv=Vector2.Lerp(a.uv,b.uv,t)});
                }
                if(db>=0)output.Add(b);a=b;da=db;
            }
            return output;
        }

        private static void Emit(List<Vertex> poly,List<Vertex> output)
        {for(int i=1;i+1<poly.Count;i++){output.Add(poly[0]);output.Add(poly[i]);output.Add(poly[i+1]);}}

        private static void BuildPortals(Transform root)
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CGM_EgyptPack/Prefabs/Buildings/LVL_3/Present_House_LVL_3/CGM_ENV_BLD_LVL3_palace1.prefab");
            var mesh=source.GetComponent<MeshFilter>().sharedMesh;var vertices=mesh.vertices;var uv=mesh.uv;var triangles=mesh.triangles;
            var output=new List<Vertex>();
            var aperture=new Bounds(new Vector3(3.8f,-2.4f,0),new Vector3(4,5.8f,4));
            for(int i=0;i<triangles.Length;i+=3)
            {
                var poly=new List<Vertex>();for(int k=0;k<3;k++){int v=triangles[i+k];poly.Add(new Vertex{p=vertices[v],uv=uv[v]});}
                poly=Clip(poly,0,2.7f,1);
                for(int axis=0;axis<3&&poly.Count>0;axis++)
                {
                    Emit(Clip(poly,axis,aperture.min[axis],-1),output);poly=Clip(poly,axis,aperture.min[axis],1);
                    Emit(Clip(poly,axis,aperture.max[axis],1),output);poly=Clip(poly,axis,aperture.max[axis],-1);
                }
            }
            foreach(bool entry in new[]{true,false})
            {
                float d=DesertLoopCourse.FromLegacy(entry?Start:End);var p=DesertLoopCourse.At(d);var right=DesertLoopCourse.Right(d);var forward=DesertLoopCourse.Tangent(d);
                if(!entry){forward=-forward;right=-right;}
                var points=new Vector3[output.Count];var uvs=new Vector2[output.Count];var indices=new int[output.Count];
                for(int i=0;i<points.Length;i++)
                {
                    var v=output[i].p;float width=Mathf.Abs(v.z)<=.8f?Mathf.Abs(v.z)*8:6.4f+(Mathf.Abs(v.z)-.8f)/4.3f*9.6f;
                    points[i]=p-forward*(v.x-3.8f)*.9f+right*Mathf.Sign(v.z)*width+Vector3.up*((v.y+4.48f)*1.7f+.1f);
                    uvs[i]=output[i].uv;indices[i]=i;
                }
                var facade=new Mesh{name=entry?"Deep entrance facade":"Deep exit facade",indexFormat=IndexFormat.UInt32,vertices=points,uv=uvs,triangles=indices};
                facade.RecalculateNormals();facade.RecalculateBounds();
                var original=source.GetComponent<Renderer>().sharedMaterial;
                var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));mat.SetTexture("_BaseMap",original.mainTexture);mat.SetFloat("_Smoothness",.15f);
                AssetDatabase.CreateAsset(mat,Art+(entry?"Entrance":"Exit")+"Facade.mat");
                MeshObject(facade.name,facade,mat,root);
            }
        }

        private static void DressTreasure(Transform root)
        {
            const string chest="Assets/POLY STYLE - Fantasy Treasure Chest/Fantasy Treasure Chest_URP/Prefabs/Chest/";
            const string coins="Assets/REAL_DEDICATED/BasicTreasureCoins/Prefabs/CoinPile_Gold.prefab";
            var gems=new[]{LocalMaterial("Deep sapphire",new Color(.03f,.25f,1),.15f),LocalMaterial("Deep emerald",new Color(.02f,.8f,.35f),.12f),
                LocalMaterial("Deep ruby",new Color(1,.035f,.15f),.1f),LocalMaterial("Deep amethyst",new Color(.55f,.12f,.95f),.12f)};
            for(int row=0;row<20;row++)foreach(int side in new[]{-1,1})
            {
                float legacy=84+row*6.4f;
                var ornate=Prop(chest+"Treasure_Chest_"+(row%5+1)+(row%2==0?"b":"c")+".prefab","POLY STYLE | ornate treasure chest",legacy,side*8.9f,2.2f,root);
                ornate.transform.Rotate(0,(row%3-1)*13,0);PrefabUtility.RecordPrefabInstancePropertyModifications(ornate.transform);
                if(row%2==0)Prop("Assets/ChestFree/chest_open.prefab","Treasure Set | open chest",legacy+2.2f,side*9.3f,1.8f,root);
                else Prop("Assets/ChestFree/chest_close.prefab","Treasure Set | closed chest",legacy+2,side*9.5f,1.6f,root);
                for(int k=0;k<3;k++)
                {
                    float s=legacy+k*1.2f;float offset=side*(5.9f+k*1.4f);
                    Prop(coins,"Basic Treasure Coins | gold mound",s,offset,2.3f+k*.35f,root);
                    if(k==1)Prop("Assets/ChestFree/coins.prefab","Treasure Set | scattered coins",s+1,side*7,1.6f,root);
                    var gem=GameObject.CreatePrimitive(PrimitiveType.Sphere);gem.name="Scattered royal gem";gem.transform.SetParent(root);
                    float distance=DesertLoopCourse.FromLegacy(s);
                    gem.transform.position=DesertLoopCourse.At(distance)+DesertLoopCourse.Right(distance)*offset+Vector3.up*(.4f+k*.1f);
                    gem.transform.localScale=new Vector3(.28f,.42f,.28f);gem.GetComponent<Renderer>().sharedMaterial=gems[(row+k)%gems.Length];
                    Object.DestroyImmediate(gem.GetComponent<Collider>());
                }
            }
            var flame=new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Maps/DesertCarpet/GoldenSandWake.mat"));
            flame.name="Deep fire";AssetDatabase.CreateAsset(flame,Art+"DeepFire.mat");
            for(int i=0;i<17;i++)
            {
                float legacy=55+i*12;int side=i%2==0?-1:1;
                var bowl=Prop("Assets/CGM_EgyptPack/Prefabs/Props/CGM_ENV_PRP_fire_bowl1.prefab","Deep gallery brazier",legacy,side*9.8f,1.1f,root);
                var fire=new GameObject("Warm local torch");fire.transform.SetParent(root);fire.transform.position=BoundsOf(bowl).center+Vector3.up*.85f;
                var light=fire.AddComponent<Light>();light.type=LightType.Point;light.intensity=25;light.range=18;light.color=new Color(1,.53f,.17f);light.shadows=LightShadows.None;
                var ps=fire.AddComponent<ParticleSystem>();var main=ps.main;main.startLifetime=.7f;main.startSpeed=.5f;main.startSize=new ParticleSystem.MinMaxCurve(.12f,.4f);
                main.startColor=new Color(1,.5f,.08f,.8f);main.maxParticles=24;main.simulationSpace=ParticleSystemSimulationSpace.World;
                var emission=ps.emission;emission.rateOverTime=20;var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Cone;shape.radius=.13f;shape.angle=8;shape.rotation=new Vector3(-90,0,0);
                var color=ps.colorOverLifetime;color.enabled=true;var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(new Color(1,.9f,.3f),0),new GradientColorKey(new Color(1,.18f,.02f),1)},new[]{new GradientAlphaKey(.8f,0),new GradientAlphaKey(0,1)});color.color=gradient;
                ps.GetComponent<ParticleSystemRenderer>().sharedMaterial=flame;
                if(i%2==0)
                {
                    var pillar=Prop("Assets/CGM_EgyptPack/Prefabs/Buildings/LVL_3/Present_House_LVL_3/CGM_ENV_BLD_LVL3_sharp_pillar1.prefab","Royal underground pillar",legacy+3,-side*10.2f,1.5f,root);
                    var bounds=BoundsOf(pillar);
                    if(bounds.size.y>8.5f)
                    {
                        float bottom=bounds.min.y;pillar.transform.localScale*=8.5f/bounds.size.y;
                        bounds=BoundsOf(pillar);pillar.transform.position+=Vector3.up*(bottom-bounds.min.y);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(pillar.transform);
                    }
                    var lamp=new GameObject("Blue jewel fill");lamp.transform.SetParent(root);float d=DesertLoopCourse.FromLegacy(legacy+3);
                    lamp.transform.position=DesertLoopCourse.At(d)+DesertLoopCourse.Right(d)*(-side*8)+Vector3.up*5;
                    var blue=lamp.AddComponent<Light>();blue.type=LightType.Point;blue.color=new Color(.2f,.45f,1);blue.range=13;blue.intensity=8;blue.shadows=LightShadows.None;
                }
            }
        }

        private static void ClearRampDecorations(Transform world)
        {
            var ground=GameObject.Find("Sand road and sculpted dunes").GetComponent<MeshCollider>();
            foreach(var t in world.GetComponentsInChildren<Transform>(true))
            {
                if(!t.name.StartsWith("Desert asset |")&&!t.name.StartsWith("Oasis layer |")&&!t.name.StartsWith("Village |"))continue;
                var b=BoundsOf(t.gameObject);float legacy=LegacyProjection(b.center,out _,out float side);
                if(legacy<35||legacy>275||Mathf.Abs(side)>35||DesertLoopCourse.Depth(legacy)>10)continue;
                Undo.RecordObject(t,"Clear underground ramps");var direction=DesertLoopCourse.Right(DesertLoopCourse.FromLegacy(legacy))*Mathf.Sign(side==0?1:side);
                if(Mathf.Abs(side)<18)t.position+=direction*(24-Mathf.Abs(side));b=BoundsOf(t.gameObject);
                if(ground.Raycast(new Ray(new Vector3(b.center.x,500,b.center.z),Vector3.down),out var hit,1000))t.position+=Vector3.up*(hit.point.y-b.min.y);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
        }

        public static void RepairTreasurePoses()
        {
            foreach(var t in Object.FindObjectsByType<Transform>())
            {
                if(!t.name.StartsWith("Treasure Set |"))continue;
                var source=PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                if(!source)continue;var before=BoundsOf(t.gameObject);
                float legacy=LegacyProjection(before.center,out _,out float offset);
                float d=DesertLoopCourse.FromLegacy(legacy);
                Undo.RecordObject(t,"Preserve treasure model authored orientation");
                t.rotation=Quaternion.LookRotation(DesertLoopCourse.Right(d)*-Mathf.Sign(offset))*source.transform.rotation;
                var after=BoundsOf(t.gameObject);
                t.position+=new Vector3(before.center.x-after.center.x,DesertLoopCourse.At(d).y+.12f-after.min.y,before.center.z-after.center.z);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
        }

        public static void RebuildHorizon()
        {
            var go=GameObject.Find("Distant sand horizon");var outer=go.GetComponent<Renderer>().bounds;
            var terrain=GameObject.Find("Sand road and sculpted dunes").GetComponent<Renderer>().bounds;
            var surface=new Surface();float y=outer.max.y;
            surface.Quad(new Vector3(outer.min.x,y,outer.min.z),new Vector3(outer.min.x,y,outer.max.z),new Vector3(terrain.min.x,y,outer.max.z),new Vector3(terrain.min.x,y,outer.min.z),1,0,1);
            surface.Quad(new Vector3(terrain.max.x,y,outer.min.z),new Vector3(terrain.max.x,y,outer.max.z),new Vector3(outer.max.x,y,outer.max.z),new Vector3(outer.max.x,y,outer.min.z),1,0,1);
            surface.Quad(new Vector3(terrain.min.x,y,outer.min.z),new Vector3(terrain.min.x,y,terrain.min.z),new Vector3(terrain.max.x,y,terrain.min.z),new Vector3(terrain.max.x,y,outer.min.z),1,0,1);
            surface.Quad(new Vector3(terrain.min.x,y,terrain.max.z),new Vector3(terrain.min.x,y,outer.max.z),new Vector3(terrain.max.x,y,outer.max.z),new Vector3(terrain.max.x,y,terrain.max.z),1,0,1);
            var mesh=surface.Mesh("DeepHorizon");var vertices=mesh.vertices;
            for(int i=0;i<vertices.Length;i++)vertices[i]=go.transform.InverseTransformPoint(vertices[i]);
            mesh.vertices=vertices;mesh.RecalculateBounds();mesh.RecalculateNormals();
            var asset=AssetDatabase.LoadAssetAtPath<Mesh>(Art+"DeepHorizon.asset");
            if(!asset){AssetDatabase.CreateAsset(mesh,Art+"DeepHorizon.asset");asset=mesh;}
            else {Undo.RecordObject(asset,"Horizon outside underground volume");EditorUtility.CopySerialized(mesh,asset);Object.DestroyImmediate(mesh);}
            Undo.RecordObject(go.GetComponent<MeshFilter>(),"Open backdrop below tunnel");go.GetComponent<MeshFilter>().sharedMesh=asset;
        }

        public static void Apply()
        {
            if(EditorApplication.isPlaying || GameObject.Find("Desert underground | long treasure gallery"))
                throw new System.InvalidOperationException("Underground already built, or editor is playing.");
            Directory.CreateDirectory(Art); MaterialCopies.Clear();
            var world=GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform;
            var old=GameObject.Find("Egyptian palace | dark treasure passage");
            if(old){Undo.RecordObject(old,"Retire short treasure room");old.SetActive(false);}
            var root=new GameObject("Desert underground | long treasure gallery");root.transform.SetParent(world);
            Undo.RegisterCreatedObjectUndo(root,"Build long underground gallery");
            RebuildRoads(); BuildHall(root.transform); Earth(root.transform); RebuildHorizon();
            BuildPortals(root.transform); DressTreasure(root.transform); ClearRampDecorations(world);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());AssetDatabase.SaveAssets();
        }
    }
}
