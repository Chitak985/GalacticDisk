#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using GalacticDisk;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;

[InitializeOnLoad]
public static class MergerChecks
{
    private static int checks;
    private static double lastReadbackMs;
    private const string PlayKey="GalacticDisk.MergerChecks.Play";
    static MergerChecks(){if(SessionState.GetBool(PlayKey,false))EditorApplication.update+=WaitForPlayMode;}
    public static void Begin()
    {
        SessionState.SetBool(PlayKey,true);EditorApplication.update+=WaitForPlayMode;
        EditorApplication.isPlaying=true;
    }
    private static void WaitForPlayMode()
    {
        if(!EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode && !Application.isPlaying)return;
        EditorApplication.update-=WaitForPlayMode;SessionState.SetBool(PlayKey,false);Run();
    }
    public static void Run()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.SPACECENTER;
            Parsing();WarpChecks();TailChecks();
            Directory.CreateDirectory("MergerVerification");
            var parsed=ConfigNode.Parse(File.ReadAllText("MergerExample.txt"));
            GameDatabase.Instance.nodes.Clear();FlightGlobals.Bodies.Clear();
            foreach(var node in parsed.GetNodes("GalacticDiskDefinition"))
            {node.AddValue("objectScale",1);node.AddValue("renderScale",1);GameDatabase.Instance.nodes.Add(node);}
            GameDatabase.Instance.nodes.Add(parsed.GetNode(MergerConfig.NodeName));
            var body1=Body("NGC2207",new Vector3(-55,0,0));var body2=Body("IC2163",new Vector3(55,0,0));
            var manager=new GameObject("Merger manager").AddComponent<GalacticDiskGenerator>();
            var timer=Stopwatch.StartNew();manager.LoadDefinitions();double buildTime=timer.Elapsed.TotalSeconds;
            Check(MergerRegistry.Count==1,"The third config creates one merger group");
            var merger=MergerRegistry.Renderers[0];
            var first=DiskSceneCache.GetDisks("NGC2207")[0];var second=DiskSceneCache.GetDisks("IC2163")[0];
            Check(merger.Ready && merger.BridgeStarCount==merger.Config.starCount,"Bridge resources and mesh stars are ready");
            Check(merger.IsManaging(first.volume) && merger.IsManaging(second.volume),"Both galaxies are owned by the shared renderer");
            int builds=GalaxyCloudCache.BuildCount,fields=merger.TextureBuildCount;
            var field=(MergerField)typeof(MergerDiskRenderer).GetField("field",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(merger);
            int fieldId=field.emission.GetInstanceID();
            var camera=new GameObject("Merger camera").AddComponent<Camera>();camera.cullingMask=1<<10;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.farClipPlane=1000;camera.fieldOfView=48;
            camera.transform.position=new Vector3(-210,280,-420);camera.transform.LookAt(Vector3.zero);
            byte[] exterior=Capture(camera,"Exterior.png",960,640);
            Debug.Log("MERGER_DRAW: light="+Light(exterior)+" draws="+DiskRenderOrder.Stats(camera).detailDraws+" disks="+DiskRenderOrder.Stats(camera).detailedDisks+" ready="+merger.Ready+" bounds="+merger.DrawBounds+" buffers="+camera.GetCommandBuffers(DiskRenderOrder.DrawEvent).Length);
            Check(Light(exterior)>100000,"The actual merger shader renders visible galaxies and bridge");
            var eye=camera.transform.position;var view=camera.transform.rotation;
            var frameReference=Capture(camera,"Frame-reference.png",480,320);
            foreach(var frame in new[]{Quaternion.Euler(31,73,-17),Quaternion.Euler(-27,-138,45)})
            {
                Planetarium.Rotation=frame;body1.scaledBody.transform.position=frame*Vector3.left*55;body2.scaledBody.transform.position=frame*Vector3.right*55;
                camera.transform.position=frame*eye;camera.transform.rotation=frame*view;
                var image=Capture(camera,"Frame-rotated.png",480,320);long error=0;for(int i=0;i<image.Length;i++)error+=Math.Abs(image[i]-frameReference[i]);
                Check(error<Light(frameReference)*.01,"V2 shared merger image stays fixed under a common world-frame rotation");
            }
            // When disk up is parallel to the separation, the fallback axes must rotate too.
            var oldEuler=new Vector3(first.config.rotationX,first.config.rotationY,first.config.rotationZ);
            first.config.rotationX=first.config.rotationY=0;first.config.rotationZ=-90;
            Quaternion? basis=null;
            foreach(var frame in new[]{Quaternion.identity,Quaternion.Euler(41,39,73),Quaternion.Euler(-13,-151,-49)})
            {
                Planetarium.Rotation=frame;body1.scaledBody.transform.position=frame*Vector3.left*55;body2.scaledBody.transform.position=frame*Vector3.right*55;
                first.LateUpdate();second.LateUpdate();Check(merger.IsManaging(first.volume),"Degenerate-up merger layout is valid");
                var rotation=(Quaternion)typeof(MergerDiskRenderer).GetField("frameRotation",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(merger);
                if(basis==null)basis=rotation;else Check(Quaternion.Angle(rotation,frame*basis.Value)<.05f,"Fallback merger basis belongs to the inertial sky frame");
            }
            first.config.rotationX=oldEuler.x;first.config.rotationY=oldEuler.y;first.config.rotationZ=oldEuler.z;
            Planetarium.Rotation=Quaternion.identity;body1.scaledBody.transform.position=Vector3.left*55;body2.scaledBody.transform.position=Vector3.right*55;first.LateUpdate();second.LateUpdate();
            camera.transform.position=eye;camera.transform.rotation=view;

            int pink=0;for(int i=0;i<exterior.Length;i+=3)if(exterior[i]>230&&exterior[i+1]<15&&exterior[i+2]>230)pink++;
            Check(pink<100,"No unsupported pink shader output");
            var stats=DiskRenderOrder.Stats(camera);Check(stats.detailedDisks==1 && stats.detailDraws>=4,"One shared volume plus the existing galaxy/bridge meshes, no duplicate galaxy volumes");
            camera.transform.position=new Vector3(-140,200,-300);camera.transform.LookAt(new Vector3(20,0,15));camera.fieldOfView=34;
            Capture(camera,"Preview.png",1200,800);
            camera.transform.position=new Vector3(-210,280,-420);camera.transform.LookAt(Vector3.zero);camera.fieldOfView=48;
            // A small motion remains finite and the other side renders too.
            camera.transform.position+=Vector3.right*0.01f;var moved=Capture(camera,"Exterior-tiny-motion.png",480,320);
            Check(Light(moved)>20000,"Tiny camera motions retain the merger");
            camera.transform.position=new Vector3(210,-240,420);camera.transform.LookAt(Vector3.zero);
            Check(Light(Capture(camera,"Underside.png",640,420))>50000,"The lower side renders a genuine volume");
            camera.transform.position=new Vector3(-210,280,-420);camera.transform.LookAt(Vector3.zero);
            var material=(Material)typeof(MergerDiskRenderer).GetField("volumeMaterial",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(merger);
            var packed=material.GetVectorArray("_Source2");float opacity=packed[11].x;packed[11].x=0;material.SetVectorArray("_Source2",packed);
            var noDust=Capture(camera,"Without-secondary-dust.png",960,640);long difference=0;
            for(int i=0;i<exterior.Length;i++)difference+=Math.Abs(exterior[i]-noDust[i]);
            Check(difference>10000,"Secondary dust contributes to the common light/absorption integration");
            packed[11].x=opacity;material.SetVectorArray("_Source2",packed);
            camera.transform.position=merger.transform.parent.TransformPoint(field.curves[0].Point(0.5f)*110)+Vector3.up*0.01f;
            camera.transform.LookAt(camera.transform.position+Vector3.forward);
            var inside=Capture(camera,"Inside-bridge.png",480,320);double insideTime=lastReadbackMs;
            Check(Light(inside)>0 && insideTime<30000,"Inside view finishes with a bounded sample budget");
            // Extreme zoom replaces the whole unresolved interaction with one dot.
            camera.transform.position=Vector3.back*1e7f;camera.transform.rotation=Quaternion.identity;
            Capture(camera,"Distant-dot.png",480,320);stats=DiskRenderOrder.Stats(camera);
            Check(stats.dotDisks==1 && stats.detailedDisks==0 && stats.detailDraws==0,"Unresolved pair submits no volume/star draws");
            RendererVersionChecks.Invoke(merger,"UpdateDotLight",0f,0f,0f);
            var dotConfig=(GalaxyConfig)typeof(MergerDiskRenderer).GetField("dotConfig",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(merger);
            Check(dotConfig.colorBulge.r==0 && dotConfig.colorBulge.g==0 && dotConfig.colorBulge.b==0,"Zero source/bridge opacity also removes the combined dot light");
            camera.transform.position=new Vector3(-210,280,-420);camera.transform.LookAt(Vector3.zero);camera.fieldOfView=0.001f;
            Capture(camera,"Extreme-zoom.png",480,320);Check(DiskRenderOrder.Stats(camera).detailedDisks==1,"Extreme zoom restores the large detailed shape");camera.fieldOfView=48;
            body2.scaledBody.transform.position=body1.scaledBody.transform.position;
            camera.transform.position=new Vector3(-210,280,-420);camera.transform.LookAt(Vector3.zero);
            Capture(camera,"Coincident-centers.png",480,320);Check(DiskRenderOrder.Stats(camera).detailedDisks==2,"Coincident centers fall back to the independent disks");
            body2.scaledBody.transform.position=Vector3.right*55;
            // Translate the entire setup to astronomical coordinates without GPU overflow.
            first.config.objectScale=second.config.objectScale=8e14f;
            Vector3 origin=new Vector3(2.08e24f/6000f,0,0);body1.scaledBody.transform.position=origin+Vector3.left*55*8e14f;
            body2.scaledBody.transform.position=origin+Vector3.right*55*8e14f;
            camera.transform.position=origin+new Vector3(-210,280,-420)*8e14f;
            camera.transform.LookAt(origin);Check(Light(Capture(camera,"Astronomical-scale.png",480,320))>20000,"Pair matrices remain stable at extreme scale");
            first.config.objectScale=second.config.objectScale=1;body1.scaledBody.transform.position=Vector3.left*55;body2.scaledBody.transform.position=Vector3.right*55;
            camera.transform.position=new Vector3(-210,280,-420);camera.transform.LookAt(Vector3.zero);
            DiskSceneCache.BeginSceneChange(GameScenes.TRACKSTATION);
            if(!Application.isPlaying)RendererVersionChecks.Invoke(merger,"OnDisable");
            Capture(camera,"During-scene-change.png",240,160);Check(DiskRenderOrder.Stats(camera).detailedDisks==0,"Scene changes remove all merger camera draws");
            HighLogic.LoadedScene=GameScenes.TRACKSTATION;DiskSceneCache.CompleteSceneChange(GameScenes.TRACKSTATION);
            if(!Application.isPlaying)RendererVersionChecks.Invoke(merger,"OnEnable");
            Check(Light(Capture(camera,"Tracking-station.png",480,320))>20000,"Tracking station reuses the merger");
            Check(field.emission.GetInstanceID()==fieldId && merger.TextureBuildCount==fields && GalaxyCloudCache.BuildCount==builds,"Scene transition reuses both galaxies and bridge resources");
            // Toolbar regeneration changes one source, then the group reconnects.
            var oldVolume=first.volume;GalacticDiskGenerator.RegenerateDisk(first.gameObject,first.config);
            for(int i=0;i<30;i++)MergerRegistry.Tick();
            Capture(camera,"Rebound-source.png",480,320);
            Check(first.volume!=oldVolume && merger.IsManaging(first.volume) && DiskRenderOrder.Stats(camera).detailedDisks==1,"Regenerated galaxy rebinds without a duplicate draw");
            Check(field.emission.GetInstanceID()==fieldId,"Rebinding does not rebuild bridge textures");
            if(merger.Config.curves.Exists(curve=>curve.armBody==1))
            {
                Vector3 before=FirstAttached(field.curves,1).Point(0.3f);
                first.config.rotationY+=12;first.LateUpdate();
                typeof(MergerDiskRenderer).GetField("nextAttachmentCheck",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(merger,-1f);
                Capture(camera,"Rotated-arm-attachment.png",480,320);
                var refreshed=(MergerField)typeof(MergerDiskRenderer).GetField("field",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(merger);
                Check(refreshed.emission.GetInstanceID()!=fieldId && Vector3.Distance(before,FirstAttached(refreshed.curves,1).Point(0.3f))>0.01f,"Arm-attached tidal material follows source disk rotation");
                int refreshedBuilds=merger.TextureBuildCount;Capture(camera,"Cached-arm-attachment.png",480,320);
                Check(merger.TextureBuildCount==refreshedBuilds,"Static attached arms do not regenerate on every render");
            }
            MergerRegistry.Clear();Check(first.volume.merger==null && second.volume.merger==null,"Removing merger restores source ownership");
            Capture(camera,"Independent-again.png",480,320);Check(DiskRenderOrder.Stats(camera).detailedDisks==2,"Both ordinary galaxies render after removing the group");
            Check(GalaxyDetailNoise.Users==2,"Merger releases its extra shared-noise reference");
            DiskSceneCache.Clear();Check(GalaxyCloudCache.ActiveCount==0 && GalaxyStructureField.ActiveCount==0 && GalaxyDetailNoise.Users==0,"All merger and original resources release cleanly");
            UnityEngine.Object.DestroyImmediate(camera.gameObject);UnityEngine.Object.DestroyImmediate(manager.gameObject);
            foreach(var body in new[]{body1,body2}){UnityEngine.Object.DestroyImmediate(body.scaledBody);UnityEngine.Object.DestroyImmediate(body.gameObject);}
            FlightGlobals.Bodies.Clear();GameDatabase.Instance.nodes.Clear();
            var missing=new ConfigNode(MergerConfig.NodeName);missing.AddValue("mergerBody1","Absent1");missing.AddValue("mergerBody2","Absent2");missing.AddValue("silenceNoBodyError",true);
            GameDatabase.Instance.nodes.Add(missing);int messages=0;Application.LogCallback listener=(message,trace,type)=>{if(message.Contains("[GalacticDisk]"))messages++;};
            Application.logMessageReceived+=listener;MergerRegistry.LoadDefinitions();Application.logMessageReceived-=listener;
            Check(MergerRegistry.Count==0 && messages==0,"Missing-body opt-out silently skips a merger");GameDatabase.Instance.nodes.Clear();
            File.WriteAllText("MergerVerification/Merger.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\n"+
                "Actual three-node example, parsing/defaults, invertible distortion, shared rendering and dust, 3D bridge/tails/stars;\n"+
                "arm-aligned spines and tangent joins, tapered widths, diffuse envelopes, gas-poor stellar streams, attachment refresh/cache;\n"+
                "close/underside/astronomical views, dots-only draws and extreme zoom; scene caching and toolbar rebind; cleanup and silent missing bodies.\n"+
                "Generation: "+buildTime.ToString("F2")+" s. Inside 480x320 synchronous draw/readback: "+insideTime.ToString("F1")+" ms (not a KSP FPS benchmark).\n"+
                "KSP APIs are test substitutes. No live KSP save was opened.\n");
            Debug.Log("GALACTICDISK_MERGERS_PASSED: "+checks);
            if(Application.isPlaying)EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static void Parsing()
    {
        Func<string,ConfigNode> node=extra=>ConfigNode.Parse("GalacticDiskMergerDefinition\n{\nmergerBody1 = A\nmergerBody2 = B\n"+extra+"\n}").GetNode(MergerConfig.NodeName);
        var c=MergerConfig.FromConfigNode(node("atmosphereOpacityMultiplier = 0.12\ncolor = 1, 0.5, 0.2"));
        Check(c.atmosphereNightOpacityMultiplier==0.12f && c.color.a==1 && c.curves.Count==1,"RGB defaults to alpha one, night inherits day, bridge defaults exist");
        foreach(string value in new[]{"bridgeWidth = NaN","starCount = -1","distortion1 = 9","mergerBody2 = A","color = 1, 1, 1, 2","volumeSteps = 4096","enableBridge = nope"})
        {bool failed=false;try{MergerConfig.FromConfigNode(node(value));}catch(ArgumentException){failed=true;}Check(failed,"Reject invalid merger: "+value);}
        c=MergerConfig.FromConfigNode(node("enableBridge = false\nstarCount = 0"));using(var f=new MergerField(c))Check(f.Stars().Length==0 && f.emission.width==1,"Disabling bridge leaves a cheap empty field");
    }
    private static void WarpChecks()
    {
        var random=new System.Random(7291);
        foreach(float radius in new[]{0.5f,100f,1000f})foreach(float strength in new[]{0f,0.4f,1.5f})
        for(int i=0;i<150;i++)
        {
            Vector3 p=new Vector3((float)random.NextDouble()*3-1.5f,(float)random.NextDouble()-0.5f,(float)random.NextDouble()*3-1.5f)*radius;
            var w=new Vector4(0.6f,0.8f,strength,-0.18f);
            Vector3 warped=MergerGeometry.Warp(p,w,radius,0.4f),original=MergerGeometry.Warp(warped,w,radius,0.4f,true);
            Check(Vector3.Distance(p,original)<radius*0.00001f,"Volume inverse deformation matches star forward deformation");
        }
    }
    private static void TailChecks()
    {
        string text="GalacticDiskMergerDefinition\n{\nmergerBody1 = A\nmergerBody2 = B\nenableBridge = false\nstarCount = 512\nbridgeResolution = 64\nTidalTail\n{\narmBody = 1\narmIndex = 2\narmFollow = 0.625\npoint2 = 0.8, 0.05, 0.7\npoint3 = 1.2, 0, 0.8\nwidth = 0.025\nendWidth = 0.008\nthickness = 0.01\nenvelopeDensity = 0.8\nenvelopeWidth = 3\ndustMultiplier = 0\nstarFormationMultiplier = 0\n}\n}";
        var config=MergerConfig.FromConfigNode(ConfigNode.Parse(text).GetNode(MergerConfig.NodeName));
        var curve=config.curves[0];var source=new GalaxySettings{rendererVersion=2};
        Matrix4x4 matrix=Matrix4x4.TRS(Vector3.left*0.5f,Quaternion.Euler(12,25,8),Vector3.one/110);
        var warp=new Vector4(0.6f,0.8f,0.22f,0.015f);
        var resolved=curve.Resolve(source,matrix,warp,config,0);
        for(int i=0;i<=10;i++)
        {
            float u=i/10f,r=Mathf.Lerp(curve.armStartRadius,curve.armEndRadius,u)*source.galaxyRadius;
            float angle=GalaxyStructureV2.Angle(source,r,curve.armIndex);
            Vector3 expected=matrix.MultiplyPoint3x4(MergerGeometry.Warp(new Vector3(Mathf.Cos(angle)*r,0,Mathf.Sin(angle)*r),warp,source.galaxyRadius,config.distortionStart));
            Check(Vector3.Distance(expected,resolved.Point(u*curve.armFollow))<0.0003f,"Tail follows the same warped arm as the source galaxy");
        }
        float join=curve.armFollow;
        curve.armBranch=true;
        var branch=curve.Resolve(source,matrix,warp,config,0);
        float branchR=Mathf.Lerp(curve.armStartRadius,curve.armEndRadius,0.8f)*source.galaxyRadius;
        float branchAngle=GalaxyStructureV2.Angle(source,branchR,curve.armIndex,true);
        Vector3 expectedBranch=matrix.MultiplyPoint3x4(MergerGeometry.Warp(new Vector3(Mathf.Cos(branchAngle)*branchR,0,Mathf.Sin(branchAngle)*branchR),warp,source.galaxyRadius,config.distortionStart));
        Check(Vector3.Distance(branch.Point(curve.armFollow*0.8f),expectedBranch)<0.0003f,"Tidal streams can also follow real V2 arm branches");
        curve.armBranch=false;
        Vector3 incoming=resolved.Point(join)-resolved.Point(join-0.001f),outgoing=resolved.Point(join+0.001f)-resolved.Point(join);
        Check(Vector3.Dot(incoming.normalized,outgoing.normalized)>0.99f,"Tail continuation has no tangent kink at the arm exit");
        Check(Mathf.Abs(resolved.Width(0)-curve.width)<1e-7f && Mathf.Abs(resolved.Width(1)-curve.endWidth)<1e-7f,"Tidal stream tapers to its configured end width");
        using(var field=new MergerField(config,new[]{resolved}))
        {
            Check(field.DensityMass>0 && field.DustMass==0 && field.StarFormationMass==0,"Diffuse stellar streams can emit light without dust or star-forming knots");
            var stars=field.Stars();var repeated=field.Stars();
            float low=float.MaxValue,high=float.MinValue;
            for(int i=0;i<stars.Length;i++){Check(stars[i].position==repeated[i].position,"Arm-attached stream stars are seeded and repeatable");low=Mathf.Min(low,stars[i].position.y);high=Mathf.Max(high,stars[i].position.y);}
            Check(high-low>0.01f,"Envelope stars occupy 3D space");
        }
        string returning=text.Replace("point2 = 0.8, 0.05, 0.7","point2 = 0, 0, 0").Replace("point3 = 1.2, 0, 0.8","point3 = 0, 0, 0");
        var returningCurve=MergerConfig.FromConfigNode(ConfigNode.Parse(returning).GetNode(MergerConfig.NodeName)).curves[0].Resolve(source,matrix,warp,config,0);
        Check(Vector3.Distance(returningCurve.Point(0),returningCurve.Point(1))>0.01f,"An attached arm may return to the body center even when its manual controls coincide");
        source.armCount=0;bool invalid=false;try{curve.Resolve(source,matrix,warp,config,0);}catch(ArgumentException){invalid=true;}
        Check(invalid,"An arm attachment cannot silently target a missing arm");
        foreach(string change in new[]{"armBody = 3","envelopeDensity = -1","armFollow = 1","dustMultiplier = NaN","endWidth = -0.1","armBranch = nope"})
        {
            string key=change.Split('=')[0].Trim();string modified=System.Text.RegularExpressions.Regex.Replace(text,@"(?m)^"+key+@" = .*?$",change);
            if(modified==text)modified=text.Replace("armIndex = 2", "armIndex = 2\n"+change);
            bool failed=false;try{MergerConfig.FromConfigNode(ConfigNode.Parse(modified).GetNode(MergerConfig.NodeName));}catch(ArgumentException){failed=true;}
            Check(failed,"Reject invalid tidal option: "+change);
        }
    }
    private static CelestialBody Body(string name,Vector3 position)
    {var body=new GameObject(name).AddComponent<CelestialBody>();body.scaledBody=new GameObject(name+" scaled");body.scaledBody.transform.position=position;FlightGlobals.Bodies.Add(body);return body;}
    private static MergerCurve FirstAttached(System.Collections.Generic.IList<MergerCurve> curves,int body)
    {foreach(var curve in curves)if(curve.armBody==body)return curve;throw new Exception("No arm attachment for requested body");}
    private static byte[] Capture(Camera camera,string name,int width,int height)
    {
        var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32);var old=RenderTexture.active;
        var texture=new Texture2D(width,height,TextureFormat.RGB24,false);camera.targetTexture=target;
        try
        {
            if(!Application.isPlaying)
            {
                foreach(var renderer in UnityEngine.Object.FindObjectsOfType<VolumetricDiskRenderer>())RendererVersionChecks.Invoke(renderer,"PrepareCamera",camera);
                foreach(var renderer in UnityEngine.Object.FindObjectsOfType<MergerDiskRenderer>())RendererVersionChecks.Invoke(renderer,"PrepareCamera",camera);
            }
            var timer=Stopwatch.StartNew();camera.Render();RenderTexture.active=target;texture.ReadPixels(new Rect(0,0,width,height),0,0);texture.Apply();lastReadbackMs=timer.Elapsed.TotalMilliseconds;
            File.WriteAllBytes("MergerVerification/"+name,texture.EncodeToPNG());return texture.GetRawTextureData();
        }
        finally{camera.targetTexture=null;RenderTexture.active=old;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.DestroyImmediate(texture);}
    }
    private static long Light(byte[] pixels){long light=0;foreach(byte b in pixels)light+=b;return light;}
    private static void Check(bool condition,string message){checks++;if(!condition)throw new Exception("Merger check failed: "+message);}
}
#endif
