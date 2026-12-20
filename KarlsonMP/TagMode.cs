using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace KarlsonMP
{
    /// <summary>
    /// Client side of the Tag gamemode. Turned on by the server's TagMode gamerule.
    /// Left click tags the player you're aiming at within 2m, F toggles ready, and the server can freeze us (taggers during the intermission).
    /// Everything else (roles, timer, who won) is decided by the server and shown with normal HUD messages.
    /// </summary>
    public static class TagMode
    {
        public static bool Enabled = false;
        public const float DefaultReach = 3.5f, DefaultHitbox = 1f;
        public static float Reach = DefaultReach;   // meters from the camera, set by the server (TagReach gamerule); the server allows more because of ping
        public static float Hitbox = DefaultHitbox; // other players' hitbox size multiplier (TagHitbox gamerule)
        private static float frozenUntil = 0f;
        private static float nextTagTime = 0f;

        public static bool Frozen => Time.time < frozenUntil;

        public static void SetFrozen(float seconds)
        {
            frozenUntil = seconds > 0f ? Time.time + seconds : 0f;
        }

        // ---- x-ray: taggers see runners through walls ----
        private static readonly HashSet<ushort> xrayIds = new HashSet<ushort>();
        private static readonly Dictionary<ushort, Renderer> xrayOn = new Dictionary<ushort, Renderer>();
        private static Material xrayMat;

        /// <summary>Server's list of players to show through walls (comma separated ids, "" = none).</summary>
        public static void SetXRay(string csv)
        {
            xrayIds.Clear();
            foreach (var s in (csv ?? "").Split(','))
                if (ushort.TryParse(s.Trim(), out ushort id)) xrayIds.Add(id);
            UpdateXRay();
        }

        private static Material XRayMaterial()
        {
            if (xrayMat != null) return xrayMat;
            // Unity's built-in colored shader lets us pick the depth test: "Greater" = only where something is in front of it
            Shader sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null) { KMP_Console.Log("[Tag] x-ray shader not found, see-through disabled"); return null; }
            xrayMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave, name = "KMP XRay" };
            xrayMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            xrayMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            xrayMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Back);
            xrayMat.SetInt("_ZWrite", 0);
            xrayMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Greater);
            xrayMat.SetColor("_Color", new Color(0.2f, 0.6f, 1f, 0.6f)); // runner blue
            xrayMat.renderQueue = 3500; // after walls, so they're already in the depth buffer
            return xrayMat;
        }

        /// <summary>Add/remove the see-through layer on players' bodies so it matches the server's list.</summary>
        private static void UpdateXRay()
        {
            // drop players that left or aren't on the list anymore
            foreach (var id in xrayOn.Keys.ToList())
                if (!xrayIds.Contains(id) || xrayOn[id] == null)
                {
                    SetLayer(xrayOn[id], false);
                    xrayOn.Remove(id);
                }
            if (xrayIds.Count == 0) return;
            foreach (var p in PlaytimeLogic.players)
            {
                if (!xrayIds.Contains(p.id) || xrayOn.ContainsKey(p.id) || p.player == null) continue;
                Renderer body = p.player.transform.childCount > 1 ? p.player.transform.GetChild(1).GetComponent<SkinnedMeshRenderer>() : null;
                if (body == null) body = p.player.GetComponentInChildren<SkinnedMeshRenderer>();
                if (body == null) continue;
                if (SetLayer(body, true)) xrayOn[p.id] = body;
            }
        }

        /// <summary>Drawing the body a second time with an extra material = the see-through copy.</summary>
        private static bool SetLayer(Renderer r, bool on)
        {
            if (r == null) return false;
            var mat = XRayMaterial();
            if (mat == null) return false;
            var mats = r.sharedMaterials.Where(m => m != mat && (m == null || !m.name.StartsWith("KMP XRay"))).ToList(); // also catches copies Unity made of it
            if (on) mats.Add(mat);
            r.sharedMaterials = mats.ToArray();
            return true;
        }

        public static void Reset()
        {
            xrayIds.Clear();
            foreach (var r in xrayOn.Values) SetLayer(r, false);
            xrayOn.Clear();
            Enabled = false;
            frozenUntil = 0f;
            Reach = DefaultReach;
            Hitbox = DefaultHitbox;
        }

        public static void Update()
        {
            if (xrayIds.Count > 0 || xrayOn.Count > 0) UpdateXRay(); // players can (re)appear after the list arrived
            if (!Enabled || PlayerMovement.Instance == null || !ClientHandle.PlayerList) return;
            if (Frozen)
            {
                // stand still (but keep falling, so we land on the spawn point)
                var rb = PlayerMovement.Instance.rb;
                if (rb != null && !rb.isKinematic)
                    rb.velocity = new Vector3(0f, Mathf.Min(rb.velocity.y, 0f), 0f);
            }
            if (PlaytimeLogic.InputBlocked) return;
            if (Input.GetKeyDown(KeyCode.F))
                ClientSend.ChatMessage("!ready");
            if (Input.GetMouseButtonDown(0) && PlaytimeLogic.spectatingId == -1 && !Frozen && Time.time >= nextTagTime)
            {
                nextTagTime = Time.time + 0.25f;
                int victim = AimedPlayer();
                if (victim >= 0)
                {
                    ClientSend.Tag((ushort)victim);
                    KMP_Console.Log($"[Tag] clicked player {victim}");
                }
            }
        }

        /// <summary>
        /// The player we're aiming at within reach, if no wall is in the way. -1 if none.
        /// Every other player's capsule is blown up by the server's hitbox multiplier, so a bigger hitbox really is easier to hit.
        /// </summary>
        private static int AimedPlayer()
        {
            Camera cam = Camera.main;
            if (cam == null) return -1;
            Vector3 origin = cam.transform.position, dir = cam.transform.forward;
            const int walls = (1 << 9) | (1 << 10); // ground, objects
            int best = -1;
            float bestT = float.MaxValue;
            foreach (var p in PlaytimeLogic.players)
            {
                if (p.playerCollider == null || !p.playerCollider.activeInHierarchy) continue;
                var cc = p.playerCollider.GetComponent<CapsuleCollider>();
                if (cc == null) continue;
                Transform t = p.playerCollider.transform;
                Vector3 s = t.lossyScale;
                Vector3 center = t.TransformPoint(cc.center);
                float radius = cc.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) * Hitbox;
                float half = cc.height * 0.5f * Mathf.Abs(s.y) * Hitbox;
                Vector3 axis = Vector3.up * Mathf.Max(half - radius, 0f);
                // closest points between our aim line and their (scaled) capsule's middle line
                ClosestPoints(origin, origin + dir * Reach, center - axis, center + axis, out Vector3 onRay, out Vector3 onBody);
                if ((onRay - onBody).magnitude > radius + AimSlack) continue;
                float along = Vector3.Dot(onRay - origin, dir);
                if (along >= bestT) continue;
                if (Physics.Raycast(origin, dir, along, walls, QueryTriggerInteraction.Ignore)) continue; // wall in the way
                best = p.id;
                bestT = along;
            }
            return best;
        }

        /// <summary>A little extra on top of the hitbox so you don't need pixel perfect aim.</summary>
        private const float AimSlack = 0.25f;

        /// <summary>Closest points between segments p1-q1 and p2-q2.</summary>
        private static void ClosestPoints(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= 1e-6f && e <= 1e-6f) { c1 = p1; c2 = p2; return; }
            if (a <= 1e-6f) { s = 0f; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-6f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2), denom = a * e - b * b;
                    s = denom != 0f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }
    }

    /// <summary>While frozen, ignore movement keys (looking around still works).</summary>
    [HarmonyPatch(typeof(PlayerMovement), "MyInput")]
    public class Hook_PlayerMovement_MyInput_TagFreeze
    {
        private static readonly System.Reflection.FieldInfo fX = AccessTools.Field(typeof(PlayerMovement), "x");
        private static readonly System.Reflection.FieldInfo fY = AccessTools.Field(typeof(PlayerMovement), "y");
        private static readonly System.Reflection.FieldInfo fJumping = AccessTools.Field(typeof(PlayerMovement), "jumping");

        public static void Postfix(PlayerMovement __instance)
        {
            if (!TagMode.Frozen) return;
            try
            {
                if (fX != null && fX.FieldType == typeof(float)) fX.SetValue(__instance, 0f);
                if (fY != null && fY.FieldType == typeof(float)) fY.SetValue(__instance, 0f);
                if (fJumping != null && fJumping.FieldType == typeof(bool)) fJumping.SetValue(__instance, false);
                if (__instance.crouching) __instance.StopCrouch();
            }
            catch { }
        }
    }
}
