using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

internal sealed class WorkshopTitleSnow : MonoBehaviour
{
    private const int FlakeCount = 220;
    private readonly Flake[] flakes = new Flake[FlakeCount];
    private readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[FlakeCount];
    private Camera view;
    private ParticleSystem snow;
    private Material material;

    private struct Flake
    {
        public float x, y, depth, size, speed, phase, opacity;
    }

    public void Begin(Camera camera)
    {
        view = camera;
        var shader = Resources.Load<Shader>("TitleSnowParticle");
        if (shader == null)
        {
            Debug.LogError("Missing title snowfall shader.", this);
            return;
        }

        var emitter = new GameObject("Title Snow Particles");
        emitter.transform.SetParent(transform, false);
        snow = emitter.AddComponent<ParticleSystem>();
        snow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = snow.main;
        main.maxParticles = FlakeCount;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.useUnscaledTime = true;
        main.playOnAwake = false;
        main.loop = true;
        var emission = snow.emission;
        emission.enabled = false;
        var renderer = emitter.GetComponent<ParticleSystemRenderer>();
        material = new Material(shader) { name = "Title Snow Particles" };
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.minParticleSize = 0;
        renderer.maxParticleSize = .04f;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
        });

        var random = new System.Random(436);
        float Sample(float lo, float hi) => Mathf.Lerp(lo, hi, (float)random.NextDouble());
        for (int i = 0; i < flakes.Length; i++)
        {
            float near = Sample(0, 1);
            flakes[i] = new Flake
            {
                x = Sample(0, 1), y = Sample(0, 1), phase = Sample(0, 2 * Mathf.PI),
                depth = Mathf.Lerp(18f, 1.65f, near),
                size = Mathf.Lerp(.0030f, .014f, near * near * near),
                opacity = Mathf.Lerp(.55f, .96f, near),
                speed = Mathf.Lerp(.046f, .20f, near * near)
            };
        }
        snow.Play();
        LateUpdate();
    }

    private void LateUpdate()
    {
        if (snow == null)
            return;

        float time = Time.unscaledTime;
        float zoom = 2f * Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f);
        for (int i = 0; i < flakes.Length; i++)
        {
            var flake = flakes[i];
            float x = Mathf.Repeat(flake.x + time * flake.speed * .36f
                + .017f * Mathf.Sin(time * .83f + flake.phase), 1.08f) - .04f;
            float y = Mathf.Repeat(flake.y - time * flake.speed, 1.08f) - .04f;
            particles[i].position = view.ViewportToWorldPoint(new Vector3(x, y, flake.depth));
            particles[i].startSize = flake.size * (view.orthographic ? 2 * view.orthographicSize : zoom * flake.depth);
            particles[i].startColor = new Color(.87f, .94f, 1f, flake.opacity);
            particles[i].startLifetime = 5;
            particles[i].remainingLifetime = 5;
            particles[i].randomSeed = (uint)i + 1;
        }
        snow.SetParticles(particles, particles.Length);
    }

    public void Stop()
    {
        if (snow == null)
            return;
        snow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        snow.gameObject.SetActive(false);
        enabled = false;
    }

    private void OnDestroy()
    {
        if (material != null)
            Destroy(material);
    }
}

internal sealed class WorkshopTitleGradient : Graphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var box = rectTransform.rect;
        float[] stops = { 0, .285f, .55f, .78f, 1 };
        float[] opacity = { .54f, .37f, .17f, .03f, 0 };
        for (int i = 0; i < stops.Length; i++)
        {
            float x = Mathf.Lerp(box.xMin, box.xMax, stops[i]);
            var shade = new Color(.035f, .068f, .12f, opacity[i]);
            mesh.AddVert(new Vector2(x, box.yMin), shade, Vector2.zero);
            mesh.AddVert(new Vector2(x, box.yMax), shade, Vector2.zero);
            if (i > 0)
            {
                int previous = (i - 1) * 2;
                mesh.AddTriangle(previous, previous + 1, previous + 3);
                mesh.AddTriangle(previous, previous + 3, previous + 2);
            }
        }
    }
}
