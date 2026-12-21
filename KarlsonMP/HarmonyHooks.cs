using Audio;
using HarmonyLib;
using Riptide;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using static KarlsonMP.PropManager;

namespace KarlsonMP
{
    public class Hook_Managers_Start
    {
        public static void Run()
        {
            // load tutorial 0
            SceneManager.sceneLoaded += _scene;
            UnityEngine.Object.Destroy(AudioManager.Instance);
            SceneManager.LoadScene("0Tutorial", LoadSceneMode.Single);
        }

        private static bool done = false;

        /// <summary>All original Karlson levels (scene names) that can be played as default maps.</summary>
        public static readonly HashSet<string> OriginalLevels = new HashSet<string> {
            "0Tutorial", "1Sandbox0", "2Sandbox1", "3Sandbox2",
            "4Escape0", "5Escape1", "6Escape2", "7Escape3",
            "8Sky0", "9Sky1", "10Sky2",
        };

        private static readonly string[] pickupNames = { "Pistol", "Ak47", "Shotgun", "Boomer", "Grappler", "Milk", "Barrel" };

        /// <summary>
        /// Prepare an original level for multiplayer: remove enemies, guns lying around, milk and barrels,
        /// and remember spawn points (level start + where the enemies stood).
        /// </summary>
        public static void InitOriginalLevel(string levelName)
        {
            var spawns = new List<Vector3>();
            LevelSpawns.ClearStart();
            if (PlayerMovement.Instance)
            {
                spawns.Add(PlayerMovement.Instance.transform.position);
                LevelSpawns.SetStart(PlayerMovement.Instance.transform.position); // where the vanilla game spawns you
            }

            foreach (GameObject gameObject in UnityEngine.Object.FindObjectsOfType<GameObject>())
            {
                string name = gameObject.name;
                if (name.Contains("Enemy"))
                {
                    // enemy roots have a nav mesh agent, their spot is a decent spawn point
                    if (gameObject.GetComponent<UnityEngine.AI.NavMeshAgent>() != null)
                        spawns.Add(gameObject.transform.position + Vector3.up * 1.5f);
                    UnityEngine.Object.Destroy(gameObject);
                    continue;
                }
                bool isPickup = gameObject.GetComponent<Pickup>() != null || gameObject.GetComponent<Milk>() != null;
                if (!isPickup)
                    foreach (var p in pickupNames)
                        if (name == p || name.StartsWith(p + " ("))
                        {
                            isPickup = true;
                            break;
                        }
                if (isPickup)
                {
                    UnityEngine.Object.Destroy(gameObject);
                    continue;
                }

                if (levelName == "1Sandbox0")
                {
                    // sandbox 0 has a few physics cubes that fall over, freeze them in a nice spot
                    if (name == "Cube (16)")
                    {
                        gameObject.GetComponent<Rigidbody>().isKinematic = true;
                        gameObject.transform.localPosition = new Vector3(23.1498f, -5.026372f, 26.22827f);
                        gameObject.transform.localRotation = Quaternion.Euler(-30.737f, 45.003f, -270.001f);
                    }
                    if (name == "Cube (30)")
                    {
                        gameObject.GetComponent<Rigidbody>().isKinematic = true;
                        gameObject.transform.localPosition = new Vector3(6.869867f, 21.17314f, 81.14458f);
                        gameObject.transform.localRotation = Quaternion.Euler(184.983f, -122.777f, -90.00101f);
                    }
                    if (name == "Cube (31)")
                    {
                        gameObject.GetComponent<Rigidbody>().isKinematic = true;
                    }
                }
                if (name == "Table")
                {
                    // tables are physics objects, every client would simulate them differently
                    foreach (var rb in gameObject.GetComponentsInChildren<Rigidbody>())
                        rb.isKinematic = true;
                }
            }

            LevelSpawns.Set(spawns);
            KMP_Console.Log($"[Level] Prepared {levelName} with {spawns.Count} spawn points");
        }

        private static void _scene(Scene scene, LoadSceneMode mode)
        {
            if (scene.buildIndex == 3 && !done)
            {
                KME_LevelPlayer.InitGameTex();
                SceneManager.LoadScene("MainMenu", LoadSceneMode.Single);
                return;
            }

            // any original Karlson level the server asked for (KME maps load their own way, RequestedMap is their name)
            if (done && OriginalLevels.Contains(scene.name) && scene.name == ClientHandle.RequestedMap)
            {
                InitOriginalLevel(scene.name);
                ClientSend.RequestScene();
                return;
            }
            if (scene.name == "MainMenu")
            {
                foreach (GameObject go in UnityEngine.Object.FindObjectsOfType<GameObject>())
                {
                    if (go.GetComponent<UnityEngine.UI.Button>() != null)
                    { // disable all buttons
                        go.GetComponent<UnityEngine.UI.Button>().interactable = false;
                    }
                }
                ServerBrowser.Start();

                if (!done)
                {
                    Loader.monoHooks.StartCoroutine(AudioPatch());
                    done = true;
                }
                return;
            }
            if (done) return;
            if (scene.name == "0Tutorial")
            {
                KMP_Console.Log("[Bootstrap] Initializing prefabs.. Tutorial (1/2)");
                KMP_PrefabManager.Init();
                SceneManager.LoadScene("4Escape0", LoadSceneMode.Single);
            }
            if (scene.name == "4Escape0")
            {
                KMP_Console.Log("[Bootstrap] Initializing prefabs.. Escape 0 (2/2)");
                KMP_PrefabManager.Init2();
                SceneManager.LoadScene("1Sandbox0", LoadSceneMode.Single);
            }
        }

        // Credit: https://github.com/karlsonmodding/KarlsonTAS/blob/main/Main.cs#L109 - Mang432
        private static IEnumerator AudioPatch()
        {
            yield return new WaitForSeconds(0.1f);
            AudioListener.volume = 1;
            AudioListener.pause = false;
            foreach (GameObject ga in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                Options oa = ga.GetComponent<Options>();
                if (oa != null)
                {
                    ga.SetActive(true);
                    oa.enabled = true;
                    yield return null;
                    ga.SetActive(false);
                    break;
                }
            }
        }
    }


    [HarmonyPatch(typeof(Debug), "Fps")]
    public class Hook_Debug_Fps
    {
        public static bool Prefix(bool ___fpsOn, bool ___speedOn, TextMeshProUGUI ___fps, ref float ___deltaTime)
        {
            if (!PlayerMovement.Instance.rb)
                return false;
            if (___fpsOn || ___speedOn)
            {
                if (!___fps.gameObject.activeInHierarchy) ___fps.gameObject.SetActive(true);
                ___deltaTime += (Time.unscaledDeltaTime - ___deltaTime) * 0.1f;
                float num = ___deltaTime * 1000f;
                float num2 = 1f / ___deltaTime;
                string text = "";
                if (___fpsOn) text += string.Format("{0:0.0} ms ({1:0.} fps)", num, num2);
                if (___fpsOn && ___speedOn) text += " | ";
                if (___speedOn) text += $"m/s: {string.Format("{0:F1}", PlayerMovement.Instance.rb.velocity.magnitude)}\n";
                ___fps.text = text;
                return false;
            }
            if (___fps.gameObject.activeInHierarchy) ___fps.gameObject.SetActive(false);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerMovement), "Pause")]
    public class Hook_PlayerMovement_Pause
    {
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            _ = instructions; // make compiler happy
            return new[] { new CodeInstruction(System.Reflection.Emit.OpCodes.Ret) };
        }
    }

    [HarmonyPatch(typeof(Debug), "Update")]
    public class Hook_Debug_Update
    {
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            // keep only this.Fps() call
            return instructions.Take(2).Append(new CodeInstruction(OpCodes.Ret));
        }
    }

    [HarmonyPatch(typeof(Timer), "Update")]
    public class Hook_Timer_Update
    {
        // for some reason the timer sometimes remains active.
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            _ = instructions; // make compiler happy
            var ret = generator.DefineLabel();
            return new[]
            {
                // this.text.gameObject.activeSelf
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(Timer), "text")),
                new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(Component), "get_gameObject")),
                new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(GameObject), "get_activeSelf")),
                new CodeInstruction(OpCodes.Brfalse_S, ret), // if not active self, return
                // this.text.gameObject.SetActive(true)
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(Timer), "text")),
                new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(Component), "get_gameObject")),
                new CodeInstruction(OpCodes.Ldc_I4_0), // false
                new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(GameObject), "SetActive")),
                new CodeInstruction(OpCodes.Ret).WithLabels(ret)
            };
        }
    }

    [HarmonyPatch(typeof(PlayerMovement), "Update")]
    public class Hook_PlayerMovement_Update
    {
        // check for suicide even if player is in pause menu
        public static bool Prefix(PlayerMovement __instance)
        {
            if (PlaytimeLogic.AnyMenuOpen && !PlaytimeLogic.paused)
            {
                // inventory open: no looking around / shooting, and stop walking with the last pressed keys
                StopMovementInput(__instance);
            }
            else if (!PlaytimeLogic.paused)
                return true;
            if (__instance.transform.position.y < -200f)
                __instance.KillPlayer();
            return false;
        }

        private static readonly System.Reflection.FieldInfo fX = AccessTools.Field(typeof(PlayerMovement), "x");
        private static readonly System.Reflection.FieldInfo fY = AccessTools.Field(typeof(PlayerMovement), "y");
        private static readonly System.Reflection.FieldInfo fJumping = AccessTools.Field(typeof(PlayerMovement), "jumping");
        private static void StopMovementInput(PlayerMovement pm)
        {
            try
            {
                if (fX != null && fX.FieldType == typeof(float)) fX.SetValue(pm, 0f);
                if (fY != null && fY.FieldType == typeof(float)) fY.SetValue(pm, 0f);
                if (fJumping != null && fJumping.FieldType == typeof(bool)) fJumping.SetValue(pm, false);
            }
            catch { }
        }
    }
    [HarmonyPatch(typeof(PlayerMovement), "KillPlayer")]
    public class Hook_PlayerMovement_KillPlayer
    {
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            _ = instructions; // make compiler happy
            /**
             * if(!PlaytimeLogic.suicided)
             * {
             *     ClientSend.Damage(NetworkManager.client.Id, 100); // suicide
             *     PlaytimeLogic.suicided = true;
             * }
             */
            var ret = generator.DefineLabel();
            return new[]
            {
                new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PlaytimeLogic), "suicided")),
                new CodeInstruction(OpCodes.Brtrue_S, ret), // if PlaytimeLogic.suicided -> ret

                // NetworkManager.client.Id
                new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(NetworkManager), "client")),
                new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(Client), "get_Id")),
                // 100
                new CodeInstruction(OpCodes.Ldc_I4_S, 100),
                // ClientSend.Damage(NetworkManager.client.Id, 100)
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ClientSend), "Damage")),
                // PlaytimeLogic.suicided = true
                new CodeInstruction(OpCodes.Ldc_I4_1),
                new CodeInstruction(OpCodes.Stsfld, AccessTools.Field(typeof(PlaytimeLogic), "suicided")),

                new CodeInstruction(OpCodes.Ret).WithLabels(ret)
            };
        }
    }

    // these functions are not complete replacements, instead they are a toggle so we keep them as is
    [HarmonyPatch(typeof(PlayerMovement))]
    public static class CrouchFixes
    {
        public static bool Enabled = true;
        static bool crouching = false;
        public static void Reset()
        {
            Enabled = true;
            crouching = false;
        }
        [HarmonyPatch("StartCrouch")]
        [HarmonyPrefix]
        public static bool StartCrouch()
        {
            if (!MovementRules.AllowSlide) return false; // server disabled sliding
            if (!Enabled) return true;
            if (crouching) return false;
            crouching = true;
            return true;
        }

        [HarmonyPatch("StopCrouch")]
        [HarmonyPrefix]
        public static bool StopCrouch()
        {
            if (!Enabled) return true;
            if (!crouching) return false;
            crouching = false;
            return true;
        }

        [HarmonyPatch("MyInput")]
        [HarmonyPostfix]
        public static void MyInput(PlayerMovement __instance)
        {
            if (!MovementRules.AllowSlide)
                __instance.crouching = false; // no crouch state = no slide physics, even with crouch fixes off
            if (Enabled)
            {
                if (crouching && !__instance.crouching) // desync between crouch action and state
                    __instance.StopCrouch();
                __instance.crouching = crouching;
            }
            HealStuckCrouch(__instance);
        }

        // ---- stuck crouch: body still squashed to crouch size while we're not crouching ----
        // Karlson crouches by squashing the player's body. If our crouch flag ever says "standing" while the body is still squashed,
        // StopCrouch is blocked forever (the flag says there's nothing to stop) and the player stays small with a low camera,
        // which other players see as a shrunk player. Whatever knocks them out of sync, put the body back.
        private static Vector3 standingScale = Vector3.zero;
        private static bool loggedHeal = false;

        /// <summary>Called when the player spawns, before anyone can crouch.</summary>
        public static void RememberStandingScale(PlayerMovement pm)
        {
            standingScale = pm.transform.localScale;
            crouching = false; // a fresh body is never crouched
        }

        private static void HealStuckCrouch(PlayerMovement pm)
        {
            if (standingScale == Vector3.zero || pm.dead) return;
            if (IsCrouching()) return; // really crouching, the squash is supposed to be there
            Vector3 cur = pm.transform.localScale;
            if ((cur - standingScale).sqrMagnitude < 0.0001f) return;
            // lift by what the squash took off, the same way Karlson's StopCrouch does, so we don't end up in the floor
            float lift = standingScale.y - cur.y;
            pm.transform.localScale = standingScale;
            if (lift > 0f) pm.transform.position += Vector3.up * lift;
            if (!loggedHeal)
            {
                loggedHeal = true;
                KMP_Console.Log($"[Crouch] body was stuck crouched (scale {cur} instead of {standingScale}), fixed it");
            }
        }

        public static bool IsCrouching()
        {
            if (Enabled) return crouching;
            return PlayerMovement.Instance.IsCrouching();
        }
    }

    [HarmonyPatch(typeof(Milk), "Update")]
    public class Hook_Milk_Update
    {
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            // replace base.transform.Rotate(axis, 0.5f)
            //    with base.transform.Rotate(axis, Time.deltaTime * 200)
            var codeInstructions = instructions.ToList();
            codeInstructions.RemoveAt(12); // ldc.r4 0.5
            codeInstructions.InsertRange(12, new[]
            {
                // Time.deltaTime * 200
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Time), "get_deltaTime")),
                new CodeInstruction(OpCodes.Ldc_R4, 200.0f),
                new CodeInstruction(OpCodes.Mul)
            });
            return codeInstructions;
        }
    }

    // Riptide Fix
    [HarmonyPatch(typeof(Peer), "FindMessageHandlers")]
    public class Hook_Peer_FindMessageHandlers
    {
        // we keep this as prefix since it's only called once so there is no performance gain here
        public static bool Prefix(ref MethodInfo[] __result)
        {
            __result = Assembly.GetExecutingAssembly().GetTypes().SelectMany(x => x.GetMethods()).Where(m => m.GetCustomAttributes(typeof(MessageHandlerAttribute), false).Length > 0).ToArray();
            return false;
        }
    }

    [HarmonyPatch(typeof(Milk), "OnTriggerEnter")]
    public class Hook_Milk_OnTriggerEnter
    {
        public static void fn(Milk instance, Collider other)
        {
            if (other.gameObject.layer == LayerMask.NameToLayer("Player"))
            {
                var data = instance.GetComponent<KMP_PropData>();
                if (!data || !data.annouce) return;
                ClientSend.Pickup(data.id);
            }
        }
        // here we forward the call to our native function since it's easier than writing il code for it.
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            _ = instructions; // make compiler happy
            return new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Hook_Milk_OnTriggerEnter), "fn")),
                new CodeInstruction(OpCodes.Ret)
            };
        }
    }

    /// <summary>Movement restrictions set by the server (gamerules AllowSlide / AllowJump).</summary>
    public static class MovementRules
    {
        public static bool AllowSlide { get; private set; } = true;
        public static bool AllowJump = true;
        /// <summary>False if an admin disabled the U inventory menu (gamerule Inventory).</summary>
        public static bool AllowInventory { get; private set; } = true;
        /// <summary>Laser guns (gamerule Lasers): no spread, no recoil, shotguns excluded. Off on servers that don't send it.</summary>
        public static bool Lasers = false;

        public static void Reset()
        {
            SetAllowSlide(true);
            AllowJump = true;
            AllowInventory = true;
            Lasers = false;
            KMP_Console.RemoteAvailable = false;
            PlayerColors.Reset();
            AdminMenu.Reset();
        }

        public static void SetAllowInventory(bool allow)
        {
            AllowInventory = allow;
            if (!allow && Inventory.MenuOpen) Inventory.CloseMenu();
        }

        public static void SetAllowSlide(bool allow)
        {
            AllowSlide = allow;
            // stand up if we're currently crouching/sliding
            if (!allow && PlayerMovement.Instance && PlayerMovement.Instance.crouching)
                PlayerMovement.Instance.StopCrouch();
        }
    }

    /// <summary>
    /// Spawn points for original Karlson levels, filled in when the level loads.
    /// Used when the server sends the AutoSpawn marker instead of a real position.
    /// </summary>
    public static class LevelSpawns
    {
        private static readonly List<Vector3> points = new List<Vector3>();

        public static void Set(List<Vector3> spawns)
        {
            points.Clear();
            points.AddRange(spawns);
            sharedSeed = -1;
        }

        // ---- the level's own start point (Tag spawns everyone there) ----
        private static Vector3? levelStart;
        public static void SetStart(Vector3 p) => levelStart = p;
        public static void ClearStart() => levelStart = null;
        public static Vector3 Start() => levelStart ?? (points.Count > 0 ? points[0] : Pick());

        // ---- shared random points (Tag): every client builds the same list from the server's seed ----
        private static int sharedSeed = -1;
        private static readonly List<Vector3> shared = new List<Vector3>();
        private static System.Random sharedRng;
        private static Vector3[] navVerts;
        private static int[] navTris;
        private static float[] navArea; // running total of triangle areas, to pick triangles fairly by size

        /// <summary>
        /// Random point number [index] on the level, the same on every client for the same seed.
        /// Uses the level's nav mesh (the floor the enemies walked on), so points are spread over the whole map.
        /// Without a nav mesh it falls back to the level start + old enemy spots, shuffled with the seed.
        /// </summary>
        public static Vector3 PickShared(int seed, int index)
        {
            index = Mathf.Clamp(index, 0, 500);
            try
            {
                if (seed != sharedSeed)
                {
                    sharedSeed = seed;
                    shared.Clear();
                    sharedRng = new System.Random(seed);
                    var tri = UnityEngine.AI.NavMesh.CalculateTriangulation();
                    navVerts = tri.vertices;
                    navTris = tri.indices;
                    navArea = null;
                    if (navTris != null && navTris.Length >= 3)
                    {
                        navArea = new float[navTris.Length / 3];
                        float total = 0f;
                        for (int i = 0; i < navArea.Length; i++)
                        {
                            Vector3 a = navVerts[navTris[i * 3]], b = navVerts[navTris[i * 3 + 1]], c = navVerts[navTris[i * 3 + 2]];
                            if (a.y > -150f) total += Vector3.Cross(b - a, c - a).magnitude * 0.5f; // ignore anything near the kill plane
                            navArea[i] = total;
                        }
                        if (total <= 0.01f) navArea = null;
                    }
                }
                if (navArea != null)
                {
                    while (shared.Count <= index)
                        shared.Add(NextNavPoint());
                    return shared[index];
                }
            }
            catch (Exception e)
            {
                KMP_Console.Log("[Spawn] nav mesh points failed: " + e.Message);
            }
            if (points.Count == 0) return Pick();
            // fallback: known spots in a fixed order, shuffled with the seed
            var list = points.OrderBy(p => p.x).ThenBy(p => p.y).ThenBy(p => p.z).ToList();
            var rng = new System.Random(seed);
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                var t = list[i]; list[i] = list[j]; list[j] = t;
            }
            return list[index % list.Count];
        }

        private static Vector3 NextNavPoint()
        {
            float total = navArea[navArea.Length - 1];
            Vector3 best = Vector3.zero;
            float bestDist = -1f;
            // try a few times to keep a gap from the points already handed out
            for (int attempt = 0; attempt < 30; attempt++)
            {
                float r = (float)sharedRng.NextDouble() * total;
                int lo = 0, hi = navArea.Length - 1;
                while (lo < hi)
                {
                    int mid = (lo + hi) / 2;
                    if (navArea[mid] < r) lo = mid + 1; else hi = mid;
                }
                Vector3 a = navVerts[navTris[lo * 3]], b = navVerts[navTris[lo * 3 + 1]], c = navVerts[navTris[lo * 3 + 2]];
                float r1 = Mathf.Sqrt((float)sharedRng.NextDouble()), r2 = (float)sharedRng.NextDouble();
                Vector3 p = (1f - r1) * a + r1 * (1f - r2) * b + r1 * r2 * c + Vector3.up * 1.5f;
                float d = shared.Count == 0 ? float.MaxValue : shared.Min(s => (s - p).sqrMagnitude);
                if (d > bestDist) { bestDist = d; best = p; }
                if (d >= 8f * 8f) break;
            }
            return best;
        }

        /// <summary>Pick a spawn point, preferring ones far away from other players.</summary>
        public static Vector3 Pick()
        {
            if (points.Count == 0)
                return PlayerMovement.Instance ? PlayerMovement.Instance.transform.position : Vector3.zero;
            if (points.Count == 1) return points[0];

            var others = PlaytimeLogic.players.Where(x => x.player != null).Select(x => x.player.transform.position).ToList();
            if (others.Count == 0) return points[UnityEngine.Random.Range(0, points.Count)];

            // rank by distance to the closest other player, then pick randomly from the best few
            var ranked = points
                .Select(p => (p, d: others.Min(o => (o - p).sqrMagnitude)))
                .OrderByDescending(x => x.d)
                .Take(Mathf.Max(1, Mathf.Min(3, points.Count / 2)))
                .ToList();
            return ranked[UnityEngine.Random.Range(0, ranked.Count)].p;
        }
    }

    /// <summary>
    /// Patches for game methods we can't reference directly by name at compile time.
    /// Applied by hand: if a method isn't found, only that feature is disabled instead of the whole mod failing to load.
    /// </summary>
    public static class SafePatches
    {
        public static void Apply(Harmony harmony)
        {
            TryPatch(harmony, typeof(PlayerMovement), "Jump", prefix: nameof(Jump_Prefix));
            TryPatch(harmony, typeof(PlayerMovement), "Look", prefix: nameof(Look_Prefix), postfix: nameof(Look_Postfix));
        }

        private static void TryPatch(Harmony harmony, Type type, string method, string prefix = null, string postfix = null)
        {
            try
            {
                var original = AccessTools.Method(type, method);
                if (original == null)
                {
                    KMP_Console.Log($"[Harmony] {type.Name}.{method} not found, related feature disabled");
                    return;
                }
                harmony.Patch(original,
                    prefix != null ? new HarmonyMethod(typeof(SafePatches), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(SafePatches), postfix) : null);
            }
            catch (Exception e)
            {
                KMP_Console.Log($"[Harmony] Failed to patch {type.Name}.{method}: {e}");
            }
        }

        // ---- no jumping ----
        public static bool Jump_Prefix() => MovementRules.AllowJump && !TagMode.Frozen;

        // ---- lower sensitivity while aiming ----
        private static readonly System.Reflection.FieldInfo xRotationField = GetFloatField("xRotation");
        private static System.Reflection.FieldInfo GetFloatField(string name)
        {
            var f = AccessTools.Field(typeof(PlayerMovement), name);
            return f != null && f.FieldType == typeof(float) ? f : null;
        }
        private static bool lookScaled;
        private static Quaternion camBefore;
        private static float pitchBefore;

        public static void Look_Prefix(PlayerMovement __instance)
        {
            ApplyKick(__instance);
            lookScaled = Inventory.SensMultiplier < 0.999f && __instance.playerCam != null;
            if (!lookScaled) return;
            camBefore = __instance.playerCam.transform.localRotation;
            if (xRotationField != null)
                pitchBefore = (float)xRotationField.GetValue(__instance);
        }

        // ---- recoil view kick (sniper while moving) ----
        private static void ApplyKick(PlayerMovement pm)
        {
            Inventory.ConsumeKick(Time.deltaTime, out float pitch, out float yaw);
            if ((pitch == 0f && yaw == 0f) || pm.playerCam == null) return;
            Vector3 cam = pm.playerCam.transform.localRotation.eulerAngles;
            if (xRotationField != null)
            {
                // the game rebuilds the camera pitch from this field in Look, so kick it there (up = negative)
                float xr = (float)xRotationField.GetValue(pm);
                xRotationField.SetValue(pm, Mathf.Clamp(xr - pitch, -90f, 90f));
            }
            else
                cam.x -= pitch;
            // yaw is read back from the camera each Look, so rotating the camera is enough
            pm.playerCam.transform.localRotation = Quaternion.Euler(cam.x, cam.y + yaw, cam.z);
        }

        public static void Look_Postfix(PlayerMovement __instance)
        {
            if (!lookScaled) return;
            float mul = Inventory.SensMultiplier;
            Vector3 before = camBefore.eulerAngles, after = __instance.playerCam.transform.localRotation.eulerAngles;
            // scale this frame's yaw change
            float yaw = before.y + Mathf.DeltaAngle(before.y, after.y) * mul;
            float pitch = after.x;
            if (xRotationField != null)
            {
                // the game keeps pitch in a field, scale that too so it doesn't snap back next frame
                float newPitch = (float)xRotationField.GetValue(__instance);
                pitch = Mathf.Clamp(pitchBefore + (newPitch - pitchBefore) * mul, -90f, 90f);
                xRotationField.SetValue(__instance, pitch);
            }
            __instance.playerCam.transform.localRotation = Quaternion.Euler(pitch, yaw, after.z);
            __instance.orientation.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }
}
