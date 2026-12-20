using HarmonyLib;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace KarlsonMP
{
    /// <summary>
    /// Other players' boomer rockets. The shooter only sends where the rocket started, its rotation, its velocity and its physics
    /// settings once; every client then flies its own look-alike copy with the same physics, so it follows the same arc.
    /// Visual only: damage still comes from the shooter, and the copy disappears when it hits something or the shooter's explosion arrives.
    /// </summary>
    public static class RemoteRockets
    {
        private static GameObject template;
        private static bool templateTried = false;
        private static readonly List<RemoteRocket> active = new List<RemoteRocket>();

        /// <summary>The rocket prefab the Karlson boomer fires (found by reflection, same as Inventory does for our own boomer).</summary>
        public static GameObject FindRocketPrefab(RangedWeapon rw)
        {
            if (rw == null) return null;
            for (Type t = rw.GetType(); t != null; t = t.BaseType)
                foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (f.FieldType != typeof(GameObject)) continue;
                    string n = f.Name.ToLowerInvariant();
                    if (!n.Contains("projectile") && !n.Contains("bullet")) continue;
                    var go = f.GetValue(rw) as GameObject;
                    if (go != null) return go;
                }
            return null;
        }

        private static GameObject GetTemplate()
        {
            if (template != null || templateTried) return template;
            templateTried = true;
            try
            {
                var holder = new GameObject("KMP Remote Rocket Template");
                holder.SetActive(false); // nothing in here ever wakes up
                UnityEngine.Object.DontDestroyOnLoad(holder);

                GameObject prefab = KMP_PrefabManager.boomer != null ? FindRocketPrefab(KMP_PrefabManager.boomer.GetComponent<RangedWeapon>()) : null;
                GameObject t;
                if (prefab != null)
                {
                    t = UnityEngine.Object.Instantiate(prefab, holder.transform);
                    // strip every script (no exploding, no damage, no knockback on us) and every collider, keep how it looks
                    foreach (var c in t.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(c);
                    foreach (var c in t.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
                }
                else
                {
                    KMP_Console.Log("[Boomer] couldn't find the boomer rocket model, other players' rockets will be plain balls");
                    t = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    UnityEngine.Object.DestroyImmediate(t.GetComponent<Collider>());
                    t.transform.SetParent(holder.transform, false);
                    t.transform.localScale = Vector3.one * 0.3f;
                    var mr = t.GetComponent<MeshRenderer>();
                    mr.material = new Material(Shader.Find("Sprites/Default")) { color = new Color(1f, 0.5f, 0.1f) };
                }
                t.name = "Remote Rocket";
                if (t.GetComponent<Rigidbody>() == null) t.AddComponent<Rigidbody>();
                t.AddComponent<RemoteRocket>();
                template = t;
            }
            catch (Exception e)
            {
                KMP_Console.Log("[Boomer] remote rocket setup failed: " + e.Message);
                template = null;
            }
            return template;
        }

        public static void Spawn(ushort shooter, Vector3 pos, Vector3 euler, Vector3 velocity, bool useGravity, float drag)
        {
            var t = GetTemplate();
            if (t == null) return;
            var go = UnityEngine.Object.Instantiate(t, pos, Quaternion.Euler(euler));
            go.transform.localScale = t.transform.lossyScale; // the template sits under a holder, keep its real size
            var r = go.GetComponent<RemoteRocket>();
            r.Launch(shooter, velocity, useGravity, drag);
            active.Add(r);
        }

        /// <summary>The shooter's explosion arrived: remove their rocket closest to it (if it hasn't hit something on our side already).</summary>
        public static void OnExplosion(ushort shooter, Vector3 pos)
        {
            RemoteRocket best = null;
            float bestDist = float.MaxValue;
            active.RemoveAll(r => r == null);
            foreach (var r in active)
            {
                if (r.shooter != shooter) continue;
                float d = (r.transform.position - pos).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = r; }
            }
            if (best != null) best.Remove();
        }

        public static void Forget(RemoteRocket r) => active.Remove(r);
    }

    public class RemoteRocket : MonoBehaviour
    {
        public ushort shooter;
        private Rigidbody rb;
        private Vector3 lastPos;
        private Quaternion aimOffset = Quaternion.identity; // rocket rotation relative to its flight direction at launch
        private float life = 0f;
        private bool gone = false;
        private const float MaxLife = 15f;
        // ground, objects, players (local + remote capsules)
        private static readonly int hitMask = (1 << 9) | (1 << 10) | (1 << 8) | (1 << 12);

        public void Launch(ushort _shooter, Vector3 velocity, bool useGravity, float drag)
        {
            shooter = _shooter;
            rb = GetComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.detectCollisions = false; // we do our own hit check, this copy must never push anything
            rb.useGravity = useGravity;
            rb.drag = drag;
            rb.angularVelocity = Vector3.zero;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.velocity = velocity;
            lastPos = transform.position;
            if (velocity.sqrMagnitude > 0.0001f)
                aimOffset = Quaternion.Inverse(Quaternion.LookRotation(velocity)) * transform.rotation;
        }

        void FixedUpdate()
        {
            if (gone || rb == null) return;
            life += Time.fixedDeltaTime;
            Vector3 pos = rb.position;
            // hit something between last step and this one? (rb.position already moved this step)
            if (life > MaxLife) { Remove(); return; }
            foreach (var hit in Physics.RaycastAll(lastPos, pos - lastPos, (pos - lastPos).magnitude, hitMask, QueryTriggerInteraction.Ignore))
            {
                var id = hit.collider.GetComponent<GameObjectToPlayerId>();
                if (id != null && id.id == shooter) continue; // it starts inside the shooter's own hand, don't blow up on them
                Remove();
                return;
            }
            lastPos = pos;
            if (rb.velocity.sqrMagnitude > 0.0001f)
                rb.MoveRotation(Quaternion.LookRotation(rb.velocity) * aimOffset); // keep pointing along the arc
        }

        public void Remove()
        {
            if (gone) return;
            gone = true;
            RemoteRockets.Forget(this);
            Destroy(gameObject);
        }
    }
}
