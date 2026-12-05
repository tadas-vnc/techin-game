using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

internal sealed class WorkshopTitleNight : MonoBehaviour
{
    private static readonly int Glow = Shader.PropertyToID("_Glow");
    private readonly List<Light> daytimeLights = new();
    private readonly List<Fixture> fixtures = new();
    private MaterialPropertyBlock glow;
    private Scene scene;
    private Material daySky;
    private Material nightSky;
    private Material lampMaterial;
    private AmbientMode dayAmbientMode;
    private Color dayAmbientSky;
    private Color dayAmbientEquator;
    private Color dayAmbientGround;
    private float dayReflection;
    private Color dayFog;
    private GameObject nightLights;
    private bool active;

    private sealed class Fixture
    {
        public Renderer glass;
        public Material[] original;
        public MaterialPropertyBlock originalOverrides;
        public Light illumination;
        public float strength;
        public float phase;
        public Color tint;
    }

    public void Begin(Camera camera)
    {
        glow = new MaterialPropertyBlock();
        scene = camera.gameObject.scene;
        daySky = RenderSettings.skybox;
        dayAmbientMode = RenderSettings.ambientMode;
        dayAmbientSky = RenderSettings.ambientSkyColor;
        dayAmbientEquator = RenderSettings.ambientEquatorColor;
        dayAmbientGround = RenderSettings.ambientGroundColor;
        dayReflection = RenderSettings.reflectionIntensity;
        dayFog = RenderSettings.fogColor;
        // Distant forest and mountains fade into the night horizon, not the dawn haze.
        RenderSettings.fogColor = new Color(.075f, .105f, .19f);

        if (daySky != null)
        {
            nightSky = new Material(daySky) { name = "North Pole Night" };
            nightSky.SetColor("_Horizon", new Color(.067f, .105f, .19f));
            nightSky.SetColor("_MidSky", new Color(.027f, .046f, .108f));
            nightSky.SetColor("_Zenith", new Color(.010f, .017f, .051f));
            nightSky.SetColor("_Dawn", new Color(.10f, .16f, .27f));
            nightSky.SetColor("_Aurora", new Color(.09f, .32f, .28f));
            nightSky.SetFloat("_AuroraStrength", .37f);
            nightSky.SetFloat("_StarStrength", .76f);
            RenderSettings.skybox = nightSky;
        }

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.16f, .22f, .36f);
        RenderSettings.ambientEquatorColor = new Color(.092f, .118f, .19f);
        RenderSettings.ambientGroundColor = new Color(.061f, .074f, .122f);
        RenderSettings.reflectionIntensity = .24f;

        var roots = scene.GetRootGameObjects();
        foreach (var root in roots)
        foreach (var daytime in root.GetComponentsInChildren<Light>())
        {
            if (!daytime.enabled)
                continue;
            daytimeLights.Add(daytime);
            daytime.enabled = false;
        }

        nightLights = new GameObject("Title Night Lights");
        nightLights.transform.SetParent(transform, false);
        var fill = AddLight("Cool sky fill", LightType.Directional, new Color(.53f, .66f, 1f));
        fill.transform.rotation = Quaternion.Euler(55f, -35f, 0);
        fill.intensity = .37f;

        var glassShader = Resources.Load<Shader>("TitleLampGlow");
        if (glassShader != null)
            lampMaterial = new Material(glassShader) { name = "Title amber glass" };
        foreach (var root in roots)
        foreach (var glass in root.GetComponentsInChildren<MeshRenderer>())
        {
            bool window = glass.name.StartsWith("Firelit glass", StringComparison.OrdinalIgnoreCase);
            bool lantern = glass.name.StartsWith("Lantern panes", StringComparison.OrdinalIgnoreCase);
            if (window || lantern)
                AddFixture(glass, window);
        }

        active = true;
        Update();
    }

    private Light AddLight(string name, LightType type, Color color)
    {
        var lamp = new GameObject(name, typeof(Light));
        lamp.transform.SetParent(nightLights.transform, false);
        var light = lamp.GetComponent<Light>();
        light.type = type;
        light.color = color;
        light.shadows = LightShadows.None;
        return light;
    }

    private void AddFixture(Renderer glass, bool window)
    {
        var tint = window ? new Color(1f, .62f, .27f) : new Color(1f, .73f, .39f);
        var light = AddLight(glass.name + " flicker", LightType.Point, tint);
        // The dispatch front faces +Z in Unity. Place light outside the glazing.
        light.transform.position = glass.bounds.center + (window ? new Vector3(0, -.37f, .65f) : Vector3.down * .28f);
        light.range = window ? 5.6f : 4.3f;
        var savedOverrides = new MaterialPropertyBlock();
        glass.GetPropertyBlock(savedOverrides);
        var original = glass.sharedMaterials;
        if (lampMaterial != null)
        {
            var materials = new Material[original.Length];
            Array.Fill(materials, lampMaterial);
            glass.sharedMaterials = materials;
        }

        fixtures.Add(new Fixture
        {
            glass = glass, original = original, originalOverrides = savedOverrides, illumination = light,
            strength = window ? 3.8f : 2.6f, phase = 3.4f + fixtures.Count * 7.35f, tint = tint
        });
    }

    private void Update()
    {
        float time = Time.unscaledTime;
        foreach (var fixture in fixtures)
        {
            float flutter = Mathf.PerlinNoise(fixture.phase, time * 3.2f);
            float slowPulse = Mathf.PerlinNoise(fixture.phase + 48, time * .71f);
            float level = .61f + .47f * flutter + .18f * slowPulse;
            fixture.illumination.intensity = fixture.strength * level;
            if (lampMaterial != null)
            {
                glow.SetColor(Glow, fixture.tint * level);
                fixture.glass.SetPropertyBlock(glow);
            }
        }
    }

    public void End()
    {
        if (!active)
            return;
        active = false;
        enabled = false;

        if (nightLights != null)
            nightLights.SetActive(false);
        foreach (var fixture in fixtures)
        {
            if (fixture.glass == null)
                continue;
            fixture.glass.sharedMaterials = fixture.original;
            fixture.glass.SetPropertyBlock(fixture.originalOverrides);
        }
        foreach (var light in daytimeLights)
            if (light != null)
                light.enabled = true;

        if (SceneManager.GetActiveScene() == scene)
        {
            RenderSettings.skybox = daySky;
            RenderSettings.ambientMode = dayAmbientMode;
            RenderSettings.ambientSkyColor = dayAmbientSky;
            RenderSettings.ambientEquatorColor = dayAmbientEquator;
            RenderSettings.ambientGroundColor = dayAmbientGround;
            RenderSettings.reflectionIntensity = dayReflection;
            RenderSettings.fogColor = dayFog;
        }
    }

    private void OnDestroy()
    {
        End();
        if (nightSky != null)
            Destroy(nightSky);
        if (lampMaterial != null)
            Destroy(lampMaterial);
    }
}
