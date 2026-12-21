using System.Collections.Generic;
using UnityEngine;

namespace KarlsonMP
{
    /// <summary>
    /// Pictures of the real weapon models for the hotbar: each gun is built once (the same plain copy other players see in
    /// your hand), photographed from the side by a hidden camera into a transparent texture, then thrown away.
    /// </summary>
    public static class WeaponIcons
    {
        const int IconLayer = 31;          // nothing in Karlson uses it
        const int Width = 320, Height = 160;
        static readonly Vector3 StudioPos = new Vector3(0f, -9000f, 0f);

        static readonly Dictionary<string, RenderTexture> icons = new Dictionary<string, RenderTexture>();
        static readonly Dictionary<string, float> failedAt = new Dictionary<string, float>();

        static string Key(Inventory.Weapon w) => w.Model + "|" + w.LocalScale + "|" + w.MeshRotation;

        /// <summary>The weapon's picture, or null if it isn't ready yet (then show its name instead).</summary>
        public static Texture Get(Inventory.Weapon w)
        {
            if (w == null) return null;
            return icons.TryGetValue(Key(w), out var rt) && rt != null && rt.IsCreated() ? rt : null;
        }

        /// <summary>Called from Update (not OnGUI): renders the pictures that are still missing, one per frame.</summary>
        public static void Prepare(IEnumerable<Inventory.Weapon> weapons)
        {
            if (weapons == null || PlayerMovement.Instance == null) return;
            foreach (var w in weapons)
            {
                if (w == null) continue;
                string key = Key(w);
                if (icons.TryGetValue(key, out var rt) && rt != null && rt.IsCreated()) continue;
                if (failedAt.TryGetValue(key, out float t) && Time.realtimeSinceStartup - t < 3f) continue; // try again in a bit
                try
                {
                    var tex = Render(w);
                    if (tex != null) { icons[key] = tex; failedAt.Remove(key); }
                    else failedAt[key] = Time.realtimeSinceStartup;
                }
                catch (System.Exception e)
                {
                    failedAt[key] = Time.realtimeSinceStartup;
                    KMP_Console.Log("[WeaponIcons] " + w.Model + ": " + e.Message);
                }
                return; // one per frame
            }
        }

        static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayer(c.gameObject, layer);
        }

        /// <summary>
        /// How far to roll the gun around its barrel (world z) so it's shown side on and right side up:
        /// a gun is thinner side to side than it is tall, so the thin axis has to face the camera (world x),
        /// and the top is the half that runs the whole length (barrel, slide), the grip only sits at the back.
        /// 0 when the mesh can't be read, then it stays as it is.
        /// </summary>
        static float UprightRoll(GameObject model, Inventory.Weapon w)
        {
            try
            {
                Vector3[] pts = null;
                var mf = model.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable)
                {
                    var v = mf.sharedMesh.vertices;
                    pts = new Vector3[v.Length];
                    for (int i = 0; i < v.Length; i++) pts[i] = model.transform.TransformPoint(v[i]);
                }
                else
                {
                    // the rotated copy isn't readable anymore: rotate the original ourselves, like WeaponLib.MakeGun does
                    var import = Inventory.GetImportObject(w.Model);
                    var imf = import != null ? import.GetComponent<MeshFilter>() : null;
                    if (mf == null || imf == null || imf.sharedMesh == null || !imf.sharedMesh.isReadable) return 0f;
                    var v = imf.sharedMesh.vertices;
                    var q = Quaternion.Euler(w.MeshRotation);
                    pts = new Vector3[v.Length];
                    for (int i = 0; i < v.Length; i++) pts[i] = model.transform.TransformPoint(q * v[i]);
                }
                if (pts.Length < 8) return 0f;

                Vector3 min = pts[0], max = pts[0];
                foreach (var p in pts) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
                Vector3 size = max - min;
                float roll = 0f;
                // grip pointing at the camera (deeper than it is tall): turn it a quarter so it hangs down
                if (size.x > size.y * 1.15f)
                {
                    roll = 90f;
                    var r = Quaternion.AngleAxis(90f, Vector3.forward);
                    Vector3 c = (min + max) * 0.5f;
                    for (int i = 0; i < pts.Length; i++) pts[i] = c + r * (pts[i] - c);
                    min = max = pts[0];
                    foreach (var p in pts) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
                }

                // which half runs the whole length? that's the top
                float mid = (min.y + max.y) * 0.5f;
                float topMin = float.MaxValue, topMax = float.MinValue, botMin = float.MaxValue, botMax = float.MinValue;
                foreach (var p in pts)
                {
                    if (p.y >= mid) { topMin = Mathf.Min(topMin, p.z); topMax = Mathf.Max(topMax, p.z); }
                    else { botMin = Mathf.Min(botMin, p.z); botMax = Mathf.Max(botMax, p.z); }
                }
                float top = topMax - topMin, bottom = botMax - botMin;
                if (bottom > top * 1.15f) roll += 180f;
                if (roll != 0f) KMP_Console.Log($"[Icons] {w.Model}: rolled {roll} to stand it up", true);
                return roll;
            }
            catch (System.Exception e)
            {
                KMP_Console.Log("[Icons] couldn't check " + w.Model + ": " + e.Message, true);
                return 0f;
            }
        }

        static RenderTexture Render(Inventory.Weapon w)
        {
            GameObject model = Player.MakeRemoteGun(w.Model, w.LocalScale, w.MeshRotation);
            if (model == null) return null;
            GameObject cam = null, light = null;
            try
            {
                model.transform.position = StudioPos;
                // the rotation the gun has in your hands (Inventory.Equip) puts the barrel along z but the top facing down
                // for this camera, so roll it 180 degrees around the barrel: right side up, barrel still the same way
                model.transform.rotation = Quaternion.AngleAxis(180f, Vector3.forward) * Quaternion.Euler(0f, 90f, 179f);
                // some guns (the deagle) come with a mesh rotation that only looks right from behind, in first person:
                // seen from the side their grip points at the camera. Fix it from the shape itself.
                model.transform.rotation = Quaternion.AngleAxis(UprightRoll(model, w), Vector3.forward) * model.transform.rotation;
                SetLayer(model, IconLayer);
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }

                // only real, visible meshes count for the framing (the grappler's disabled rope renderer sits at 0,0,0)
                Bounds b = new Bounds();
                bool any = false;
                foreach (var r in model.GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                if (!any || b.size.sqrMagnitude < 1e-8f) return null;

                // side view from the right: the barrel points right, the grip down
                float length = b.size.z;
                float dist = b.extents.magnitude * 4f + 1f;
                Vector3 camDir = (Vector3.right + Vector3.up * 0.18f + Vector3.back * 0.12f).normalized;

                cam = new GameObject("KMP Icon Camera");
                cam.transform.position = b.center + camDir * dist;
                cam.transform.LookAt(b.center, Vector3.up);
                var c = cam.AddComponent<Camera>();
                c.enabled = false;
                c.orthographic = true;
                float aspect = (float)Width / Height;
                c.orthographicSize = Mathf.Max(b.size.y * 0.5f, Mathf.Max(length, b.size.x) / aspect * 0.5f) * 1.15f;
                c.nearClipPlane = 0.01f;
                c.farClipPlane = dist * 2f + length * 2f;
                c.cullingMask = 1 << IconLayer;
                c.clearFlags = CameraClearFlags.SolidColor;
                c.backgroundColor = new Color(0f, 0f, 0f, 0f);
                c.allowHDR = false;
                c.allowMSAA = true;
                c.useOcclusionCulling = false;

                light = new GameObject("KMP Icon Light");
                light.transform.rotation = Quaternion.LookRotation((Vector3.left + Vector3.down * 0.7f + Vector3.forward * 0.4f).normalized);
                var l = light.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.15f;
                l.cullingMask = 1 << IconLayer;
                l.shadows = LightShadows.None;

                var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "KMP icon " + w.Model, hideFlags = HideFlags.HideAndDontSave };
                rt.Create();
                c.targetTexture = rt;
                c.Render();
                c.targetTexture = null;
                return rt;
            }
            finally
            {
                if (cam != null) Object.DestroyImmediate(cam);
                if (light != null) Object.DestroyImmediate(light);
                model.SetActive(false);
                Object.Destroy(model);
            }
        }
    }
}
