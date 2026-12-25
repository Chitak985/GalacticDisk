using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace GalacticDisk
{
    /// <summary>
    /// The in-game toolbar GUI to edit GalacticDisk objects.
    /// </summary>
    public class GalacticDiskToolbar
    {
        private bool showWindow = false;
        private Rect windowRect = new Rect(20, 20, 560, 560);

        /// <summary>
        /// <see cref="FlightGlobals.Bodies"/> index of the currently selected body.
        /// Because of how they are stored, these are in the same order as in the console.
        /// </summary>
        private int selectedBodyIndex = 0;

        private string lastFieldFingerprint;
        private ConfigEditorResult fieldValidation;
        private readonly ConfigFilePicker filePicker=new ConfigFilePicker();
        private readonly List<string> loadWarnings=new List<string>();
        private readonly List<string> editorErrors = new List<string>();
        private readonly List<string> editorWarnings = new List<string>();
        private Vector2 diagnosticsScroll;
        private string operationMessage = "";
        private DiskRenderMode renderMode = DiskRenderMode.Particles;
        private bool isRing;
        private string innerRingRadius = "0";
        private GalaxySettings volumeFields = new GalaxySettings();
        private readonly Dictionary<string, string> volumeInputs = new Dictionary<string, string>();
        private bool showVolumeOptions = false;

        /// <summary>
        /// Position for the scrollbar of the config value list.
        /// </summary>
        private Vector2 fieldsScroll = Vector2.zero;
        private Vector2 windowScroll = Vector2.zero;

        ///// Config fields stored as strings and booleans /////
        private string starCount = "50000";
        private bool silenceNoBodyError = false;
        private bool cacheToDisk = false;
        private bool useParticleSeed = false;
        private bool particleDistributionFix = true;
        private bool randomMainMenuDisk = false, showMainMenu;
        private string mainMenuScale = "1", mainMenuPosition = "0, 0, 0", mainMenuRotation = "0, 0, 0";
        private string galaxyRadius = "100";
        private string diskThickness = "2";
        private string insideOpacityMultiplier = "1";
        private string atmosphereOpacityMultiplier = "1";
        private string atmosphereNightOpacityMultiplier = "1";
        private bool enableDistantDots = true;
        private string distantDotStartPixels = "12", distantDotEndPixels = "4", distantDotSize = "3";
        private string distantDotBrightness = "1", distantFadeDistance = "0";
        private bool showDistant;
        private string minStarSize = "0.015";
        private string maxStarSize = "0.09";

        private string armCount = "4";
        private string armTightness = "4";
        private string armWidth = "0.25";
        private string interarmFraction = "0.25";
        private string armConcentration = "0.35";

        private string bulgeFraction = "0.15";
        private string bulgeScaleX = "15", bulgeScaleY = "2.25", bulgeScaleZ = "15";

        private string colorBulgeR = "1.0", colorBulgeG = "0.92", colorBulgeB = "0.65", colorBulgeA = "1.0";
        private string colorArmsR = "1.0", colorArmsG = "0.92", colorArmsB = "0.65", colorArmsA = "1.0";
        private string colorInterarmR = "0.45", colorInterarmG = "0.65", colorInterarmB = "1.0", colorInterarmA = "1.0";

        private string armHighlightColorR = "1.0", armHighlightColorG = "0.55", armHighlightColorB = "0.6", armHighlightColorA = "1.0";
        private string armHighlightChance = "0";

        private string rotationX = "0", rotationY = "0", rotationZ = "0";
        private bool alignRotationToOrbit = false;
        private bool inheritBodyRotation = false;
        private bool spinAroundDiskAxis = false;
        private string rotationPeriod = "0";
        private string diskScaleLengthFraction = "0.25";

        private string objectScale = "1";
        private string renderScale = "1";
        private bool usesTexture;
        private string texturePath = "";
        ////////////////////////////////////////////////////////

        ///// Colapsible config value sections state /////
        private bool showBasic = true;
        private bool showArms = false;
        private bool showBulge = false;
        private bool showColors = false;
        private bool showOpacity = false;
        private bool showRotation = false;
        private bool showScale = false;
        ///////////////////////////////////////////////////

        /// <summary>
        /// Called from GalacticDiskGenerator.OnGUI() every frame.
        /// This only draws the window while the toolbar button has it open.
        /// </summary>
        public void OnClick()
        {
            if (!showWindow) return;
            if(!IsUsableScene())filePicker.Close();

            float width = Mathf.Min(560f, Mathf.Max(160f, Screen.width - 30f));
            float height = Mathf.Min(560f, Mathf.Max(120f, Screen.height - 30f));
            windowRect.width = width; windowRect.height = height;
            windowRect.x = Mathf.Clamp(windowRect.x, 0f, Mathf.Max(0f, Screen.width - width));
            windowRect.y = Mathf.Clamp(windowRect.y, 0f, Mathf.Max(0f, Screen.height - height));
            bool enabled=GUI.enabled;GUI.enabled=enabled&&!filePicker.IsOpen;
            windowRect = GUILayout.Window(985123, windowRect, DrawWindow, "Galactic Disk Config", GUILayout.Width(width), GUILayout.Height(height));
            GUI.enabled=enabled;filePicker.Draw();
        }

        public bool IsVisible => showWindow;

        public void SetVisible(bool visible)
        {
            showWindow = visible;
            if(!visible)filePicker.Close();
            else try{ConfigFiles.EnsureDirectory();}catch(Exception e){Warn("could not create SavedConfigs: "+e.Message);}
        }

        private static bool IsUsableScene()
            => HighLogic.LoadedScene == GameScenes.SPACECENTER
            || HighLogic.LoadedScene == GameScenes.FLIGHT
            || HighLogic.LoadedScene == GameScenes.TRACKSTATION;

        private const float LabelWidth = 140f;

        private static string LabeledField(string label, string value, float width = LabelWidth)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(width));
            string result = GUILayout.TextField(value);
            GUILayout.EndHorizontal();
            return result;
        }

        // A clickable section header that toggles a bool â€” used to fold groups
        // of fields away so the window doesn't have to show everything at once.
        private static bool Foldout(string label, bool expanded)
        {
            string arrow = expanded ? "\u25bc " : "\u25b6 ";
            if (GUILayout.Button(arrow + label, GUILayout.Height(22f)))
                expanded = !expanded;
            return expanded;
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginVertical();
            if(GalacticDiskGenerator.IsDefinitionLoading)GUILayout.Label(GalacticDiskGenerator.LoadingStatus);
            windowScroll = GUILayout.BeginScrollView(windowScroll, false, true, GUILayout.Height(windowRect.height - 32f));

            if (!IsUsableScene())
            {
                GUILayout.Label("Galactic Disk config is only available in the Space Center, Flight, or Tracking Station scenes.");
                GUILayout.EndScrollView();
                GUILayout.EndVertical();
                GUI.DragWindow(new Rect(0f, 0f, windowRect.width, 20f));
                return;
            }

            GUILayout.Label(isRing ? "Ring Config (edit values here)" : "Galaxy Config (edit values here)", GUILayout.Height(20f));
            bool nextRing = GUILayout.Toolbar(isRing ? 1 : 0, new[] { "Galaxy", "Ring" }) == 1;
            if (nextRing != isRing) enableDistantDots = !nextRing;
            isRing = nextRing;
            renderMode = (DiskRenderMode)GUILayout.Toolbar((int)renderMode, new[] { "Particles", "Volumetric" });
            if (!isRing && renderMode == DiskRenderMode.Volumetric && GUILayout.Button("Load Milky Way preset into fields"))
            {
                RefreshEditorDiagnostics();
                if (fieldValidation.IsValid)
                {
                    GalaxyConfig preset = fieldValidation.config;
                    VolumeConfig.ApplyMilkyWayPreset(preset);
                    PopulateFieldsFromConfig(preset);
                }
                else operationMessage = "Error: fix the field errors before loading a preset.";
            }

            GUILayout.Space(10f);
            GUILayout.Label("Save writes a .cfg snapshot. Load fills these fields; Apply updates the disk.");

            fieldsScroll = GUILayout.BeginScrollView(fieldsScroll, false, true, GUILayout.Height(Mathf.Clamp(windowRect.height - 240f, 80f, 320f)));

            GUILayout.Space(10f);
            showBasic = Foldout("Basic", showBasic);
            if (showBasic)
            {
                silenceNoBodyError = GUILayout.Toggle(silenceNoBodyError, " Silently skip if the parent body is missing");
                cacheToDisk = GUILayout.Toggle(cacheToDisk, " Cache particle / V1/V2 data on disk");
                particleDistributionFix = GUILayout.Toggle(particleDistributionFix, " Fix particle distribution (Particles / V1/V2)");
                if(!isRing && renderMode==DiskRenderMode.Particles)useParticleSeed=GUILayout.Toggle(useParticleSeed," Use configured seed for particle layout");
                starCount = LabeledField(isRing ? "Particle count" : "Star count", starCount);
                if (isRing) innerRingRadius = LabeledField("Inner ring radius", innerRingRadius);
                galaxyRadius = LabeledField(isRing ? "Ring radius" : "Galaxy radius", galaxyRadius);
                diskThickness = LabeledField(isRing ? "Ring thickness" : "Disk thickness", diskThickness);
                minStarSize = LabeledField(isRing ? "Min particle size" : "Min star size", minStarSize);
                maxStarSize = LabeledField(isRing ? "Max particle size" : "Max star size", maxStarSize);
                diskScaleLengthFraction = LabeledField("Falloff fraction", diskScaleLengthFraction);
            }

            if (!isRing)
            {
                showArms = Foldout("Arms", showArms);
                if (showArms)
                {
                    armCount = LabeledField("Arm count", armCount);
                    armTightness = LabeledField("Arm tightness", armTightness);
                    armWidth = LabeledField("Arm width", armWidth);
                    interarmFraction = LabeledField("Interarm fraction", interarmFraction);
                    armConcentration = LabeledField("Arm concentration", armConcentration);
                }

                showBulge = Foldout("Bulge", showBulge);
                if (showBulge)
                {
                    bulgeFraction = LabeledField("Bulge fraction", bulgeFraction);
                    bulgeScaleX = LabeledField("Bulge scale X", bulgeScaleX);
                    bulgeScaleY = LabeledField("Bulge scale Y", bulgeScaleY);
                    bulgeScaleZ = LabeledField("Bulge scale Z", bulgeScaleZ);
                }
            }

            showColors = Foldout("Colors", showColors);
            if (showColors)
            {
                if (isRing)
                {
                    colorInterarmR = LabeledField("Ring color R", colorInterarmR);
                    colorInterarmG = LabeledField("Ring color G", colorInterarmG);
                    colorInterarmB = LabeledField("Ring color B", colorInterarmB);
                    colorInterarmA = LabeledField("Ring opacity A", colorInterarmA);
                }
                else
                {
                    colorBulgeR = LabeledField("Bulge color R", colorBulgeR);
                    colorBulgeG = LabeledField("Bulge color G", colorBulgeG);
                    colorBulgeB = LabeledField("Bulge color B", colorBulgeB);
                    colorBulgeA = LabeledField("Bulge opacity A", colorBulgeA);

                    GUILayout.Space(6f);
                    colorArmsR = LabeledField("Arms color R", colorArmsR);
                    colorArmsG = LabeledField("Arms color G", colorArmsG);
                    colorArmsB = LabeledField("Arms color B", colorArmsB);
                    colorArmsA = LabeledField("Arms opacity A", colorArmsA);

                    GUILayout.Space(6f);
                    colorInterarmR = LabeledField("Interarm color R", colorInterarmR);
                    colorInterarmG = LabeledField("Interarm color G", colorInterarmG);
                    colorInterarmB = LabeledField("Interarm color B", colorInterarmB);
                    colorInterarmA = LabeledField("Interarm opacity A", colorInterarmA);

                    GUILayout.Space(6f);
                    armHighlightColorR = LabeledField("Highlight color R", armHighlightColorR);
                    armHighlightColorG = LabeledField("Highlight color G", armHighlightColorG);
                    armHighlightColorB = LabeledField("Highlight color B", armHighlightColorB);
                    armHighlightColorA = LabeledField("Highlight opacity A", armHighlightColorA);
                    armHighlightChance = LabeledField("Highlight chance", armHighlightChance);
                }
            }

            showOpacity = Foldout("Opacity fades", showOpacity);
            if (showOpacity)
            {
                insideOpacityMultiplier = LabeledField("Inside disk", insideOpacityMultiplier);
                atmosphereOpacityMultiplier = LabeledField("Atmosphere day", atmosphereOpacityMultiplier);
                atmosphereNightOpacityMultiplier = LabeledField("Atmosphere night", atmosphereNightOpacityMultiplier);
            }
            showVolumeOptions = Foldout(isRing ? "Particles, fog and dust" : "Volume, dust, nebulae and bar", showVolumeOptions);
            if (showVolumeOptions) DrawVolumeFields();
            showDistant = Foldout("Distant galaxy dots", showDistant);
            if (showDistant)
            {
                enableDistantDots = GUILayout.Toggle(enableDistantDots, " Replace small galaxies with soft dots");
                distantDotStartPixels = LabeledField("Full detail pixels", distantDotStartPixels);
                distantDotEndPixels = LabeledField("Dot only pixels", distantDotEndPixels);
                distantDotSize = LabeledField("Min dot pixels", distantDotSize);
                distantDotBrightness = LabeledField("Dot brightness", distantDotBrightness);
                distantFadeDistance = LabeledField("Distance fade", distantFadeDistance);
                GUILayout.Label("Fade distance: rendered galaxy radii; 0 disables extra fading. Zoom controls detail.");
            }

            if (!isRing)
            {
                showMainMenu = Foldout("Main menu",showMainMenu);
                if (showMainMenu)
                {
                    randomMainMenuDisk = GUILayout.Toggle(randomMainMenuDisk," Eligible for random main-menu display");
                    mainMenuScale = LabeledField("Menu scale",mainMenuScale);
                    mainMenuPosition = LabeledField("Menu position XYZ",mainMenuPosition);
                    mainMenuRotation = LabeledField("Menu rotation XYZ",mainMenuRotation);
                    GUILayout.Label("Menu scene units; rotation uses Euler degrees. Gameplay scale and placement are separate.");
                }
            }
            showRotation = Foldout("Rotation", showRotation);
            if (showRotation)
            {
                alignRotationToOrbit = GUILayout.Toggle(alignRotationToOrbit, " Align rotation to planet's orbit plane");
                inheritBodyRotation = GUILayout.Toggle(inheritBodyRotation, " Inherit the parent body's rotation");
                if (inheritBodyRotation) GUILayout.Label("Disk rotation and spin are applied in the body's rotating frame.");

                GUI.enabled = !alignRotationToOrbit;
                rotationX = LabeledField("Rotation X", rotationX);
                GUI.enabled = true;
                rotationY = LabeledField("Rotation Y", rotationY);
                GUI.enabled = !alignRotationToOrbit;
                rotationZ = LabeledField("Rotation Z", rotationZ);
                GUI.enabled = true;
                if (alignRotationToOrbit)
                    GUILayout.Label("(X/Z ignored while aligned; Y still applies as spin)");

                GUILayout.Space(6f);
                rotationPeriod = LabeledField("Rotation period (s)", rotationPeriod);
                spinAroundDiskAxis = GUILayout.Toggle(spinAroundDiskAxis, " Spin around the disk's tilted axis");
                GUILayout.Label("(Seconds per full spin, on top of Rotation Y. 0 = no spin. Supports");
                GUILayout.Label("scientific notation, e.g. 6.3E+7 for a year.)");
            }

            showScale = Foldout("Scale", showScale);
            if (showScale)
            {
                objectScale = LabeledField("Object scale", objectScale);
                renderScale = LabeledField("Render scale", renderScale);
            }
            if (renderMode == DiskRenderMode.Particles)
            {
                usesTexture = GUILayout.Toggle(usesTexture, " Use custom particle texture");
                if (usesTexture) texturePath = LabeledField("Texture path", texturePath);
            }

            GUILayout.EndScrollView();

            GUILayout.Space(10f);

            // Body selector â€” cycles through whatever bodies are currently loaded,
            // in whatever order FlightGlobals.Bodies happens to have them in.
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("<", GUILayout.Width(30f)))
            {
                CycleBody(-1);
            }
            GUILayout.Label(GetSelectedBody()?.name ?? "(no bodies loaded)");
            if (GUILayout.Button(">", GUILayout.Width(30f)))
            {
                CycleBody(1);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(10f);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save"))
            {
                SaveToConfig();
            }
            if (GUILayout.Button("Load"))
            {
                filePicker.Open(path=>LoadConfigFile(path)?null:operationMessage);
            }
            if(GUILayout.Button("Load from internal"))LoadConfigFile(ConfigFiles.InternalPath);
            if (GUILayout.Button("Apply"))
            {
                Apply();
            }
            GUILayout.EndHorizontal();

            if (GUILayout.Button("Remove disks on selected body"))
            {
                RemoveDisks();
            }

            GUILayout.Space(10f);
            RefreshEditorDiagnostics();
            DrawEditorDiagnostics();
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUI.DragWindow(new Rect(0f, 0f, windowRect.width, 20f));
        }

        private void DrawVolumeFields()
        {
            foreach (FieldInfo field in VolumeConfig.OptionFields)
            {
                if (isRing && !RingConfig.IsVolumeOption(field.Name)) continue;
                object[] headers = field.GetCustomAttributes(typeof(HeaderAttribute), false);
                if (headers.Length > 0) { GUILayout.Space(8f); GUILayout.Label(((HeaderAttribute)headers[0]).header); }
                if (!volumeInputs.TryGetValue(field.Name, out string value)) value = VolumeConfig.Format(field.GetValue(volumeFields));
                string name = isRing ? RingConfig.OptionName(field.Name) : field.Name;
                string label = System.Text.RegularExpressions.Regex.Replace(name, "([a-z])([A-Z])", "$1 $2");
                if (field.FieldType == typeof(bool))
                {
                    bool.TryParse(value, out bool enabled);
                    value = GUILayout.Toggle(enabled, label) ? "true" : "false";
                }
                else
                    value = LabeledField(label, value, 220f);
                volumeInputs[field.Name] = value;
            }
            GUILayout.Label("Colors accept R, G, B or R, G, B, A. Missing alpha = 1.");
        }

        private CelestialBody GetSelectedBody()
        {
            List<CelestialBody> bodies = FlightGlobals.Bodies;
            if (bodies == null || bodies.Count == 0) return null;

            if (selectedBodyIndex < 0) selectedBodyIndex = 0;
            if (selectedBodyIndex >= bodies.Count) selectedBodyIndex = bodies.Count - 1;

            return bodies[selectedBodyIndex];
        }

        private void CycleBody(int direction)
        {
            List<CelestialBody> bodies = FlightGlobals.Bodies;
            if (bodies == null || bodies.Count == 0) return;

            selectedBodyIndex = (selectedBodyIndex + direction + bodies.Count) % bodies.Count;
        }

        private Dictionary<string, string> CaptureFieldValues()
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            foreach (KeyValuePair<string,Type> entry in ConfigEditor.Schema(isRing))
            {
                if (entry.Key == "color1" || entry.Key == "color2" || entry.Key == "bulgeRadius") continue;
                if (entry.Key == "planet") { values[entry.Key] = GetSelectedBody()?.name ?? ""; continue; }
                string shared = isRing ? RingConfig.SharedFieldName(entry.Key) : entry.Key;
                if (entry.Key == "renderMode") shared = "renderMode";
                if (shared != null && typeof(GalaxyConfig).GetField(shared) != null && entry.Value == typeof(Color))
                {
                    List<string> components = new List<string>();
                    foreach (string suffix in new[] { "R", "G", "B", "A" })
                        components.Add((string)GetType().GetField(shared + suffix, flags).GetValue(this));
                    values[entry.Key] = string.Join(", ", components.ToArray());
                }
                else
                {
                    FieldInfo field = shared == null ? null : GetType().GetField(shared, flags);
                    if (field != null) values[entry.Key] = VolumeConfig.Format(field.GetValue(this));
                    else
                    {
                        string option = entry.Key == "particleBrightness" ? "starBrightness" : entry.Key;
                        values[entry.Key] = volumeInputs.TryGetValue(option, out string raw) ? raw :
                            VolumeConfig.Format(typeof(GalaxySettings).GetField(option).GetValue(volumeFields));
                    }
                }
            }
            return values;
        }

        private void Warn(string message)
        {
            operationMessage="Warning: "+message;
            Debug.LogWarning("[GalacticDisk] "+message);
        }
        private bool LoadConfigFile(string path)
        {
            RefreshEditorDiagnostics();
            try
            {
                var result=ConfigFiles.Read(path);
                if(!result.IsValid){Warn("could not load '"+path+"': invalid config. "+string.Join("; ",result.errors.ToArray()));return false;}
                int index=FlightGlobals.Bodies==null?-1:FlightGlobals.Bodies.FindIndex(body=>body!=null&&body.name==result.config.planet);
                if(index<0){Warn("could not load '"+path+"': parent body is not available: "+result.config.planet);return false;}
                PopulateFieldsFromConfig(result.config);selectedBodyIndex=index;
                loadWarnings.Clear();loadWarnings.AddRange(result.warnings);RefreshEditorDiagnostics();
                operationMessage="Loaded "+path+". Apply to update the disk.";return true;
            }
            catch(Exception e){Warn("could not load '"+path+"': "+e.Message);return false;}
        }
        private bool SaveToConfig()
        {
            RefreshEditorDiagnostics();
            if(!fieldValidation.IsValid){Warn("could not save: the fields contain invalid values. "+string.Join("; ",fieldValidation.errors.ToArray()));return false;}
            try
            {
                string path=ConfigFiles.Save(GenerateConfigText(fieldValidation.config,GetSelectedBody()?.name??""),DateTime.Now);
                operationMessage="Saved "+path;return true;
            }
            catch(Exception e){Warn("could not save config: "+e.Message);return false;}
        }
        private void RefreshEditorDiagnostics()
        {
            Dictionary<string,string> inputs=CaptureFieldValues();
            var fingerprint=new StringBuilder(isRing?"Ring\n":"Galaxy\n");
            foreach(var entry in inputs)fingerprint.Append(entry.Key).Append('=').Append(entry.Value).Append('\n');
            if(!isRing&&physicalFields!=null)fingerprint.Append(physicalFields.Export());
            string current=fingerprint.ToString();
            if(lastFieldFingerprint==current&&fieldValidation!=null)return;
            if(lastFieldFingerprint!=null)operationMessage="";
            fieldValidation=ConfigEditor.ReadValues(isRing,inputs,true,physical:isRing?null:physicalFields);lastFieldFingerprint=current;
            editorErrors.Clear();editorWarnings.Clear();editorErrors.AddRange(fieldValidation.errors);editorWarnings.AddRange(loadWarnings);
            foreach(string warning in fieldValidation.warnings)if(!editorWarnings.Contains(warning))editorWarnings.Add(warning);
        }

        private void DrawEditorDiagnostics()
        {
            int count = editorErrors.Count + editorWarnings.Count + (operationMessage.Length > 0 ? 1 : 0);
            diagnosticsScroll = GUILayout.BeginScrollView(diagnosticsScroll, GUILayout.Height(Mathf.Clamp(count * 24f, 24f, 90f)));
            Color previous = GUI.contentColor;
            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                wordWrap = true
            };
            if (operationMessage.Length > 0)
            {
                GUI.contentColor = (operationMessage.StartsWith("Error:")||operationMessage.StartsWith("Warning:")) ? new Color(1f, 0.45f, 0.4f) : previous;
                GUILayout.Label(operationMessage, style);
            }
            GUI.contentColor = new Color(1f, 0.45f, 0.4f);
            foreach (string error in editorErrors)
                GUILayout.Label("Error: " + error, style);
            GUI.contentColor = new Color(1f, 0.8f, 0.35f);
            foreach (string warning in editorWarnings)
                GUILayout.Label("Warning: " + warning, style);
            GUI.contentColor = previous;
            if (count == 0)
                GUILayout.Label("Fields are valid.", style);
            GUILayout.EndScrollView();
        }

        private string GenerateConfigText(GalaxyConfig cfg, string planetName)
        {
            if (cfg.isRing) return RingConfig.Export(cfg, planetName);
            CultureInfo ci = CultureInfo.InvariantCulture;

            return
                "GalacticDiskDefinition\n" +
                "{\n" +
                $"    planet = {planetName}\n" +
                $"    silenceNoBodyError = {VolumeConfig.Format(cfg.silenceNoBodyError)}\n" +
                $"    cacheToDisk = {VolumeConfig.Format(cfg.cacheToDisk)}\n" +
                $"    useParticleSeed = {VolumeConfig.Format(cfg.useParticleSeed)}\n" +
                $"    particleDistributionFix = {VolumeConfig.Format(cfg.particleDistributionFix)}\n" +
                $"    randomMainMenuDisk = {VolumeConfig.Format(cfg.randomMainMenuDisk)}\n" +
                $"    mainMenuScale = {VolumeConfig.Format(cfg.mainMenuScale)}\n" +
                $"    mainMenuPosition = {VolumeConfig.Format(cfg.mainMenuPosition)}\n" +
                $"    mainMenuRotation = {VolumeConfig.Format(cfg.mainMenuRotation)}\n" +
                $"    renderMode = {cfg.renderMode}\n" +
                $"    starCount = {cfg.starCount.ToString(ci)}\n" +
                $"    galaxyRadius = {cfg.galaxyRadius.ToString("R", ci)}\n" +
                $"    diskThickness = {cfg.diskThickness.ToString("R", ci)}\n" +
                $"    insideOpacityMultiplier = {cfg.insideOpacityMultiplier.ToString("R", ci)}\n" +
                $"    atmosphereOpacityMultiplier = {cfg.atmosphereOpacityMultiplier.ToString("R", ci)}\n" +
                $"    atmosphereNightOpacityMultiplier = {cfg.atmosphereNightOpacityMultiplier.ToString("R", ci)}\n" +
                $"    minStarSize = {cfg.minStarSize.ToString("R", ci)}\n" +
                $"    maxStarSize = {cfg.maxStarSize.ToString("R", ci)}\n" +
                $"    armCount = {cfg.armCount.ToString(ci)}\n" +
                $"    armTightness = {cfg.armTightness.ToString("R", ci)}\n" +
                $"    armWidth = {cfg.armWidth.ToString("R", ci)}\n" +
                $"    interarmFraction = {cfg.interarmFraction.ToString("R", ci)}\n" +
                $"    armConcentration = {cfg.armConcentration.ToString("R", ci)}\n" +
                $"    bulgeFraction = {cfg.bulgeFraction.ToString("R", ci)}\n" +
                $"    bulgeScaleX = {cfg.bulgeScaleX.ToString("R", ci)}\n" +
                $"    bulgeScaleY = {cfg.bulgeScaleY.ToString("R", ci)}\n" +
                $"    bulgeScaleZ = {cfg.bulgeScaleZ.ToString("R", ci)}\n" +
                $"    colorBulge = {cfg.colorBulge.r.ToString("R", ci)}, {cfg.colorBulge.g.ToString("R", ci)}, {cfg.colorBulge.b.ToString("R", ci)}, {cfg.colorBulge.a.ToString("R", ci)}\n" +
                $"    colorArms = {cfg.colorArms.r.ToString("R", ci)}, {cfg.colorArms.g.ToString("R", ci)}, {cfg.colorArms.b.ToString("R", ci)}, {cfg.colorArms.a.ToString("R", ci)}\n" +
                $"    colorInterarm = {cfg.colorInterarm.r.ToString("R", ci)}, {cfg.colorInterarm.g.ToString("R", ci)}, {cfg.colorInterarm.b.ToString("R", ci)}, {cfg.colorInterarm.a.ToString("R", ci)}\n" +
                $"    armHighlightColor = {cfg.armHighlightColor.r.ToString("R", ci)}, {cfg.armHighlightColor.g.ToString("R", ci)}, {cfg.armHighlightColor.b.ToString("R", ci)}, {cfg.armHighlightColor.a.ToString("R", ci)}\n" +
                $"    armHighlightChance = {cfg.armHighlightChance.ToString("R", ci)}\n" +
                $"    rotationX = {cfg.rotationX.ToString("R", ci)}\n" +
                $"    rotationY = {cfg.rotationY.ToString("R", ci)}\n" +
                $"    rotationZ = {cfg.rotationZ.ToString("R", ci)}\n" +
                $"    alignRotationToOrbit = {cfg.alignRotationToOrbit}\n" +
                $"    inheritBodyRotation = {VolumeConfig.Format(cfg.inheritBodyRotation)}\n" +
                $"    rotationPeriod = {cfg.rotationPeriod.ToString("R", ci)}\n" +
                $"    spinAroundDiskAxis = {VolumeConfig.Format(cfg.spinAroundDiskAxis)}\n" +
                $"    diskScaleLengthFraction = {cfg.diskScaleLengthFraction.ToString("R", ci)}\n" +
                $"    objectScale = {cfg.objectScale.ToString("R", ci)}\n" +
                $"    renderScale = {cfg.renderScale.ToString("R", ci)}\n" +
                $"    usesTexture = {VolumeConfig.Format(cfg.usesTexture)}\n" +
                $"    texturePath = {cfg.texturePath}\n" +
                DistantGalaxy.Export(cfg) + VolumeConfig.Export(cfg, true) +
                (cfg.physical == null ? "" : cfg.physical.Export()) +
                "}";
        }

        // Fills every editable field from an existing config â€” the reverse of
        // BuildConfigFromFields â€” so "Load" can pull a disk's current values in
        // instead of the user re-typing everything from scratch.
        private PhysicalGalaxyConfig physicalFields;
        private void PopulateFieldsFromConfig(GalaxyConfig cfg)
        {
            physicalFields = cfg.physical?.Snapshot();
            operationMessage = "";
            lastFieldFingerprint = null;
            isRing = cfg.isRing;
            silenceNoBodyError = cfg.silenceNoBodyError;
            cacheToDisk = cfg.cacheToDisk;
            useParticleSeed = cfg.useParticleSeed;
            particleDistributionFix = cfg.particleDistributionFix;
            randomMainMenuDisk = cfg.randomMainMenuDisk;
            mainMenuScale = VolumeConfig.Format(cfg.mainMenuScale);
            mainMenuPosition = VolumeConfig.Format(cfg.mainMenuPosition);
            mainMenuRotation = VolumeConfig.Format(cfg.mainMenuRotation);
            innerRingRadius = cfg.innerRingRadius.ToString("R", CultureInfo.InvariantCulture);
            renderMode = cfg.renderMode;
            volumeFields = cfg.volume;
            volumeInputs.Clear();
            foreach (FieldInfo field in VolumeConfig.OptionFields)
                volumeInputs[field.Name] = VolumeConfig.Format(field.GetValue(volumeFields));
            CultureInfo ci = CultureInfo.InvariantCulture;

            starCount = cfg.starCount.ToString(ci);
            galaxyRadius = cfg.galaxyRadius.ToString("R", ci);
            diskThickness = cfg.diskThickness.ToString("R", ci);
            insideOpacityMultiplier = cfg.insideOpacityMultiplier.ToString("R", ci);
            atmosphereOpacityMultiplier = cfg.atmosphereOpacityMultiplier.ToString("R", ci);
            atmosphereNightOpacityMultiplier = cfg.atmosphereNightOpacityMultiplier.ToString("R", ci);
            enableDistantDots = cfg.enableDistantDots;
            distantDotStartPixels = cfg.distantDotStartPixels.ToString("R", ci);
            distantDotEndPixels = cfg.distantDotEndPixels.ToString("R", ci);
            distantDotSize = cfg.distantDotSize.ToString("R", ci);
            distantDotBrightness = cfg.distantDotBrightness.ToString("R", ci);
            distantFadeDistance = cfg.distantFadeDistance.ToString("R", ci);
            minStarSize = cfg.minStarSize.ToString("R", ci);
            maxStarSize = cfg.maxStarSize.ToString("R", ci);

            armCount = cfg.armCount.ToString(ci);
            armTightness = cfg.armTightness.ToString("R", ci);
            armWidth = cfg.armWidth.ToString("R", ci);
            interarmFraction = cfg.interarmFraction.ToString("R", ci);
            armConcentration = cfg.armConcentration.ToString("R", ci);

            bulgeFraction = cfg.bulgeFraction.ToString("R", ci);
            bulgeScaleX = cfg.bulgeScaleX.ToString("R", ci);
            bulgeScaleY = cfg.bulgeScaleY.ToString("R", ci);
            bulgeScaleZ = cfg.bulgeScaleZ.ToString("R", ci);

            colorBulgeR = cfg.colorBulge.r.ToString("R", ci);
            colorBulgeG = cfg.colorBulge.g.ToString("R", ci);
            colorBulgeB = cfg.colorBulge.b.ToString("R", ci);
            colorBulgeA = cfg.colorBulge.a.ToString("R", ci);

            colorArmsR = cfg.colorArms.r.ToString("R", ci);
            colorArmsG = cfg.colorArms.g.ToString("R", ci);
            colorArmsB = cfg.colorArms.b.ToString("R", ci);
            colorArmsA = cfg.colorArms.a.ToString("R", ci);

            colorInterarmR = cfg.colorInterarm.r.ToString("R", ci);
            colorInterarmG = cfg.colorInterarm.g.ToString("R", ci);
            colorInterarmB = cfg.colorInterarm.b.ToString("R", ci);
            colorInterarmA = cfg.colorInterarm.a.ToString("R", ci);

            armHighlightColorR = cfg.armHighlightColor.r.ToString("R", ci);
            armHighlightColorG = cfg.armHighlightColor.g.ToString("R", ci);
            armHighlightColorB = cfg.armHighlightColor.b.ToString("R", ci);
            armHighlightColorA = cfg.armHighlightColor.a.ToString("R", ci);
            armHighlightChance = cfg.armHighlightChance.ToString("R", ci);

            rotationX = cfg.rotationX.ToString("R", ci);
            rotationY = cfg.rotationY.ToString("R", ci);
            rotationZ = cfg.rotationZ.ToString("R", ci);
            alignRotationToOrbit = cfg.alignRotationToOrbit;
            inheritBodyRotation = cfg.inheritBodyRotation;
            spinAroundDiskAxis = cfg.spinAroundDiskAxis;
            rotationPeriod = cfg.rotationPeriod.ToString("R", ci);
            diskScaleLengthFraction = cfg.diskScaleLengthFraction.ToString("R", ci);

            objectScale = cfg.objectScale.ToString("R", ci);
            renderScale = cfg.renderScale.ToString("R", ci);
            usesTexture = cfg.usesTexture;
            texturePath = cfg.texturePath;
        }

        // Replaces the selected body's disk in place with the current field
        // values â€” creates one if it doesn't have one yet. No more temporary
        // preview objects; this is the real disk, updated live.
        private void Apply()
        {
            if(GalacticDiskGenerator.IsDefinitionLoading){operationMessage=GalacticDiskGenerator.LoadingStatus;return;}
            CelestialBody body = GetSelectedBody();
            if (body == null) return;

            RefreshEditorDiagnostics();
            if (!fieldValidation.IsValid)
            {
                operationMessage = "Error: fix the field errors before applying.";
                return;
            }
            GalaxyConfig cfg = fieldValidation.config;
            try
            {
                GalacticDiskGenerator.ApplyDisk(body, cfg);
                operationMessage = "Applied the fields to the selected disk.";
            }
            catch (Exception ex)
            {
                operationMessage = "Error: could not apply disk: " + ex.Message;
                Debug.LogError("[GalacticDisk] " + ex);
            }
        }

        private void RemoveDisks()
        {
            if(GalacticDiskGenerator.IsDefinitionLoading){operationMessage=GalacticDiskGenerator.LoadingStatus;return;}
            CelestialBody body = GetSelectedBody();
            if (body == null) return;

            GalacticDiskGenerator.RemoveDisk(body.name);
        }
    }
}
