using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Old Flake: the snowman G. rolled up fifty winters ago to guard the back door of Batwing Burrow.
// He stands in the far mouth and won't budge until you answer one of his Christmas riddles:
// right, and he hops off out of the way; wrong, and he bowls you back to the torch.
// He talks in text boxes that type out letter by letter, with a little frosty beep per letter.
// The model is Resources/Props/Snowman.fbx (ArtSource/Snowman.blend: Body, Head, Scarf, Arm L, Arm R).
internal sealed class SnowmanGuard : MonoBehaviour
{
    public const string Name = "OLD FLAKE";
    private static readonly Color Cream = new(0.985f, 0.951f, 0.87f);
    private static readonly Color Gold = new(0.93f, 0.77f, 0.47f);
    private static readonly Color Ice = new(.72f, .86f, 1f);
    private const float LettersPerSecond = 42f;

    private sealed class Riddle
    {
        public string question, right;
        public string[] wrong;
        public Riddle(string q, string r, params string[] w) { question = q; right = r; wrong = w; }
    }

    private static readonly Riddle[] Riddles =
    {
        new("Eight of them pull the sleigh, but on a foggy night one with a glowing red nose leads the way. Who is it?",
            "Rudolph", "Dasher", "Blitzen"),
        new("I'm hung by the fireplace with care, empty all year, but stuffed full on Christmas morning. What am I?",
            "A stocking", "A mitten", "A chimney"),
        new("I wear lights but need no switch, and a star on my head but I'm no king. Every December I stand in the corner. What am I?",
            "A Christmas tree", "A lamp post", "A lighthouse"),
        new("Hang me over a doorway, white berries and all, and whoever meets under me owes a kiss. What am I?",
            "Mistletoe", "Holly", "Ivy"),
        new("I'm baked, not born. I've icing for buttons and I run as fast as I can. Who am I?",
            "The Gingerbread Man", "A Christmas pudding", "A candy cane"),
        new("What do you call a snowman in July?",
            "A puddle", "A sunbather", "A snow cone"),
        new("I'm wrapped up tight and waiting under the tree. You'll tear me open, but you'll be glad to see me. What am I?",
            "A present", "A cracker", "A pine cone"),
        new("Santa comes in through it, though it's sooty and narrow, and it's up on the roof. What is it?",
            "The chimney", "The skylight", "The attic door"),
    };

    private Transform model, head, armL, armR;
    private Quaternion armLRest, armRRest, headRest;
    private Vector3 home, modelScale;
    private Quaternion homeRot;
    private float talk;        // >0 while a letter was just typed: the head bobs
    private float gesture;     // arms raised for emphasis
    private bool leaving, gone;
    private readonly List<int> bag = new();
    private bool met;
    private Material snowMat;
    private Material puff;

    // dialogue UI
    private Font font;
    private CanvasGroup box, choices;
    private Text nameText, lineText, hintText;
    private readonly List<Image> optionBack = new();
    private readonly List<Text> optionText = new();
    private AudioSource voice, sfx;
    private AudioClip blip, whoosh;
    private bool choosing, throwing;

    public bool Gone => gone;
    public Vector3 Face => head != null ? head.position + Vector3.up * .24f : transform.position + Vector3.up * 1.6f;

    public static SnowmanGuard Create(Transform parent, Vector3 at, Vector3 facing, Font font)
    {
        var prefab = Resources.Load<GameObject>("Props/Snowman");
        if (prefab == null) { Debug.LogWarning("Old Flake: Props/Snowman is missing"); return null; }
        var go = new GameObject("Old Flake (snowman guard)");
        go.transform.SetParent(parent, false);
        var guard = go.AddComponent<SnowmanGuard>();
        guard.font = font;
        guard.Build(prefab, at, facing);
        return guard;
    }

    private void Build(GameObject prefab, Vector3 at, Vector3 facing)
    {
        facing.y = 0;
        home = at;
        homeRot = Quaternion.LookRotation(facing.normalized, Vector3.up);
        transform.SetPositionAndRotation(home, homeRot);
        model = Instantiate(prefab, transform).transform;
        model.name = "Snowman";
        model.localPosition = Vector3.zero;
        model.localRotation = Quaternion.identity;
        modelScale = model.localScale;
        head = model.Find("Snowman | Head");
        armL = model.Find("Snowman | Arm L");
        armR = model.Find("Snowman | Arm R");
        if (head != null) headRest = head.localRotation;
        if (armL != null) armLRest = armL.localRotation;
        if (armR != null) armRRest = armR.localRotation;
        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (snowMat == null && r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("Snowman snow")) snowMat = r.sharedMaterial;
        }
        // He's solid: nobody slips past him.
        var col = gameObject.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0, .95f, 0);
        col.height = 1.9f;
        col.radius = .5f;
        puff = Resources.Load<Material>("Materials/PowderPuff");

        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0;
        blip = MakeBlip();
        whoosh = Resources.Load<AudioClip>("Bats/Flyby");
        BuildUi();
    }

    // ---------- voice: one short frosty blip per letter ----------

    private static AudioClip MakeBlip()
    {
        const int rate = 44100;
        int n = (int)(rate * .06f);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float env = Mathf.Min(1f, t / .004f) * Mathf.Exp(-t * 45f);
            float f = 420f * (1f - .18f * t / .06f); // a little drop: a "boop", not a "beep"
            float ph = 2 * Mathf.PI * f * t;
            float tri = Mathf.Asin(Mathf.Sin(ph)) * (2f / Mathf.PI);
            data[i] = (tri * .55f + Mathf.Sin(ph * 2f) * .15f) * env;
        }
        var clip = AudioClip.Create("Old Flake blip", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void Beep(char c)
    {
        if (blip == null) return;
        // the same letter always gets the same note, so it sounds like a voice rather than noise
        int k = char.ToLowerInvariant(c) * 7 % 9;
        voice.pitch = .82f + k * .045f;
        voice.PlayOneShot(blip, .32f * WorkshopTitleMenu.SfxVolume);
    }

    // ---------- UI ----------

    private void BuildUi()
    {
        var go = new GameObject("Snowman dialogue", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 24;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        // the text box along the bottom
        var b = new GameObject("Box", typeof(RectTransform), typeof(CanvasGroup));
        var brt = (RectTransform)b.transform;
        brt.SetParent(go.transform, false);
        brt.anchorMin = brt.anchorMax = new Vector2(.5f, 0);
        brt.pivot = new Vector2(.5f, 0);
        brt.anchoredPosition = new Vector2(0, 44);
        brt.sizeDelta = new Vector2(1120, 196);
        box = b.GetComponent<CanvasGroup>();
        box.alpha = 0;
        box.blocksRaycasts = false;
        var frame = Img(brt, "Frame", new Color(.035f, .059f, .10f, .9f));
        Stretch(frame.rectTransform, 0);
        var edge = Img(frame.rectTransform, "Edge", new Color(Ice.r, Ice.g, Ice.b, .35f));
        Stretch(edge.rectTransform, 3);
        var inner = Img(edge.rectTransform, "Inner", new Color(.035f, .059f, .10f, 1f));
        Stretch(inner.rectTransform, 2);

        var tag = Img(brt, "Name tag", new Color(.16f, .3f, .46f, 1f));
        tag.rectTransform.anchorMin = tag.rectTransform.anchorMax = new Vector2(0, 1);
        tag.rectTransform.pivot = new Vector2(0, .5f);
        tag.rectTransform.anchoredPosition = new Vector2(34, 2);
        tag.rectTransform.sizeDelta = new Vector2(Mathf.Max(230, Loc.T(Name).Length * 19 + 60), 46);
        nameText = Label(tag.rectTransform, Loc.T(Name), 28, Cream, TextAnchor.MiddleCenter);
        Stretch(nameText.rectTransform, 0);
        TextFit.Hug(nameText, tag.rectTransform, 60);

        lineText = Label(brt, "", 30, Cream, TextAnchor.UpperLeft);
        lineText.rectTransform.anchorMin = Vector2.zero;
        lineText.rectTransform.anchorMax = Vector2.one;
        lineText.rectTransform.offsetMin = new Vector2(44, 40);
        lineText.rectTransform.offsetMax = new Vector2(-44, -36);
        lineText.horizontalOverflow = HorizontalWrapMode.Wrap;
        lineText.verticalOverflow = VerticalWrapMode.Overflow;
        lineText.lineSpacing = 1.1f;

        hintText = Label(brt, "", 20, Gold, TextAnchor.LowerRight);
        hintText.rectTransform.anchorMin = new Vector2(1, 0);
        hintText.rectTransform.anchorMax = new Vector2(1, 0);
        hintText.rectTransform.pivot = new Vector2(1, 0);
        hintText.rectTransform.anchoredPosition = new Vector2(-28, 14);
        hintText.rectTransform.sizeDelta = new Vector2(600, 30);

        // the answers, stacked above the box
        var c = new GameObject("Choices", typeof(RectTransform), typeof(CanvasGroup));
        var crt = (RectTransform)c.transform;
        crt.SetParent(go.transform, false);
        crt.anchorMin = crt.anchorMax = new Vector2(.5f, 0);
        crt.pivot = new Vector2(.5f, 0);
        crt.anchoredPosition = new Vector2(0, 262);
        crt.sizeDelta = new Vector2(760, 3 * 64);
        choices = c.GetComponent<CanvasGroup>();
        choices.alpha = 0;
        choices.blocksRaycasts = false;
        for (int i = 0; i < 3; i++)
        {
            var o = Img(crt, "Answer " + (i + 1), new Color(.035f, .059f, .10f, .9f));
            o.rectTransform.anchorMin = o.rectTransform.anchorMax = new Vector2(.5f, 1);
            o.rectTransform.pivot = new Vector2(.5f, 1);
            o.rectTransform.anchoredPosition = new Vector2(0, -i * 64);
            o.rectTransform.sizeDelta = new Vector2(760, 54);
            var t = Label(o.rectTransform, "", 28, Cream, TextAnchor.MiddleLeft);
            Stretch(t.rectTransform, 0);
            t.rectTransform.offsetMin = new Vector2(26, 0);
            t.rectTransform.offsetMax = new Vector2(-26, 0);
            TextFit.Shrink(t);
            optionBack.Add(o);
            optionText.Add(t);
        }
    }

    private static void Stretch(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
    }

    private static Image Img(Transform parent, string name, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.sprite = HudSprites.Rounded();
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private Text Label(RectTransform parent, string text, int size, Color color, TextAnchor anchor)
    {
        var t = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
        t.rectTransform.SetParent(parent, false);
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = anchor;
        t.text = text;
        t.raycastTarget = false;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0, 0, 0, .6f);
        o.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }

    private static bool Advance()
    {
        var k = Keyboard.current;
        var m = Mouse.current;
        return k != null && (k.eKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)
               || m != null && m.leftButton.wasPressedThisFrame;
    }

    private IEnumerator Fade(CanvasGroup g, float to, float time)
    {
        float from = g.alpha;
        for (float t = 0; t < 1; t += Time.deltaTime / time) { g.alpha = Mathf.Lerp(from, to, t); yield return null; }
        g.alpha = to;
    }

    // Types a line out letter by letter. Pressing E skips to the end; pressing again moves on.
    private IEnumerator Say(string line, bool waitForKey = true)
    {
        line = Loc.T(line);
        if (box.alpha < 1) yield return Fade(box, 1, .2f);
        TextFit.Prepare(lineText, line, 30);
        hintText.text = "";
        yield return null; // (the key that opened this line doesn't also skip it)
        float shown = 0;
        int typed = 0, beeps = 0;
        while (typed < line.Length)
        {
            if (Advance()) { typed = line.Length; lineText.text = line; break; }
            shown += Time.deltaTime * LettersPerSecond;
            while (typed < Mathf.Min(line.Length, (int)shown))
            {
                char c = line[typed++];
                if (char.IsLetterOrDigit(c))
                {
                    if (beeps++ % 2 == 0) Beep(c);
                    talk = 1;
                }
                // a beat at the end of a sentence
                if ((c == '.' || c == '!' || c == '?') && typed < line.Length && line[typed] == ' ') shown -= LettersPerSecond * .18f;
            }
            lineText.text = line.Substring(0, typed);
            yield return null;
        }
        if (!waitForKey) yield break;
        hintText.text = Loc.T("E / click  >");
        yield return null;
        while (!Advance())
        {
            hintText.color = new Color(Gold.r, Gold.g, Gold.b, .55f + .45f * Mathf.PingPong(Time.time * 2f, 1f));
            yield return null;
        }
        hintText.text = "";
    }

    // Lets the player pick one of the options (1/2/3, W/S + E, or the mouse). Sets picked.
    private int picked;
    private IEnumerator Choose(string[] options)
    {
        choosing = true;
        for (int i = 0; i < 3; i++) optionText[i].text = (i + 1) + ".   " + Loc.T(options[i]);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        hintText.text = Loc.T("Pick an answer: 1 / 2 / 3, or click");
        hintText.color = Gold;
        yield return Fade(choices, 1, .2f);
        int hover = -1;
        picked = -1;
        while (picked < 0)
        {
            var k = Keyboard.current;
            var m = Mouse.current;
            if (k != null)
            {
                if (k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame) picked = 0;
                else if (k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame) picked = 1;
                else if (k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame) picked = 2;
                else if (k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) hover = hover <= 0 ? 2 : hover - 1;
                else if (k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame) hover = hover < 0 || hover >= 2 ? 0 : hover + 1;
                else if (hover >= 0 && (k.eKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) picked = hover;
            }
            if (m != null && picked < 0)
            {
                Vector2 at = m.position.ReadValue();
                int over = -1;
                for (int i = 0; i < 3; i++)
                    if (RectTransformUtility.RectangleContainsScreenPoint(optionBack[i].rectTransform, at, null)) over = i;
                if (over >= 0 && m.delta.ReadValue().sqrMagnitude > 0) hover = over;
                if (over >= 0 && m.leftButton.wasPressedThisFrame) picked = over;
            }
            for (int i = 0; i < 3; i++)
            {
                bool on = i == hover;
                optionBack[i].color = on ? new Color(.16f, .3f, .46f, .96f) : new Color(.035f, .059f, .10f, .9f);
                optionText[i].color = on ? Color.white : Cream;
                optionBack[i].rectTransform.localScale = Vector3.one * (on ? 1.03f : 1f);
            }
            yield return null;
        }
        for (int i = 0; i < 3; i++)
        {
            optionBack[i].color = i == picked ? new Color(.16f, .3f, .46f, .96f) : new Color(.035f, .059f, .10f, .6f);
            optionText[i].color = i == picked ? Color.white : new Color(Cream.r, Cream.g, Cream.b, .5f);
        }
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        choosing = false;
        hintText.text = "";
        yield return new WaitForSeconds(.35f);
        yield return Fade(choices, 0, .15f);
    }

    private Riddle NextRiddle()
    {
        if (bag.Count == 0)
        {
            for (int i = 0; i < Riddles.Length; i++) bag.Add(i);
            for (int i = bag.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); (bag[i], bag[j]) = (bag[j], bag[i]); }
        }
        int pick = bag[^1];
        bag.RemoveAt(bag.Count - 1);
        return Riddles[pick];
    }

    // The whole talk: greeting, a riddle, the answer. done(true) when it was answered right.
    public IEnumerator Converse(Action<bool> done)
    {
        if (!met)
        {
            met = true;
            gesture = 1;
            yield return Say("HALT! Not one more step, torch-bearer.");
            yield return Say("Name's Old Flake. G. rolled me up fifty winters ago, the very night he stopped coming down the mountain.");
            yield return Say("\"Guard the back door, Flake,\" he said. \"Let nobody through who doesn't know Christmas better than I did.\"");
            gesture = 1;
            yield return Say("So here's the rule. Answer my riddle right and I'll step aside. Get it wrong, and it's back to the bats with you!");
        }
        else
        {
            yield return Say("You again? Still haven't melted, then.");
            gesture = 1;
            yield return Say("Fine. A fresh riddle, same rule: get it wrong and it's back to the bats!");
        }

        var riddle = NextRiddle();
        var options = new string[3];
        int right = UnityEngine.Random.Range(0, 3);
        for (int i = 0, w = 0; i < 3; i++) options[i] = i == right ? riddle.right : riddle.wrong[w++];
        yield return Say(riddle.question, false);
        yield return Choose(options);

        if (picked == right)
        {
            yield return Say("...Hmph. Right you are.");
            yield return Say("He used to know that one too, you know. He knew all of them, every carol, every word. Until that Christmas fifty years back.");
            yield return Say("Don't ask me what happened. Ask the old man in the red coat. He was there.");
            gesture = 1;
            yield return Say("Go on, then. I'll find a nice cold corner to sulk in.");
            yield return Fade(box, 0, .25f);
            done(true);
        }
        else
        {
            gesture = 1;
            yield return Say("WRONG! It was " + riddle.right + ", of course. Back to the bats with you!", false);
            yield return new WaitForSeconds(1.1f);
            yield return Fade(box, 0, .2f);
            done(false);
        }
    }

    // Winds up and bowls a snowball at the player's face.
    public IEnumerator Throw(Transform target)
    {
        throwing = true;
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "Snowball";
        Destroy(ball.GetComponent<Collider>());
        ball.transform.localScale = Vector3.one * .2f;
        if (snowMat != null) ball.GetComponent<Renderer>().sharedMaterial = snowMat;
        // wind up: the throwing arm swings back
        for (float t = 0; t < 1; t += Time.deltaTime / .3f)
        {
            if (armR != null) armR.localRotation = armRRest * Quaternion.Euler(0, 0, -50f * Mathf.SmoothStep(0, 1, t));
            ball.transform.position = HandR();
            yield return null;
        }
        if (whoosh != null) sfx.PlayOneShot(whoosh, .8f * WorkshopTitleMenu.SfxVolume);
        Vector3 from = HandR();
        for (float t = 0; t < 1; t += Time.deltaTime / .28f)
        {
            if (armR != null) armR.localRotation = armRRest * Quaternion.Euler(0, 0, Mathf.Lerp(-50f, 70f, t * 2));
            Vector3 to = target.position + target.forward * .15f;
            ball.transform.position = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * .35f;
            yield return null;
        }
        Destroy(ball);
        throwing = false;
        Puff(target.position + target.forward * .3f, 30, .3f);
    }

    private Vector3 HandR() => armR != null ? armR.TransformPoint(new Vector3(-.6f, .3f, .12f)) : transform.position + Vector3.up * 1.4f;

    // Hops off out of the mouth. The player gets moving again after the first couple of hops; he keeps going,
    // off into the snow away from the path (turning round anything in his way), and is only gone once nobody's
    // looking: out of view, behind something, or far off.
    public IEnumerator Leave(Vector3 outward, Vector3 awayFromPath)
    {
        leaving = true;
        outward.y = 0;
        outward.Normalize();
        Quaternion from = transform.rotation, to = Quaternion.LookRotation(outward, Vector3.up);
        for (float t = 0; t < 1; t += Time.deltaTime / .35f) { transform.rotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0, 1, t)); yield return null; }
        for (int hop = 0; hop < 2; hop++) yield return Hop(outward);
        StartCoroutine(WanderOff(outward, awayFromPath));
    }

    private IEnumerator WanderOff(Vector3 heading, Vector3 away)
    {
        away.y = 0;
        away.Normalize();
        var eyes = Camera.main;
        float unseen = 0;
        for (int hop = 0; hop < 60; hop++)
        {
            // veer off the path, then on away from it, round whatever's in the way
            heading = Vector3.RotateTowards(heading, away, 35f * Mathf.Deg2Rad, 0);
            heading = Clear(heading);
            yield return Hop(heading);
            if (eyes == null) break;
            // gone once out of sight and a fair way off (step outside and you'd still see him hopping away),
            // or out of sight for a good while, or far off
            unseen = Seen(eyes) ? 0 : unseen + .55f;
            float far = (transform.position - eyes.transform.position).magnitude;
            if (unseen > .5f && far > 12f || unseen > 6f || far > 38f) break;
        }
        Hide();
    }

    // The heading turned as little as needed to find open, walkable snow ahead.
    private Vector3 Clear(Vector3 heading)
    {
        foreach (float turn in new[] { 0f, 30f, -30f, 60f, -60f, 95f, -95f, 140f, -140f })
        {
            var dir = Quaternion.Euler(0, turn, 0) * heading;
            Vector3 chest = transform.position + Vector3.up * .9f;
            bool blocked = false;
            foreach (var h in Physics.SphereCastAll(chest, .4f, dir, 1.1f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.gameObject != gameObject && !(h.collider is CharacterController) && h.normal.y < .55f) { blocked = true; break; }
            if (blocked) continue;
            Vector3 b = transform.position + dir * .75f;
            if (!Ground(b, out float y) || y - transform.position.y > .4f || transform.position.y - y > .9f) continue; // (no scrambling up the mountainside)
            return dir;
        }
        return -heading;
    }

    private bool Ground(Vector3 at, out float y)
    {
        y = at.y;
        float best = float.NegativeInfinity;
        foreach (var h in Physics.RaycastAll(at + Vector3.up * 1.6f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
            if (h.collider.gameObject != gameObject && !(h.collider is CharacterController) && h.point.y > best) best = h.point.y;
        if (best == float.NegativeInfinity) return false;
        y = best;
        return true;
    }

    private IEnumerator Hop(Vector3 dir)
    {
        Quaternion from = transform.rotation, to = Quaternion.LookRotation(dir, Vector3.up);
        Vector3 a = transform.position, b = a + dir * .75f;
        if (Ground(b, out float y)) b.y = y;
        // squash, spring (turning on the way), land
        for (float t = 0; t < 1; t += Time.deltaTime / .12f) { Squash(1 - .15f * t); yield return null; }
        for (float t = 0; t < 1; t += Time.deltaTime / .3f)
        {
            transform.position = Vector3.Lerp(a, b, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * .4f);
            transform.rotation = Quaternion.Slerp(from, to, t);
            Squash(.85f + .3f * Mathf.Sin(t * Mathf.PI));
            yield return null;
        }
        transform.SetPositionAndRotation(b, to);
        Puff(b + Vector3.up * .1f, 10, .15f);
        for (float t = 0; t < 1; t += Time.deltaTime / .1f) { Squash(Mathf.Lerp(.85f, 1f, t)); yield return null; }
    }

    // Can the camera see any of him?
    private bool Seen(Camera cam)
    {
        var planes = GeometryUtility.CalculateFrustumPlanes(cam);
        if (!GeometryUtility.TestPlanesAABB(planes, new Bounds(transform.position + Vector3.up * 1.05f, new Vector3(1.4f, 2.3f, 1.4f)))) return false;
        Vector3 eye = cam.transform.position;
        foreach (float h in new[] { .4f, 1.1f, 1.7f, 2.05f })
        {
            Vector3 p = transform.position + Vector3.up * h;
            if (!Physics.Linecast(eye, p, out var hit, ~0, QueryTriggerInteraction.Ignore) || hit.collider.gameObject == gameObject) return true;
        }
        return false;
    }

    private void Squash(float k) => model.localScale = new Vector3(modelScale.x / Mathf.Sqrt(k), modelScale.y * k, modelScale.z / Mathf.Sqrt(k));

    private void Puff(Vector3 at, int count, float size)
    {
        if (puff == null) return;
        var ps = new GameObject("Snow puff").AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ps.transform.position = at;
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = .2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.4f, .8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.4f, 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(size * .5f, size);
        main.startColor = new Color(.95f, .97f, 1f, .9f);
        main.gravityModifier = .3f;
        main.stopAction = ParticleSystemStopAction.Destroy;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .25f;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
    }

    private void Hide()
    {
        gone = true;
        leaving = false;
        gameObject.SetActive(false);
    }

    // Back at his post (or gone for good once the burrow is cleared). Cancels any talk in progress.
    public void ResetGuard(bool cleared)
    {
        if (choosing) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        choosing = throwing = false;
        leaving = false;
        box.alpha = 0;
        choices.alpha = 0;
        talk = gesture = 0;
        model.localScale = modelScale;
        transform.SetPositionAndRotation(home, homeRot);
        if (head != null) head.localRotation = headRest;
        if (armL != null) armL.localRotation = armLRest;
        if (armR != null) armR.localRotation = armRRest;
        gone = cleared;
        gameObject.SetActive(!cleared);
    }

    // Keeps an eye on the player while he waits; bobs his head as he talks and waves his twig arms.
    public void Watch(Vector3 player, float dt)
    {
        if (leaving || gone) return;
        Vector3 to = player - transform.position;
        to.y = 0;
        if (to.sqrMagnitude > .01f)
        {
            // he turns from the waist, only so far from his post
            var want = Quaternion.LookRotation(to, Vector3.up);
            want = Quaternion.RotateTowards(homeRot, want, 55f);
            transform.rotation = Quaternion.Slerp(transform.rotation, want, dt * 3f);
        }
        talk = Mathf.MoveTowards(talk, 0, dt * 5f);
        gesture = Mathf.MoveTowards(gesture, 0, dt * .9f);
        float time = Time.time;
        if (head != null)
            head.localRotation = headRest * Quaternion.Euler(-6f * talk + 2f * Mathf.Sin(time * 1.3f), 0, 4f * Mathf.Sin(time * .9f) + 3f * talk * Mathf.Sin(time * 23f));
        float wave = Mathf.Sin(gesture * Mathf.PI * 3f) * gesture;
        if (armL != null) armL.localRotation = armLRest * Quaternion.Euler(0, 0, 4f * Mathf.Sin(time * 1.1f) + 25f * gesture + 10f * wave);
        if (armR != null && !throwing) armR.localRotation = armRRest * Quaternion.Euler(0, 0, -4f * Mathf.Sin(time * 1.2f + 1f) - 25f * gesture - 10f * wave);
        float breathe = 1f + .012f * Mathf.Sin(time * 2.1f);
        model.localScale = new Vector3(modelScale.x, modelScale.y * breathe, modelScale.z);
    }

}
