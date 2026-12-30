using System.Collections.Generic;
using UnityEngine;

// G.'s lift. In the yard: a timber tower over the shaft with a snowy roof, a big rope wheel, a winch and the iron cage.
// Underground it's only the cage, the same one.
// The model is Resources/Props/GrinchLift.fbx (ArtSource/GrinchLift.blend: Tower, Wheel, Cage, Rope).
internal sealed class GrinchLift : MonoBehaviour
{
    private Transform wheel;
    private float spin;

    // yaw: the way the doorway faces. paint: gives the imported materials the look of the place it stands in.
    public static GrinchLift Create(Transform parent, string name, Vector3 floor, float yaw, bool cageOnly, System.Func<Material, Material> paint)
    {
        var lift = new GameObject(name).AddComponent<GrinchLift>();
        var t = lift.transform;
        t.SetParent(parent, false);
        t.SetPositionAndRotation(floor, Quaternion.Euler(0, yaw, 0));
        var prefab = Resources.Load<GameObject>("Props/GrinchLift");
        if (prefab == null) return lift;
        // (the imported model keeps the turn on its own root)
        var body = Instantiate(prefab, t).transform;
        lift.wheel = body.Find("Wheel");
        if (cageOnly)
        {
            foreach (var n in new[] { "Tower", "Wheel", "Rope" }) body.Find(n).gameObject.SetActive(false);
            // down there its own lamp has to light it
            var lamp = new GameObject("Cage lamp").AddComponent<Light>();
            lamp.transform.SetParent(t, false);
            lamp.transform.localPosition = new Vector3(0, 2.05f, .1f);
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, .76f, .45f);
            lamp.range = 5f;
            lamp.intensity = 2f;
        }
        var painted = new Dictionary<Material, Material>();
        foreach (var r in body.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (!painted.TryGetValue(mats[i], out var m)) painted[mats[i]] = m = paint(mats[i]);
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
        return lift;
    }

    // The wheel is still running from the ride, and slows to a stop.
    public void RunOut() => spin = 200f;

    private void Update()
    {
        if (spin <= 0 || wheel == null) return;
        wheel.Rotate(transform.right, spin * Time.deltaTime, Space.World);
        spin = Mathf.Max(0, spin - 22f * Time.deltaTime);
    }
}
