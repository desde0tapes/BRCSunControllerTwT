using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using Reptile;
using System.Reflection;
using System;

namespace BRCSunControllerTwT
{
    [BepInPlugin("com.desdezerotapes.brcsuncontrollerTwT", "BRC Sun Controller TwT", "1.0.0")]
    public class Plugin : BaseUnityPlugin
    {
        public static Plugin Instance;

        // Ambient manager reflection
        private MethodInfo _applyAmbientChangeMethod;
        private FieldInfo _curAmbientTriggerField;
        private FieldInfo _curLightField;
        private FieldInfo _curShadowField;

        // Sun controls configs
        public ConfigEntry<bool> SunControlEnabled;
        public ConfigEntry<bool> SunForceGlobalAmbient;
        public ConfigEntry<Color> SunLightColor;
        public ConfigEntry<float> SunIntensity;
        public ConfigEntry<float> SunRotX, SunRotY, SunRotZ;
        public ConfigEntry<Color> SunAmbientLight;
        public ConfigEntry<Color> SunAmbientShadow;
        public ConfigEntry<Color> SunLensFlareColor;

        // State tracking
        private Color _lastSunAmbLight, _lastSunAmbShadow;
        private bool _lastSunControlState = false;
        private bool _lastSunForceState = false;

        private void Awake()
        {
            Instance = this;

            string sectionName = "1. Global Sun Overrider";

            // Sun controls
            SunControlEnabled = Config.Bind(sectionName, "Enable Global Sun Control", false, "Override the map's default sun and ambient lighting.");
            SunForceGlobalAmbient = Config.Bind(sectionName, "Force Global Ambient Override", false, "If True, completely ignores map ambient triggers and forces your global values everywhere. If False, only acts as baseline when outside triggers.");
            SunLightColor = Config.Bind(sectionName, "Sun Light Color", Color.white, "Main directional light color.");
            SunIntensity = Config.Bind(sectionName, "Sun Intensity", 1f, "Brightness of the directional light.");
            SunRotX = Config.Bind(sectionName, "Sun Rotation X", 50f, "Pitch of the sun (Up/Down angle).");
            SunRotY = Config.Bind(sectionName, "Sun Rotation Y", -30f, "Yaw of the sun (East/West direction).");
            SunRotZ = Config.Bind(sectionName, "Sun Rotation Z", 0f, "Roll of the sun.");
            SunAmbientLight = Config.Bind(sectionName, "Ambient Env Light", new Color(0.6f, 0.6f, 0.6f), "Global ambient light color.");
            SunAmbientShadow = Config.Bind(sectionName, "Ambient Env Shadow", new Color(0.2f, 0.2f, 0.25f), "Global ambient shadow color.");
            SunLensFlareColor = Config.Bind(sectionName, "Lens Flare Color", Color.blue, "Color of the screen-space lens flare.");

            // Reflection bindings
            var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            _applyAmbientChangeMethod = typeof(AmbientManager).GetMethod("ApplyAmbientChange", flags);
            _curAmbientTriggerField = typeof(AmbientManager).GetField("curAmbientTrigger", flags);
            _curLightField = typeof(AmbientManager).GetField("curLight", flags);
            _curShadowField = typeof(AmbientManager).GetField("curShadow", flags);

            Logger.LogInfo("BRC Sun Controller TwT 1.0.0 Initialized successfully.");
        }

        private void LateUpdate()
        {
            if (SunControlEnabled.Value)
            {
                UpdateSunLogic();
            }
        }

        private void UpdateSunLogic()
        {
            Light mainSun = RenderSettings.sun;
            if (mainSun != null)
            {
                // Override sun rotation, intensity, and light color
                mainSun.color = SunLightColor.Value;
                mainSun.intensity = SunIntensity.Value;
                mainSun.transform.rotation = Quaternion.Euler(SunRotX.Value, SunRotY.Value, SunRotZ.Value);

                LensFlare flare = mainSun.GetComponent<LensFlare>();
                if (flare != null)
                {
                    flare.color = SunLensFlareColor.Value;
                }

                AmbientManager ambientManager = mainSun.GetComponent<AmbientManager>();
                if (ambientManager != null)
                {
                    // Keep baseline ambient updated for transition fallbacks
                    ambientManager.AmbientEnvLight = SunAmbientLight.Value;
                    ambientManager.AmbientEnvShadow = SunAmbientShadow.Value;

                    bool sunAmbChanged =
                        _lastSunAmbLight != SunAmbientLight.Value ||
                        _lastSunAmbShadow != SunAmbientShadow.Value ||
                        _lastSunControlState != SunControlEnabled.Value ||
                        _lastSunForceState != SunForceGlobalAmbient.Value;

                    if (SunForceGlobalAmbient.Value)
                    {
                        // Write directly to shaders to bypass triggers and transitions
                        Shader.SetGlobalColor("LightColor", SunAmbientLight.Value);
                        Shader.SetGlobalColor("ShadowColor", SunAmbientShadow.Value);

                        // Sync tracker fields to prevent snapback when force is disabled
                        if (sunAmbChanged)
                        {
                            try
                            {
                                _curLightField?.SetValue(ambientManager, SunAmbientLight.Value);
                                _curShadowField?.SetValue(ambientManager, SunAmbientShadow.Value);
                            }
                            catch { }
                        }
                    }
                    else if (sunAmbChanged)
                    {
                        // Apply live change based on whether we are in a trigger or global space
                        try
                        {
                            AmbientTrigger curTrigger = _curAmbientTriggerField?.GetValue(ambientManager) as AmbientTrigger;

                            if (curTrigger == null)
                            {
                                // Apply immediately in global area
                                _applyAmbientChangeMethod?.Invoke(ambientManager, new object[] { SunAmbientLight.Value, SunAmbientShadow.Value });
                            }
                            else
                            {
                                // Restore trigger colors when disabling force inside a trigger
                                _applyAmbientChangeMethod?.Invoke(ambientManager, new object[] { curTrigger.AmbientEnvLight, curTrigger.AmbientEnvShadow });
                            }
                        }
                        catch (Exception ex)
                        {
                            Logger.LogWarning($"[BRCSunControllerTwT] Ambient override invocation failed: {ex.Message}");
                        }
                    }

                    if (sunAmbChanged)
                    {
                        _lastSunAmbLight = SunAmbientLight.Value;
                        _lastSunAmbShadow = SunAmbientShadow.Value;
                        _lastSunControlState = SunControlEnabled.Value;
                        _lastSunForceState = SunForceGlobalAmbient.Value;
                    }
                }
            }
        }
    }
}