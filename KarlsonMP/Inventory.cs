using Audio;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace KarlsonMP
{
    public class Inventory
    {
        public class Weapon
        {
            public Weapon(GameObject importObject, Vector3 localScale, Vector3 meshRotation, Vector3 gunTip, Vector3 viewOffset, string soundName, float recoil, float attackSpeed, int magazine, int bulletCount, float spread, float cooldown, float boostRecoil, float maxDamage, float damageDropoff, float damageScaleByDist)
            {
                WeaponObject = WeaponLib.MakeGun(importObject.GetComponent<MeshFilter>().mesh, importObject.GetComponent<MeshRenderer>().materials, localScale, meshRotation, gunTip, recoil, attackSpeed);
                WeaponObject.SetActive(false);
                DesiredPos = viewOffset;
                SoundName = soundName;

                MaxMagazine = magazine;
                BulletCount = bulletCount;
                Spread = spread;
                Cooldown = cooldown;
                BoostRecoil = boostRecoil;
                MaxDamage = maxDamage;
                DamageDropoff = damageDropoff;
                DamageScaleByDist = damageScaleByDist;

                Magazine = MaxMagazine;
            }
            // the real Karlson grappler: no ammo, the game's own Grappler script does the work
            public Weapon(GameObject grappler, Vector3 viewOffset, float cooldown)
            {
                WeaponObject = grappler;
                WeaponObject.SetActive(false);
                DesiredPos = viewOffset;
                SoundName = "";
                Cooldown = cooldown;
                Kind = KindGrapple;
            }
            // a real Karlson weapon that fires the game's own projectile (the boomer)
            public Weapon(GameObject gameWeapon, Vector3 viewOffset, string soundName, int magazine, float cooldown, float maxDamage, float blastRadius)
            {
                WeaponObject = gameWeapon;
                WeaponObject.SetActive(false);
                DesiredPos = viewOffset;
                SoundName = soundName;
                MaxMagazine = magazine;
                BulletCount = 1;
                Cooldown = cooldown;
                MaxDamage = maxDamage;
                BlastRadius = blastRadius;
                Magazine = MaxMagazine;
                Kind = KindExplosive;
                UsesGameProjectile = true;
                var rw = gameWeapon.GetComponent<RangedWeapon>();
                GameAccuracy = rw != null ? rw.accuracy : 0f;
            }
            public readonly float GameAccuracy; // the game boomer's own spread, put back when lasers are off
            public readonly bool UsesGameProjectile = false;
            public GameObject WeaponObject;
            public readonly string SoundName;
            public readonly Vector3 DesiredPos;
            public readonly int MaxMagazine, BulletCount;
            public readonly float Spread, Cooldown, BoostRecoil, MaxDamage, DamageDropoff, DamageScaleByDist;
            public int Magazine;
            public float ReloadTime = 0f;
            public string DisplayName = "Gun"; // shown in the hotbar and sent with damage for the kill feed
            public float AimFov = 0f; // camera FOV while aiming, 0 = default (75% of normal FOV)
            public float AimSpreadMul = 0.5f; // spread multiplier while aiming
            public string Kind = KindGun; // gun / explosive / grapple
            public float MoveRecoil = 0f; // degrees of view kick per shot while moving or in the air
            public float BlastRadius = 0f; // explosive only
            // what other players need to draw this gun in our hand
            public string Model = "pistol";
            public Vector3 LocalScale = Vector3.one, MeshRotation = Vector3.zero;
            public Vector3 HandOffset = Vector3.zero; // meters, in the holder's body directions: x = right, y = up, z = forward
            public float HandScale = 1f;

            public bool IsGrapple => Kind == KindGrapple;
            public bool IsExplosive => Kind == KindExplosive;
        }

        public const string KindGun = "gun", KindExplosive = "explosive", KindGrapple = "grapple";

        public static string GetDisplayName(string model)
        {
            switch (model)
            {
                case "ak47": return "AK-47";
                case "deagle": return "Deagle";
                case "shotty": return "Shotgun";
                case "pistol": return "Pistol";
                case "uzi": return "Uzi";
                case "shotgun": return "Pump Shotgun";
                case "grappler": return "Grappler";
                case "boomer": return "Boomer";
                default: return model;
            }
        }
        // every weapon we own (hotbar + inventory)
        static List<Weapon> weapons = null;
        // the 5 weapons you can actually switch to, null = empty slot
        public const int HotbarSize = 5;
        static readonly Weapon[] hotbar = new Weapon[HotbarSize];

        public static Color selfBulletColor = Color.blue;

        /// <summary>Laser guns (server gamerule Lasers): perfectly straight shots, no recoil. Shotguns (more than one pellet) stay normal.</summary>
        public static bool LaserAim(Weapon w) => MovementRules.Lasers && w != null && w.BulletCount <= 1;

        public static void LoadAssets(AssetBundle bundle)
        {
            deagle = bundle.LoadAsset<GameObject>("assets/karlsonmp/models/deag.fbx");
            ak47 = bundle.LoadAsset<GameObject>("assets/karlsonmp/models/ak.fbx");
            shotgun = bundle.LoadAsset<GameObject>("assets/karlsonmp/models/shotty.fbx");
        }

        private static GameObject deagle, ak47, shotgun;
        public static bool ShowDamage = true, gamerule_ShowDamage = true;
        /// <returns>true = let the game's own SpawnProjectile run (real Karlson boomer rocket)</returns>
        public static bool Shoot(Transform ___guntip)
        {
            if (weapons == null || weapons.Count == 0) return false;
            if (MenuOpen) return false;
            Weapon w = weapons[CurrentWeapon];
            if (w.IsGrapple) return false; // grappler shoots itself, never through RangedWeapon
            if (CurrentWeaponCooldown > 0) return false; // weapon switch use cooldown
            if (w.ReloadTime > 0) return false; // currently reloading
            if (w.UsesGameProjectile)
                return ShootGameProjectile(w);
            if (w.Magazine > 0)
            {
                // virtual shoot (the gun model's kick, lasers don't kick)
                if (!LaserAim(w)) Gun.Instance.Shoot();
                KMP_AudioManager.PlaySound(w.SoundName, 0.15f);
                // atm i don't know more abt this.. will need to reverse this code a bit more
                Vector3 vector = ___guntip.position - ___guntip.transform.right / 4f;
                UnityEngine.Object.Instantiate(PrefabManager.Instance.muzzle, vector, Quaternion.identity);
                Dictionary<ushort, float> damage = new Dictionary<ushort, float>();
                if (w.IsExplosive)
                    ShootExplosive(___guntip, damage);
                else
                {
                    ushort victim;
                    float dmg;
                    for (int _ = 0; _ < w.BulletCount; _++)
                    {
                        (victim, dmg) = TraceBullet(___guntip);
                        if (dmg == 0f) continue;
                        if (!damage.ContainsKey(victim))
                            damage.Add(victim, 0f);
                        damage[victim] += dmg;
                    }
                }

                w.Magazine--;
                ApplyMoveRecoil(w);

                if (damage.Count > 0)
                    Hitmarker();

                // send damage report
                foreach (var x in damage)
                {
                    ClientSend.DamageWithWeapon(x.Key, (int)Mathf.Floor(x.Value + 0.5f), w.DisplayName);
                    if (ShowDamage && gamerule_ShowDamage)
                        KillFeedGUI.DamageReport(((int)Mathf.Floor(x.Value + 0.5f)).ToString());
                }
            }
            StartReloadIfEmpty(w);
            return false;
        }

        private static void StartReloadIfEmpty(Weapon w)
        {
            if (w.Magazine == 0)
            {
                w.ReloadTime = MaxReloadTime;
                // 0.1s delay, to enjoy deagle sound
                KMP_AudioManager.PlaySoundDelayed("reload", 0.10f, 0.08f);
            }
        }

        // ---- the real Karlson boomer: the game spawns its own rocket (gravity, explosion, knockback),
        //      we only count ammo and deal damage to other players where it blows up ----
        public static Weapon rocketShooter; // read by KmpRocket.Awake, which runs inside the game's SpawnProjectile
        private static bool ShootGameProjectile(Weapon w)
        {
            if (w.Magazine <= 0) { StartReloadIfEmpty(w); return false; }
            w.Magazine--;
            KMP_AudioManager.PlaySound(w.SoundName, 0.15f);
            ApplyMoveRecoil(w);
            // lasers: the rocket flies exactly where you aim (its physics, explosion and push stay the same)
            var rw = w.WeaponObject != null ? w.WeaponObject.GetComponent<RangedWeapon>() : null;
            if (rw != null) rw.accuracy = LaserAim(w) ? 0f : w.GameAccuracy;
            rocketShooter = w;
            // reload kicks in after the game has spawned the rocket
            if (w.Magazine == 0)
                Loader.monoHooks.StartCoroutine(ReloadNextFrame(w));
            return true;
        }
        private static System.Collections.IEnumerator ReloadNextFrame(Weapon w)
        {
            yield return null;
            StartReloadIfEmpty(w);
        }

        /// <summary>Called by KmpRocket when one of our rockets blows up.</summary>
        public static void RocketExploded(Vector3 center, ushort? directHit, float maxDamage, float radius, string weaponName)
        {
            radius = Mathf.Clamp(radius, 0.5f, 20f);
            ClientSend.Explosion(center, radius); // others see an explosion, we already see the game's own
            var damage = new Dictionary<ushort, float>();
            SplashDamage(center, radius, maxDamage, directHit, damage);
            if (damage.Count > 0) Hitmarker();
            foreach (var x in damage)
            {
                ClientSend.DamageWithWeapon(x.Key, (int)Mathf.Floor(x.Value + 0.5f), weaponName);
                if (ShowDamage && gamerule_ShowDamage)
                    KillFeedGUI.DamageReport(((int)Mathf.Floor(x.Value + 0.5f)).ToString());
            }
        }

        // direct hit = full damage, everyone else in range takes less the further away they are, walls block it
        private static void SplashDamage(Vector3 center, float radius, float maxDamage, ushort? directHit, Dictionary<ushort, float> damage)
        {
            if (directHit.HasValue)
                damage[directHit.Value] = maxDamage;
            LayerMask walls = (1 << 9) | (1 << 10);
            foreach (var p in PlaytimeLogic.players)
            {
                if (p == null || p.player == null || p.playerCollider == null) continue;
                if (directHit.HasValue && p.id == directHit.Value) continue;
                Vector3 target = p.playerCollider.transform.position;
                float dist = Vector3.Distance(center, target);
                if (dist > radius) continue;
                if (Physics.Linecast(center, target, walls)) continue;
                float dmg = maxDamage * (1f - dist / radius);
                if (dmg < 1f) continue;
                damage[p.id] = dmg;
            }
        }

        // swap the boomer's projectile for our own copy of it that has a KmpRocket tracker on it
        private static readonly Dictionary<GameObject, GameObject> rocketCopies = new Dictionary<GameObject, GameObject>();
        private static bool PrepareGameRocket(GameObject boomer)
        {
            var rw = boomer.GetComponent<RangedWeapon>();
            if (rw == null) return false;
            System.Reflection.FieldInfo field = null;
            for (Type t = rw.GetType(); t != null && field == null; t = t.BaseType)
                foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (f.FieldType != typeof(GameObject)) continue;
                    string n = f.Name.ToLowerInvariant();
                    if ((n.Contains("projectile") || n.Contains("bullet")) && f.GetValue(rw) as GameObject != null) { field = f; break; }
                }
            if (field == null)
            {
                KMP_Console.Log("[Boomer] couldn't find the boomer's projectile, falling back to the hitscan boomer");
                return false;
            }
            var prefab = (GameObject)field.GetValue(rw);
            if (!rocketCopies.TryGetValue(prefab, out var copy) || copy == null)
            {
                // copy it under an inactive parent so it doesn't wake up (or fly off) while we add our tracker
                var holder = new GameObject("KMP Rocket Prefab");
                holder.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(holder);
                copy = UnityEngine.Object.Instantiate(prefab, holder.transform);
                copy.name = prefab.name;
                copy.AddComponent<KmpRocket>();
                rocketCopies[prefab] = copy;
            }
            field.SetValue(rw, copy);
            return true;
        }

        // ---- recoil while moving (sniper etc.) ----
        private static float kickPitchLeft = 0f, kickYawLeft = 0f;
        private const float KickTime = 0.08f; // seconds the kick is spread over
        private static float kickPitchRate = 0f, kickYawRate = 0f;

        /// <summary>true if the player isn't standing still (walking, sliding, flying through the air)</summary>
        public static bool PlayerMoving()
        {
            if (!PlayerMovement.Instance) return false;
            var rb = PlayerMovement.Instance.GetRb();
            return rb != null && rb.velocity.magnitude > 1f;
        }

        private static void ApplyMoveRecoil(Weapon w)
        {
            if (w.MoveRecoil <= 0f || !PlayerMoving() || LaserAim(w)) return;
            kickPitchLeft += w.MoveRecoil;
            kickYawLeft += UnityEngine.Random.Range(-0.4f, 0.4f) * w.MoveRecoil;
            kickPitchRate = kickPitchLeft / KickTime;
            kickYawRate = Mathf.Abs(kickYawLeft) / KickTime;
        }

        /// <summary>How much view kick to apply this frame (degrees up, degrees right). Used by the PlayerMovement.Look hook.</summary>
        public static void ConsumeKick(float dt, out float pitch, out float yaw)
        {
            pitch = Mathf.Min(kickPitchLeft, kickPitchRate * dt);
            kickPitchLeft -= pitch;
            float y = Mathf.Min(Mathf.Abs(kickYawLeft), kickYawRate * dt);
            yaw = Mathf.Sign(kickYawLeft) * y;
            kickYawLeft -= yaw;
            if (kickPitchLeft < 0.001f) kickPitchLeft = 0f;
            if (Mathf.Abs(kickYawLeft) < 0.001f) kickYawLeft = 0f;
        }

        public static bool EnableHitmarker = true;

        private static void Hitmarker()
        {
            KMP_AudioManager.PlaySound("hitmarker", 0.15f);
            if (!EnableHitmarker) return;
            GameObject crosshair = GameObject.Find("Managers (1)/UI/Game/Crosshair");
            GameObject hitmarker = UnityEngine.Object.Instantiate(crosshair);
            hitmarker.transform.SetParent(crosshair.transform.parent);
            hitmarker.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);
            hitmarker.transform.localPosition = Vector3.zero;
            hitmarker.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            // original crosshair settings for hitmarker
            for (int i = 0; i < 4; ++i)
            {
                hitmarker.transform.GetChild(i).localScale = new Vector3(0.0406f, 0.015f, 0.0336f);
                if (i <= 1)
                    hitmarker.transform.GetChild(i).localPosition = new Vector3((2 * i - 1) * 4.0635f, 0f, 0f);
                else
                    hitmarker.transform.GetChild(i).localPosition = new Vector3(0f, (2 * (2 - i) + 1) * 4.0635f, 0f);
            }
            System.Collections.IEnumerator fadeHitmarker()
            {
                var imgs = hitmarker.GetComponentsInChildren<Image>();
                for (int i = 1; i <= 20; ++i)
                {
                    yield return new WaitForSeconds(0.01f);
                    foreach (var x in imgs)
                        x.color = new Color(1f, 1f, 1f, 1f - i / 20f);
                }
                UnityEngine.Object.Destroy(hitmarker);
            }
            Loader.monoHooks.StartCoroutine(fadeHitmarker());
        }

        private static (ushort, float) TraceBullet(Transform ___guntip)
        {
            ushort victim = 0;
            float damage = 0f;
            bool laser = LaserAim(weapons[CurrentWeapon]);
            if (!laser)
                PlayerMovement.Instance.GetRb().AddForce(weapons[CurrentWeapon].WeaponObject.transform.right * weapons[CurrentWeapon].BoostRecoil, ForceMode.Impulse);
            // cast ray
            Vector3 gunTip = PlayerMovement.Instance.transform.Find("Head").position;
            // Player Collider, Ground, Object, Player Capsule Collider
            LayerMask hittable = (1 << 12) | (1 << 9) | (1 << 10) | (1 << 8);
            PlayerMovement.Instance.gameObject.layer = 13; // change layer to not hit our capsule
            float spread = laser ? 0f : weapons[CurrentWeapon].Spread;
            if (aimBlend >= 0.99f) spread *= weapons[CurrentWeapon].AimSpreadMul; // fully aimed in = tighter spread
            Vector3 vSpread = new Vector3(UnityEngine.Random.Range(-spread, spread), UnityEngine.Random.Range(-spread, spread), UnityEngine.Random.Range(-spread, spread));
            if (Physics.Raycast(Camera.main.transform.position, Camera.main.transform.forward + vSpread, out RaycastHit hitInfo, 200f, hittable))
            {
                var hitPoint = hitInfo.point;
                BulletRenderer.DrawBullet(___guntip.position, hitPoint, selfBulletColor);
                ClientSend.Shoot(gunTip, hitPoint);
                if (hitInfo.transform.gameObject.GetComponent<GameObjectToPlayerId>() != null)
                {
                    float distance = hitInfo.distance;
                    if (weapons[CurrentWeapon].DamageDropoff == 0 || distance <= weapons[CurrentWeapon].DamageDropoff)
                    {
                        // calculate damage
                        damage = weapons[CurrentWeapon].MaxDamage - weapons[CurrentWeapon].DamageScaleByDist * distance;
                        if (damage < 0) damage = 0f; // dropoff not acounted by weapon specs
                        victim = hitInfo.transform.gameObject.GetComponent<GameObjectToPlayerId>().id;
                    }
                }
            }
            else
            {
                // fake bullet ray
                Vector3 hitPoint = Camera.main.transform.position + (Camera.main.transform.forward + vSpread) * 200f;
                BulletRenderer.DrawBullet(___guntip.position, hitPoint, selfBulletColor);
                ClientSend.Shoot(gunTip, hitPoint);
            }
            PlayerMovement.Instance.gameObject.layer = 8;
            return (victim, damage);
        }

        // ---- boomer: hitscan "rocket" that explodes where it lands ----
        // fallback boomer (only used if the real Karlson boomer couldn't be set up): instant explosion where you aim
        private static void ShootExplosive(Transform ___guntip, Dictionary<ushort, float> damage)
        {
            Weapon w = weapons[CurrentWeapon];
            Vector3 head = PlayerMovement.Instance.transform.Find("Head").position;
            LayerMask hittable = (1 << 12) | (1 << 9) | (1 << 10) | (1 << 8);
            PlayerMovement.Instance.gameObject.layer = 13;
            float spread = LaserAim(w) ? 0f : w.Spread;
            if (aimBlend >= 0.99f) spread *= w.AimSpreadMul;
            Vector3 vSpread = new Vector3(UnityEngine.Random.Range(-spread, spread), UnityEngine.Random.Range(-spread, spread), UnityEngine.Random.Range(-spread, spread));
            bool hit = Physics.Raycast(Camera.main.transform.position, Camera.main.transform.forward + vSpread, out RaycastHit hitInfo, 200f, hittable);
            PlayerMovement.Instance.gameObject.layer = 8;
            Vector3 point = hit ? hitInfo.point : Camera.main.transform.position + (Camera.main.transform.forward + vSpread) * 200f;
            BulletRenderer.DrawBullet(___guntip.position, point, selfBulletColor);
            ClientSend.Shoot(head, point);
            if (!hit) return; // flew off into the sky, nothing to blow up

            float radius = Mathf.Max(0.5f, w.BlastRadius);
            // pull the blast slightly out of the wall so the line of sight checks don't start inside geometry
            Vector3 center = point + hitInfo.normal * 0.2f;
            SpawnExplosion(center, radius);
            ClientSend.Explosion(center, radius);

            var direct = hitInfo.transform.gameObject.GetComponent<GameObjectToPlayerId>();
            SplashDamage(center, radius, w.MaxDamage, direct != null ? direct.id : (ushort?)null, damage);
            LayerMask walls = (1 << 9) | (1 << 10);

            // rocket jump: push ourselves away (no self damage, that's a feature)
            Vector3 self = PlayerMovement.Instance.transform.position;
            float selfDist = Vector3.Distance(center, self);
            if (selfDist < radius && !Physics.Linecast(center, self, walls))
            {
                Vector3 dir = (self - center).normalized;
                if (dir == Vector3.zero) dir = Vector3.up;
                PlayerMovement.Instance.GetRb().AddForce(dir * 30f * (1f - selfDist / radius), ForceMode.Impulse);
            }
        }

        private static Material explosionMat;
        /// <summary>Simple explosion visual: an orange ball that grows and fades. Also used for other players' boomer shots.</summary>
        public static void SpawnExplosion(Vector3 pos, float radius)
        {
            try
            {
                if (explosionMat == null)
                    explosionMat = new Material(Shader.Find("Sprites/Default"));
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                UnityEngine.Object.Destroy(ball.GetComponent<Collider>());
                ball.name = "KMP Explosion";
                ball.transform.position = pos;
                ball.transform.localScale = Vector3.zero;
                var mr = ball.GetComponent<MeshRenderer>();
                mr.material = explosionMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (PrefabManager.Instance != null && PrefabManager.Instance.bulletDestroy != null)
                    UnityEngine.Object.Instantiate(PrefabManager.Instance.bulletDestroy, pos, Quaternion.identity);
                if (PlayerMovement.Instance && Vector3.Distance(PlayerMovement.Instance.transform.position, pos) < 60f)
                    KMP_AudioManager.PlaySound("shotgun", 0.1f);
                System.Collections.IEnumerator grow()
                {
                    const float time = 0.35f;
                    for (float t = 0f; t < time; t += Time.deltaTime)
                    {
                        if (ball == null) yield break;
                        float k = t / time;
                        ball.transform.localScale = Vector3.one * (radius * 2f * Mathf.Sqrt(k));
                        mr.material.color = new Color(1f, Mathf.Lerp(0.8f, 0.2f, k), 0.1f, 0.85f * (1f - k));
                        yield return null;
                    }
                    if (ball != null) UnityEngine.Object.Destroy(ball);
                }
                Loader.monoHooks.StartCoroutine(grow());
            }
            catch (Exception e)
            {
                KMP_Console.Log("[Explosion] " + e.Message);
            }
        }

        public static void Init()
        {
            weapons = new List<Weapon>();
            for (int i = 0; i < HotbarSize; i++) hotbar[i] = null;
            MenuOpen = false;
            menuSelHotbar = -1;
            menuSelInv = null;
            kickPitchLeft = kickYawLeft = 0f;
            /*CurrentWeapon = 0;
            weapons.Add(new Weapon(ak47, new Vector3(50f, 50f, 2.5f), new Vector3(0f, 180f, 0f), new Vector3(-0.015f, -0f, 0f), Vector3.zero, "smg", 0.2f, 0.15f, 20, 1, 0.01f, 0.2f, 0, 40f, 0, 0.1f));
            weapons.Add(new Weapon(deagle, new Vector3(1.44f, 1.44f, 0.527f), new Vector3(-90f, 0f, 0f), new Vector3(-0.3f, -0.3f, 0f), new Vector3(0f, 0.2f, 0.2f), "pistol", 0.3f, 0.4f, 1, 1, 0, 0.7f, 0, 100f, 0, 0));
            weapons.Add(new Weapon(shotgun, new Vector3(40f, 50f, 2.5f), new Vector3(0f, 180f, 0f), Vector3.zero, new Vector3(0f, 0.2f, 0.2f), "shotgun", 0.5f, 1, 8, 6, 0.075f, 0.5f, 7f, 40f, 50f, 1f));

            weapons[0].WeaponObject.SetActive(true);
            PlayerMovement.Instance.ReflectionGet<DetectWeapons>("detectWeapons").ForcePickup(weapons[0].WeaponObject);*/
        }

        public static void GiveWeapon(string model, Vector3 localScale, Vector3 meshRotation, Vector3 gunTip, Vector3 viewOffset, string soundName, float recoil, float attackSpeed, int magazine, int bulletCount, float spread, float cooldown, float boostRecoil, float maxDamage, float damageDropoff, float damageScaleByDist)
            => GiveWeapon(model, localScale, meshRotation, gunTip, viewOffset, soundName, recoil, attackSpeed, magazine, bulletCount, spread, cooldown, boostRecoil, maxDamage, damageDropoff, damageScaleByDist, 0f, 0.5f, "");

        public static void GiveWeapon(string model, Vector3 localScale, Vector3 meshRotation, Vector3 gunTip, Vector3 viewOffset, string soundName, float recoil, float attackSpeed, int magazine, int bulletCount, float spread, float cooldown, float boostRecoil, float maxDamage, float damageDropoff, float damageScaleByDist, float aimFov, float aimSpreadMul, string displayName)
            => GiveWeapon(model, localScale, meshRotation, gunTip, viewOffset, soundName, recoil, attackSpeed, magazine, bulletCount, spread, cooldown, boostRecoil, maxDamage, damageDropoff, damageScaleByDist, aimFov, aimSpreadMul, displayName, "", 0f, 0f);

        public static void GiveWeapon(string model, Vector3 localScale, Vector3 meshRotation, Vector3 gunTip, Vector3 viewOffset, string soundName, float recoil, float attackSpeed, int magazine, int bulletCount, float spread, float cooldown, float boostRecoil, float maxDamage, float damageDropoff, float damageScaleByDist, float aimFov, float aimSpreadMul, string displayName, string kind, float moveRecoil, float blastRadius, Vector3 handOffset = default(Vector3), float handScale = 1f)
        {
            if (weapons == null) return;
            if (string.IsNullOrEmpty(kind))
                kind = model == "grappler" ? KindGrapple : KindGun; // old servers: a grappler model means the real grappler
            if (kind != KindGrapple && kind != KindExplosive) kind = KindGun;

            Weapon weapon;
            if (kind == KindGrapple)
            {
                if (KMP_PrefabManager.grappler == null) return;
                weapon = new Weapon(KMP_PrefabManager.NewGrappler(), viewOffset, cooldown)
                {
                    LocalScale = KMP_PrefabManager.grappler.transform.localScale,
                };
            }
            else if (kind == KindExplosive && model == "boomer" && TryMakeGameBoomer(viewOffset, soundName, magazine, cooldown, maxDamage, blastRadius, out Weapon gameBoomer))
            {
                weapon = gameBoomer;
            }
            else
            {
                GameObject importObj = GetImportObject(model);
                // TODO: custom server assets
                if (importObj == null) return;

                // Vector3.zero scale = "use the model as it is" (for the original Karlson guns, whose scale/tip we don't hardcode)
                if (localScale == Vector3.zero)
                {
                    localScale = importObj.transform.localScale;
                    if (gunTip == Vector3.zero && importObj.transform.childCount > 0)
                        gunTip = importObj.transform.GetChild(0).localPosition;
                }
                weapon = new Weapon(importObj, localScale, meshRotation, gunTip, viewOffset, soundName, recoil, attackSpeed, magazine, bulletCount, spread, cooldown, boostRecoil, maxDamage, damageDropoff, damageScaleByDist)
                {
                    Kind = kind,
                    LocalScale = localScale,
                    MeshRotation = meshRotation,
                };
            }
            weapon.Model = kind == KindGrapple ? "grappler" : model;
            weapon.DisplayName = string.IsNullOrEmpty(displayName) ? GetDisplayName(model) : displayName;
            weapon.AimFov = aimFov;
            weapon.AimSpreadMul = Mathf.Clamp01(aimSpreadMul);
            weapon.MoveRecoil = Mathf.Clamp(moveRecoil, 0f, 45f);
            weapon.BlastRadius = Mathf.Clamp(blastRadius, 0f, 20f);
            weapon.HandOffset = new Vector3(Mathf.Clamp(handOffset.x, -3f, 3f), Mathf.Clamp(handOffset.y, -3f, 3f), Mathf.Clamp(handOffset.z, -3f, 3f));
            weapon.HandScale = handScale > 0f ? Mathf.Clamp(handScale, 0.05f, 10f) : 1f;

            weapons.Add(weapon);
            AutoPlaceInHotbar(weapon);
            if (weapons.Count == 1)
            {
                // init weapons
                CurrentWeapon = 0;
                Equip(0);
            }
            EnsureHotbarWeaponHeld();
        }

        private static bool TryMakeGameBoomer(Vector3 viewOffset, string soundName, int magazine, float cooldown, float maxDamage, float blastRadius, out Weapon weapon)
        {
            weapon = null;
            if (KMP_PrefabManager.boomer == null) return false;
            GameObject boomer = KMP_PrefabManager.NewBoomer();
            if (!PrepareGameRocket(boomer))
            {
                UnityEngine.Object.Destroy(boomer);
                return false;
            }
            weapon = new Weapon(boomer, viewOffset, soundName, Mathf.Max(1, magazine), cooldown, maxDamage, blastRadius)
            {
                LocalScale = KMP_PrefabManager.boomer.transform.localScale,
            };
            return true;
        }

        public static GameObject GetImportObject(string model)
        {
            switch (model)
            {
                case "ak47": return ak47;
                case "deagle": return deagle;
                case "shotty": return shotgun;
                // default game assets
                case "pistol": return KMP_PrefabManager.pistol;
                case "uzi": return KMP_PrefabManager.ak47;
                case "shotgun": return KMP_PrefabManager.shotgun;
                case "grappler": return KMP_PrefabManager.grappler;
                case "boomer": return KMP_PrefabManager.boomer;
                default: return null;
            }
        }

        public static void RemoveWeapon(int idx)
        {
            if (weapons == null || idx < 0 || idx >= weapons.Count) return;
            Weapon w = weapons[idx];
            bool wasCurrent = idx == CurrentWeapon;
            if (wasCurrent) Unequip();
            for (int i = 0; i < HotbarSize; i++)
                if (hotbar[i] == w) hotbar[i] = null;
            if (menuSelInv == w) menuSelInv = null;
            DestroyWeapon(w);
            weapons.RemoveAt(idx);
            if (idx < CurrentWeapon) CurrentWeapon--;
            if (weapons.Count > 0)
            {
                if (wasCurrent)
                {
                    CurrentWeapon = 0;
                    Equip(0);
                }
                if (CurrentWeapon >= weapons.Count) CurrentWeapon = 0;
                EnsureHotbarWeaponHeld();
            }
            else
            {
                CurrentWeapon = 0;
                // de-init weapons
                PlayerMovement.Instance.detectWeapons.hasGun = false;
                PlayerMovement.Instance.detectWeapons.gun = null;
                PlayerMovement.Instance.detectWeapons.gunScript = null;
            }
        }

        private static void DestroyWeapon(Weapon w)
        {
            if (w.IsGrapple)
            {
                var g = w.WeaponObject != null ? w.WeaponObject.GetComponent<Grappler>() : null;
                if (g != null && g.aim != null) UnityEngine.Object.Destroy(g.aim);
            }
            if (w.WeaponObject != null)
                UnityEngine.Object.Destroy(w.WeaponObject);
        }

        // put down the current weapon (doesn't change CurrentWeapon)
        private static void Unequip()
        {
            Weapon w = weapons[CurrentWeapon];
            if (w.WeaponObject == null) return;
            Pickup pk = w.WeaponObject.GetComponent<Pickup>();
            if (pk != null)
            {
                pk.StopUse(); // also lets go of the grapple rope
                pk.readyToUse = true;
                pk.pickedUp = false;
            }
            w.WeaponObject.transform.parent = null;
            w.WeaponObject.layer = LayerMask.NameToLayer("Gun");
            RangedWeapon rw = w.WeaponObject.GetComponent<RangedWeapon>();
            if (rw != null)
                rw.CancelInvoke(); // cancel all active invokes, there is a bug here, produced by our system
            w.WeaponObject.SetActive(false);

            if (w.ReloadTime > 0)
                w.ReloadTime = 0; // we were reloading, so cancel
        }

        // pick up weapons[idx] and make it the current one
        private static void Equip(int idx)
        {
            CurrentWeapon = idx;
            Weapon w = weapons[idx];
            w.WeaponObject.SetActive(true);
            PlayerMovement.Instance.detectWeapons.ForcePickup(w.WeaponObject);
            // somewhat nice animation
            PlayerMovement.Instance.detectWeapons.desiredPos = w.DesiredPos;
            w.WeaponObject.transform.localPosition = w.DesiredPos;
            w.WeaponObject.transform.localRotation = Quaternion.Euler(0f, 90f, 179f);
            // switch cooldown
            CurrentWeaponCooldown = w.Cooldown;
            var pk = w.WeaponObject.GetComponent<Pickup>();
            if (pk != null) pk.StopUse();
            // let everyone else see what we're holding
            ClientSend.HeldWeapon(w.Model, w.LocalScale, w.MeshRotation, w.HandOffset, w.HandScale);
        }

        public static void SwitchWeapon(int idx)
        {
            if (weapons == null || idx < 0 || idx >= weapons.Count) return;
            KMP_AudioManager.PlaySound("reload", 0.08f);
            Unequip();
            Equip(idx);
        }

        // ---- hotbar ----
        private static int HotbarSlotOf(Weapon w)
        {
            for (int i = 0; i < HotbarSize; i++)
                if (hotbar[i] == w) return i;
            return -1;
        }
        private static int CurrentSlot => weapons == null || weapons.Count == 0 ? -1 : HotbarSlotOf(weapons[CurrentWeapon]);
        private static int HotbarCount() { int n = 0; foreach (var w in hotbar) if (w != null) n++; return n; }

        private static void SelectSlot(int slot)
        {
            if (slot < 0 || slot >= HotbarSize || hotbar[slot] == null) return;
            int idx = weapons.IndexOf(hotbar[slot]);
            if (idx >= 0 && idx != CurrentWeapon)
                SwitchWeapon(idx);
        }

        // step through the filled hotbar slots (dir = +1 / -1)
        private static void CycleSlot(int dir)
        {
            if (weapons == null || weapons.Count == 0 || HotbarCount() == 0) return;
            int slot = CurrentSlot;
            if (slot < 0) slot = dir > 0 ? -1 : HotbarSize;
            for (int n = 0; n < HotbarSize; n++)
            {
                slot = (slot + dir + HotbarSize) % HotbarSize;
                if (hotbar[slot] != null)
                {
                    SelectSlot(slot);
                    return;
                }
            }
        }

        public static void NextWeapon() { if (!MenuOpen) CycleSlot(1); }
        public static void PrevWeapon() { if (!MenuOpen) CycleSlot(-1); }

        // the hotbar is never empty while we own weapons, and we only ever hold a hotbar weapon
        private static void EnsureHotbarWeaponHeld()
        {
            if (weapons == null || weapons.Count == 0) return;
            if (HotbarCount() == 0)
            {
                hotbar[0] = weapons[CurrentWeapon];
                return;
            }
            if (CurrentSlot >= 0) return;
            for (int i = 0; i < HotbarSize; i++)
                if (hotbar[i] != null)
                {
                    SwitchWeapon(weapons.IndexOf(hotbar[i]));
                    return;
                }
        }

        // hotbar layout is remembered by weapon name in hotbar.txt (one line per slot, empty line = empty slot)
        private static string[] savedLayout = null;
        private static bool layoutLoaded = false;
        private static string LayoutPath => System.IO.Path.Combine(Loader.KMP_ROOT, "hotbar.txt");

        private static void LoadLayout()
        {
            layoutLoaded = true;
            savedLayout = null;
            try
            {
                if (!System.IO.File.Exists(LayoutPath)) return;
                var lines = System.IO.File.ReadAllLines(LayoutPath);
                savedLayout = new string[HotbarSize];
                for (int i = 0; i < HotbarSize; i++)
                    savedLayout[i] = i < lines.Length ? lines[i].Trim() : "";
            }
            catch (Exception e)
            {
                KMP_Console.Log("[Hotbar] couldn't read hotbar.txt: " + e.Message);
                savedLayout = null;
            }
        }

        private static void SaveLayout()
        {
            savedLayout = new string[HotbarSize];
            for (int i = 0; i < HotbarSize; i++)
                savedLayout[i] = hotbar[i] != null ? hotbar[i].DisplayName : "";
            try
            {
                System.IO.File.WriteAllLines(LayoutPath, savedLayout);
            }
            catch (Exception e)
            {
                KMP_Console.Log("[Hotbar] couldn't save hotbar.txt: " + e.Message);
            }
        }

        private static void AutoPlaceInHotbar(Weapon w)
        {
            if (!layoutLoaded) LoadLayout();
            if (savedLayout != null)
            {
                // saved layout: the weapon goes back to its slot, weapons you never put in the hotbar stay in the inventory
                for (int i = 0; i < HotbarSize; i++)
                    if (hotbar[i] == null && savedLayout[i] == w.DisplayName)
                    {
                        hotbar[i] = w;
                        return;
                    }
                return;
            }
            // nothing saved yet: the first 5 weapons the server gives us
            for (int i = 0; i < HotbarSize; i++)
                if (hotbar[i] == null)
                {
                    hotbar[i] = w;
                    return;
                }
        }

        public static void ReloadAll()
        {
            if (weapons == null) return;
            // remove old weapons
            foreach (var x in weapons)
                DestroyWeapon(x);
            weapons.Clear();
            for (int i = 0; i < HotbarSize; i++) hotbar[i] = null;
            menuSelInv = null;
            menuSelHotbar = -1;
            CurrentWeapon = 0;
            PlayerMovement.Instance.detectWeapons.hasGun = false;
            PlayerMovement.Instance.detectWeapons.gun = null;
            PlayerMovement.Instance.detectWeapons.gunScript = null;
        }

        // index into weapons
        private static int CurrentWeapon = 0;
        private static float CurrentWeaponCooldown = 0f;

        public static bool CanShoot => !MenuOpen && weapons != null && weapons.Count > 0 && CurrentWeaponCooldown == 0f && weapons[CurrentWeapon].ReloadTime == 0f;

        private static readonly float MaxReloadTime = 0.5f;

        // number row keys for the hotbar slots
        private static readonly KeyCode[] SlotKeys = new KeyCode[] {
            KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5,
        };

        private static void HandleWeaponSelectInput()
        {
            if (PlaytimeLogic.InputBlocked) return; // typing in chat/console, paused or in the inventory
            if (PlaytimeLogic.spectatingId != -1) return; // dead, scroll is used by spectator cam
            if (!PlayerMovement.Instance) return;

            // 1 - 5
            for (int i = 0; i < SlotKeys.Length; i++)
            {
                if (Input.GetKeyDown(SlotKeys[i]))
                {
                    SelectSlot(i);
                    return;
                }
            }

            // scroll wheel: down = next, up = previous
            float scroll = Input.mouseScrollDelta.y;
            if (scroll < 0f) NextWeapon();
            else if (scroll > 0f) PrevWeapon();
        }

        // ---- aiming (hold right mouse button) ----
        private static float aimBlend = 0f; // 0 = hipfire, 1 = fully aimed in
        private static float baseFov = 60f;
        private static bool writingFov = false;
        private static Camera aimCam = null;
        private const float AimInTime = 0.12f; // seconds to fully aim in/out

        public static bool Aiming => aimBlend > 0f;

        /// <summary>Mouse look multiplier, so zooming in doesn't make aim twitchy. Used by the PlayerMovement.Look hook.</summary>
        public static float SensMultiplier
        {
            get
            {
                if (aimBlend <= 0f || baseFov <= 0f) return 1f;
                return Mathf.Lerp(1f, Mathf.Clamp01(CurrentAimFov() / baseFov), aimBlend);
            }
        }

        private static float CurrentAimFov()
        {
            if (weapons == null || weapons.Count == 0) return baseFov;
            float fov = weapons[CurrentWeapon].AimFov;
            if (fov <= 0f) fov = baseFov * 0.75f;
            return Mathf.Min(fov, baseFov);
        }

        private static void UpdateAim()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            if (cam != aimCam)
            { // new scene / new camera: reset
                aimCam = cam;
                aimBlend = 0f;
                writingFov = false;
                baseFov = cam.fieldOfView;
            }

            bool want = weapons != null && weapons.Count > 0
                && Input.GetMouseButton(1)
                && !PlaytimeLogic.InputBlocked
                && PlaytimeLogic.spectatingId == -1
                && PlayerMovement.Instance && !PlayerMovement.Instance.dead
                && !weapons[CurrentWeapon].IsGrapple // right click is nothing special on the grappler
                && weapons[CurrentWeapon].ReloadTime == 0f; // reloading kicks you out of aim

            aimBlend = Mathf.MoveTowards(aimBlend, want ? 1f : 0f, Time.deltaTime / AimInTime);

            if (aimBlend > 0f || writingFov)
            {
                cam.fieldOfView = Mathf.Lerp(baseFov, CurrentAimFov(), aimBlend);
                writingFov = aimBlend > 0f; // last write at blend 0 restores the base fov
            }
            else
                baseFov = cam.fieldOfView; // not aiming: follow whatever the game / options set
        }

        // ---- grapple rope sync: tell the server when our rope attaches / lets go, so others can draw it ----
        private static bool sentGrappling = false;
        private static Vector3 sentGrapplePoint;
        private static System.Reflection.FieldInfo grapplePointField;
        private static bool grapplePointLooked = false;

        private static bool GetLocalGrapple(out Vector3 point)
        {
            point = Vector3.zero;
            if (weapons == null || weapons.Count == 0 || !PlayerMovement.Instance) return false;
            Weapon w = weapons[CurrentWeapon];
            if (!w.IsGrapple || w.WeaponObject == null) return false;
            var g = w.WeaponObject.GetComponent<Grappler>();
            if (g == null) return false;

            // the grappler hangs us off a SpringJoint on the player, and draws the rope with a LineRenderer
            var joint = PlayerMovement.Instance.GetComponent<SpringJoint>();
            var lr = w.WeaponObject.GetComponentInChildren<LineRenderer>(true);
            bool ropeDrawn = lr != null && lr.enabled && lr.positionCount >= 2;
            if (joint == null && !ropeDrawn) return false;

            if (!grapplePointLooked)
            {
                grapplePointLooked = true;
                var f = AccessTools.Field(typeof(Grappler), "grapplePoint");
                grapplePointField = f != null && f.FieldType == typeof(Vector3) ? f : null;
            }
            if (grapplePointField != null)
                point = (Vector3)grapplePointField.GetValue(g);
            if (point == Vector3.zero && joint != null && !joint.autoConfigureConnectedAnchor && joint.connectedBody == null)
                point = joint.connectedAnchor; // no connected body = anchor is in world space
            if (point == Vector3.zero && ropeDrawn)
                point = lr.GetPosition(lr.positionCount - 1);
            return point != Vector3.zero;
        }

        private static void SyncGrapple()
        {
            bool active = GetLocalGrapple(out Vector3 point);
            if (active == sentGrappling && (!active || (point - sentGrapplePoint).sqrMagnitude < 0.01f)) return;
            sentGrappling = active;
            sentGrapplePoint = point;
            ClientSend.Grapple(active, point);
        }

        public static void Update()
        {
            UpdateAim();
            HandleMenuToggle();
            SyncGrapple();
            if (weapons == null || weapons.Count == 0) return;
            WeaponIcons.Prepare(weapons);
            EnsureHotbarWeaponHeld();
            HandleWeaponSelectInput();
            Weapon w = weapons[CurrentWeapon];
            if (Input.GetKeyDown(KeyCode.R) && !PlaytimeLogic.InputBlocked)
                if (!w.IsGrapple && w.ReloadTime == 0 && w.Magazine < w.MaxMagazine) // manual reload
                {
                    w.ReloadTime = MaxReloadTime;
                    KMP_AudioManager.PlaySound("reload", 0.08f);
                }

            if (CurrentWeaponCooldown != 0)
            {
                CurrentWeaponCooldown -= Time.deltaTime;
                if (CurrentWeaponCooldown <= 0f)
                    CurrentWeaponCooldown = 0f;
            }
            else
            {
                if (w.ReloadTime != 0)
                {
                    w.ReloadTime -= Time.deltaTime;
                    if (w.ReloadTime <= 0f)
                    {
                        // finished reloading
                        w.ReloadTime = 0f;
                        w.Magazine = w.MaxMagazine;
                        CurrentWeaponCooldown = w.Cooldown;
                    }
                    else
                    {
                        // animation for reloading
                        // cubic ease-out
                        float zAngle = 360f * Mathf.Pow(w.ReloadTime / MaxReloadTime, 3);
                        w.WeaponObject.transform.localRotation = Quaternion.Euler(0f, 90f, zAngle);
                    }
                }
            }
        }

        // ---- inventory menu (U) ----
        public static bool MenuOpen { get; private set; } = false;
        private static int menuSelHotbar = -1; // hotbar slot picked in the menu, -1 = none
        private static Weapon menuSelInv = null; // inventory weapon picked in the menu

        public static void CloseMenu()
        {
            MenuOpen = false;
            menuSelHotbar = -1;
            menuSelInv = null;
        }

        private static void HandleMenuToggle()
        {
            if (!Input.GetKeyDown(KeyCode.U)) return;
            if (MenuOpen) { CloseMenu(); return; }
            // don't open while typing / paused, and only while actually in a game
            if (PlaytimeLogic.InputBlocked || !ClientHandle.PlayerList) return;
            if (!MovementRules.AllowInventory) { PlaytimeLogic.AddChat("<color=#ff7a1a>The inventory is disabled on this server.</color>"); return; }
            if (weapons == null || weapons.Count == 0) return;
            MenuOpen = true;
            menuSelHotbar = -1;
            menuSelInv = null;
        }

        private static void PutInSlot(Weapon w, int slot)
        {
            int from = HotbarSlotOf(w);
            Weapon old = hotbar[slot];
            hotbar[slot] = w;
            if (from >= 0 && from != slot) hotbar[from] = old; // moving within the hotbar = swap
            menuSelHotbar = -1;
            menuSelInv = null;
            SaveLayout();
            EnsureHotbarWeaponHeld();
        }

        private static void ClickInventory(Weapon w)
        {
            if (menuSelHotbar >= 0) { PutInSlot(w, menuSelHotbar); return; }
            for (int i = 0; i < HotbarSize; i++)
                if (hotbar[i] == null) { PutInSlot(w, i); return; }
            // hotbar full: pick it, then click the slot it should replace
            menuSelInv = menuSelInv == w ? null : w;
        }

        private static void ClickHotbar(int slot, bool right)
        {
            if (right)
            {
                // send back to the inventory, but never empty the hotbar completely
                if (hotbar[slot] != null && HotbarCount() > 1)
                {
                    hotbar[slot] = null;
                    menuSelHotbar = -1;
                    SaveLayout();
                    EnsureHotbarWeaponHeld();
                }
                return;
            }
            if (menuSelInv != null) { PutInSlot(menuSelInv, slot); return; }
            if (menuSelHotbar >= 0 && menuSelHotbar != slot)
            {
                Weapon a = hotbar[menuSelHotbar];
                if (a != null) PutInSlot(a, slot);
                else if (hotbar[slot] != null) PutInSlot(hotbar[slot], menuSelHotbar);
                else menuSelHotbar = -1;
                return;
            }
            menuSelHotbar = menuSelHotbar == slot ? -1 : slot;
        }

        private static void DrawMenu()
        {
            float U(float v) => KmpUI.U(v);
            List<Weapon> inv = (from w in weapons where HotbarSlotOf(w) < 0 select w).ToList();
            float pad = U(28), cell = U(124), cellH = U(92), gap = U(10);
            int cols = 5;
            int invRows = Mathf.Max(1, (inv.Count + cols - 1) / cols);
            float width = pad * 2 + cols * cell + (cols - 1) * gap;
            float height = U(3) + pad + U(34) + U(30) + cellH + U(26) + U(30) + invRows * (cellH + gap) - gap + U(22) + U(26) + pad;
            Rect box = new Rect((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);
            KmpUI.Box(box, KmpUI.Panel, KmpUI.Line);
            KmpUI.Rect(new Rect(box.x, box.y, box.width, U(3)), KmpUI.Accent);

            Event e = Event.current;
            float x0 = box.x + pad, y = box.y + U(3) + pad;
            GUI.Label(new Rect(x0, y, width - 2 * pad, U(34)), "INVENTORY", new GUIStyle(KmpUI.Title) { fontSize = KmpUI.F(26) });
            GUI.Label(new Rect(x0, y, width - 2 * pad, U(34)), "<b>U</b> / <b>ESC</b> to close", new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleRight });
            y += U(34) + U(8);

            GUI.Label(new Rect(x0, y, width, U(22)), "HOTBAR", new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold });
            y += U(22);
            for (int i = 0; i < HotbarSize; i++)
            {
                Rect r = new Rect(x0 + i * (cell + gap), y, cell, cellH);
                Weapon w = hotbar[i];
                bool sel = menuSelHotbar == i, hover = KmpUI.Hover(r), held = w != null && w == weapons[CurrentWeapon];
                KmpUI.Box(r, sel ? KmpUI.AccentDark : hover ? KmpUI.RowHover : KmpUI.Row, sel || hover ? KmpUI.Accent : KmpUI.Line);
                if (held) KmpUI.Rect(new Rect(r.x, r.yMax - U(4), r.width, U(4)), KmpUI.Accent);
                // key number in the corner
                KmpUI.Rect(new Rect(r.x, r.y, U(22), U(22)), sel ? KmpUI.Accent : KmpUI.Line);
                GUI.Label(new Rect(r.x, r.y, U(22), U(22)), (i + 1).ToString(), new GUIStyle(KmpUI.CenterBold) { fontSize = KmpUI.F(13) });
                var nameStyle = new GUIStyle(KmpUI.CenterBold) { wordWrap = false, fontSize = KmpUI.F(12) };
                if (w == null)
                {
                    nameStyle.normal.textColor = KmpUI.TextFaint;
                    GUI.Label(r, "EMPTY", nameStyle);
                }
                else
                {
                    DrawWeaponPicture(new Rect(r.x + U(12), r.y + U(18), r.width - U(24), r.height - U(44)), w, 1f, nameStyle);
                    GUI.Label(new Rect(r.x, r.yMax - U(26), r.width, U(20)), w.DisplayName.ToUpperInvariant(), nameStyle);
                }
                if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
                {
                    ClickHotbar(i, e.button == 1);
                    e.Use();
                }
            }
            y += cellH + U(26);

            GUI.Label(new Rect(x0, y, width, U(22)), "WEAPONS", new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold });
            y += U(30);
            if (inv.Count == 0)
            {
                var none = new GUIStyle(KmpUI.Center);
                none.normal.textColor = KmpUI.TextFaint;
                GUI.Label(new Rect(x0, y, width - 2 * pad, cellH), "Everything you own is in your hotbar", none);
            }
            for (int i = 0; i < inv.Count; i++)
            {
                Rect r = new Rect(x0 + (i % cols) * (cell + gap), y + (i / cols) * (cellH + gap), cell, cellH);
                bool sel = menuSelInv == inv[i], hover = KmpUI.Hover(r);
                KmpUI.Box(r, sel ? KmpUI.AccentDark : hover ? KmpUI.RowHover : KmpUI.RowAlt, sel || hover ? KmpUI.Accent : KmpUI.Line);
                var nameStyle = new GUIStyle(KmpUI.CenterBold) { wordWrap = false, fontSize = KmpUI.F(12) };
                if (!sel && !hover) nameStyle.normal.textColor = KmpUI.TextDim;
                DrawWeaponPicture(new Rect(r.x + U(12), r.y + U(12), r.width - U(24), r.height - U(38)), inv[i], sel || hover ? 1f : 0.75f, nameStyle);
                GUI.Label(new Rect(r.x, r.yMax - U(26), r.width, U(20)), inv[i].DisplayName.ToUpperInvariant(), nameStyle);
                if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
                {
                    if (e.button == 0) ClickInventory(inv[i]);
                    e.Use();
                }
            }
            y += invRows * (cellH + gap) - gap + U(22);
            KmpUI.Rect(new Rect(x0, y - U(10), width - 2 * pad, 1), KmpUI.Line);
            GUI.Label(new Rect(x0, y, width - 2 * pad, U(26)),
                "Click a weapon, then a slot to put it there.   Click two slots to swap.   Right-click a slot to empty it.",
                new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleCenter });
        }

        private static Texture2D ammoIcon;
        public static void GuiCtor(AssetBundle bundle)
        {
            ammoIcon = bundle.LoadAsset<Texture2D>("assets/karlsonmp/ammo_icon.png");
        }

        public static void OnGUI()
        {
            if (!ClientHandle.PlayerList) return;
            if (weapons == null || weapons.Count == 0) return;
            if (MenuOpen && !PlaytimeLogic.paused)
                DrawMenu();
            if (PlaytimeLogic.spectatingId != -1) return;
            Weapon cur = weapons[CurrentWeapon];
            DrawAmmo(cur);
            if (!PlaytimeLogic.paused) // pause menu buttons live in the bottom left too
                DrawHotbar();
            DrawScope();
        }

        // high zoom weapons (sniper) get a simple scope: dark edges + thin crosshair lines
        private static Texture2D scopeTx;
        private static void DrawScope()
        {
            if (aimBlend < 0.99f || CurrentAimFov() > 30f) return;
            if (scopeTx == null) scopeTx = SolidTex(new Color(0f, 0f, 0f, 0.85f));
            float r = Screen.height * 0.45f, cx = Screen.width / 2f, cy = Screen.height / 2f;
            // dark bars around a square window
            GUI.DrawTexture(new Rect(0, 0, cx - r, Screen.height), scopeTx);
            GUI.DrawTexture(new Rect(cx + r, 0, Screen.width - (cx + r), Screen.height), scopeTx);
            GUI.DrawTexture(new Rect(cx - r, 0, 2 * r, cy - r), scopeTx);
            GUI.DrawTexture(new Rect(cx - r, cy + r, 2 * r, Screen.height - (cy + r)), scopeTx);
            // crosshair lines
            GUI.DrawTexture(new Rect(cx - r, cy - 1, 2 * r, 2), scopeTx);
            GUI.DrawTexture(new Rect(cx - 1, cy - r, 2, 2 * r), scopeTx);
        }

        // ---- weapon hotbar (bottom left, above the hp block) and ammo (bottom right) ----
        private static Texture2D SolidTex(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        public const float HudMargin = 32f, HudBlockW = 240f, HudBlockH = 68f;
        const float SlotW = 112f, SlotH = 80f, SlotGap = 6f, SlotLift = 10f;

        /// <summary>Draws a weapon's picture inside r (keeping its shape), or its name if the picture isn't ready.</summary>
        public static void DrawWeaponPicture(Rect r, Weapon w, float alpha, GUIStyle fallback)
        {
            Texture icon = WeaponIcons.Get(w);
            if (icon != null)
            {
                Color old = GUI.color;
                GUI.color = new Color(old.r, old.g, old.b, old.a * alpha);
                GUI.DrawTexture(r, icon, ScaleMode.ScaleToFit, true);
                GUI.color = old;
            }
            else
                GUI.Label(r, w.DisplayName.ToUpperInvariant(), fallback);
        }

        static Rect HotbarRect()
        {
            float U(float v) => KmpUI.U(v);
            float w = HotbarSize * U(SlotW) + (HotbarSize - 1) * U(SlotGap);
            return new Rect(Screen.width - U(HudMargin) - w, Screen.height - U(HudMargin) - U(SlotH), w, U(SlotH));
        }

        // ammo sits above the hotbar, on the right
        private static void DrawAmmo(Weapon cur)
        {
            float U(float v) => KmpUI.U(v);
            Rect bar = HotbarRect();
            float w = U(HudBlockW), h = U(HudBlockH);
            Rect r = new Rect(bar.xMax - w, bar.y - U(SlotLift) - U(12) - h, w, h);
            var name = new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            KmpUI.Shadowed(new Rect(r.x, r.y + U(4), w, U(18)), cur.DisplayName.ToUpperInvariant(), name, 1f);
            var big = new GUIStyle(KmpUI.Big) { fontSize = KmpUI.F(40), alignment = TextAnchor.LowerRight };
            if (cur.IsGrapple) return;
            if (cur.ReloadTime > 0f)
            {
                var rs = new GUIStyle(KmpUI.Heading) { alignment = TextAnchor.LowerRight };
                rs.normal.textColor = KmpUI.Warn;
                KmpUI.Shadowed(new Rect(r.x, r.y, w, h - U(6)), "RELOADING", rs, 2f);
                return;
            }
            bool low = cur.MaxMagazine > 0 && cur.Magazine <= Mathf.Max(1, cur.MaxMagazine / 4);
            string mag = low ? $"<color={KmpUI.BadHex}>{cur.Magazine}</color>" : cur.Magazine.ToString();
            KmpUI.Shadowed(new Rect(r.x, r.y, w, h), $"{mag}<size={KmpUI.F(22)}><color={KmpUI.DimHex}> / {cur.MaxMagazine}</color></size>", big, 2f);
        }

        // a row of square slots in the bottom right with pictures of the guns (the held one lifted and outlined)
        private static void DrawHotbar()
        {
            float U(float v) => KmpUI.U(v);
            Rect bar = HotbarRect();
            float sw = U(SlotW), sh = U(SlotH);
            if (MovementRules.AllowInventory)
                GUI.Label(new Rect(bar.x, bar.y - U(SlotLift) - U(22), bar.width, U(18)), "<b>U</b>  INVENTORY", KmpUI.Hint);
            var keyStyle = new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft, fontSize = KmpUI.F(13) };
            var ammoStyle = new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight, fontSize = KmpUI.F(12) };
            var fallback = new GUIStyle(KmpUI.CenterBold) { wordWrap = true, fontSize = KmpUI.F(13) };
            for (int i = 0; i < HotbarSize; i++)
            {
                Weapon wp = hotbar[i];
                bool selected = wp != null && wp == weapons[CurrentWeapon];
                Rect r = new Rect(bar.x + i * (sw + U(SlotGap)), bar.y - (selected ? U(SlotLift) : 0f), sw, sh);

                if (selected)
                {
                    KmpUI.Rect(r, new Color(0.09f, 0.09f, 0.1f, 0.88f));
                    KmpUI.Outline(r, Color.white, Mathf.Max(2f, U(2)));
                    KmpUI.Rect(new Rect(r.x, r.yMax - U(4), r.width, U(4)), KmpUI.Accent);
                }
                else
                {
                    KmpUI.Rect(r, new Color(0.04f, 0.04f, 0.05f, 0.62f));
                    KmpUI.Outline(r, new Color(1f, 1f, 1f, 0.12f));
                }

                keyStyle.normal.textColor = selected ? Color.white : KmpUI.TextFaint;
                GUI.Label(new Rect(r.x + U(7), r.y + U(5), U(20), U(18)), (i + 1).ToString(), keyStyle);

                if (wp == null) continue;
                fallback.normal.textColor = selected ? Color.white : KmpUI.TextDim;
                DrawWeaponPicture(new Rect(r.x + U(10), r.y + U(10), r.width - U(20), r.height - U(28)), wp, selected ? 1f : 0.7f, fallback);

                if (wp.IsGrapple) continue;
                if (wp.ReloadTime > 0f)
                    KmpUI.Bar(new Rect(r.x + U(6), r.yMax - U(10), r.width - U(12), U(3)), 1f - wp.ReloadTime / MaxReloadTime, KmpUI.Warn, new Color(1f, 1f, 1f, 0.1f));
                else
                {
                    bool low = wp.MaxMagazine > 0 && wp.Magazine <= Mathf.Max(1, wp.MaxMagazine / 4);
                    ammoStyle.normal.textColor = low ? KmpUI.Bad : selected ? Color.white : KmpUI.TextDim;
                    GUI.Label(new Rect(r.x, r.y, r.width - U(7), r.height - U(6)), $"{wp.Magazine}/{wp.MaxMagazine}", ammoStyle);
                }
            }
        }
    }


    /// <summary>
    /// Rides along on our copy of the boomer rocket. The game's own scripts do the flying, falling and exploding (and launch you),
    /// this just tells Inventory where it went off so other players take damage.
    /// </summary>
    public class KmpRocket : MonoBehaviour
    {
        private float maxDamage = 90f, radius = 6f;
        private string weaponName = "Boomer";
        private bool exploded = false;

        private Rigidbody rb;
        private bool announced = false;
        private int fixedSteps = 0;

        // once the game has given the rocket its launch speed, tell the server where it started and how it's moving,
        // the other clients fly their own copy from that
        void FixedUpdate()
        {
            if (announced || exploded) return;
            if (rb == null) rb = GetComponent<Rigidbody>();
            if (rb == null) { announced = true; return; }
            fixedSteps++;
            if (rb.velocity.sqrMagnitude < 0.01f && fixedSteps < 3) return; // force not applied yet, wait a physics step
            announced = true;
            ClientSend.Rocket(rb.position, transform.rotation.eulerAngles, rb.velocity, rb.useGravity, rb.drag);
        }

        void Awake()
        {
            var w = Inventory.rocketShooter;
            if (w != null)
            {
                maxDamage = w.MaxDamage;
                radius = w.BlastRadius > 0f ? w.BlastRadius : radius;
                weaponName = w.DisplayName;
            }
        }

        private static bool IsLocalPlayer(Collider c)
        {
            return PlayerMovement.Instance && c != null && c.transform.IsChildOf(PlayerMovement.Instance.transform);
        }

        private void Explode(Vector3 point, Collider hit)
        {
            if (exploded) return;
            exploded = true;
            ushort? direct = null;
            if (hit != null)
            {
                var id = hit.GetComponent<GameObjectToPlayerId>();
                if (id == null && hit.attachedRigidbody != null) id = hit.attachedRigidbody.GetComponent<GameObjectToPlayerId>();
                if (id != null) direct = id.id;
            }
            try { Inventory.RocketExploded(point, direct, maxDamage, radius, weaponName); }
            catch (Exception e) { KMP_Console.Log("[Boomer] " + e.Message); }
        }

        void OnCollisionEnter(Collision c)
        {
            if (IsLocalPlayer(c.collider)) return;
            Vector3 point = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            Explode(point, c.collider);
        }

        void OnTriggerEnter(Collider other)
        {
            if (other.isTrigger || IsLocalPlayer(other)) return;
            Explode(transform.position, other);
        }
    }

    [HarmonyPatch(typeof(PlayerMovement), "Start")]
    public class Hook_PlayerMovement_Start
    {
        public static void Prefix(PlayerMovement __instance)
        {
            __instance.spawnWeapon = null;
        }
        public static void Postfix(PlayerMovement __instance)
        {
            CrouchFixes.RememberStandingScale(__instance);
            Inventory.Init();
            PlaytimeLogic.Crosshair.ApplyColor(); // re-apply saved crosshair color on every level load
        }
    }

    [HarmonyPatch(typeof(DetectWeapons), "Pickup")]
    public static class Hook_DetectWeapons_Pickup
    {
        public static bool Prefix()
        {
            Inventory.NextWeapon();
            return false;
        }
    }
    [HarmonyPatch(typeof(DetectWeapons), "Throw")]
    public static class Hook_DetectWeapons_Throw
    {
        public static bool Prefix()
        {
            Inventory.PrevWeapon();
            return false;
        }
    }
    [HarmonyPatch(typeof(RangedWeapon), "SpawnProjectile")]
    public class Hook_RangedWeapon_SpawnProjectile
    {
        public static bool Prefix(Transform ___guntip)
        {
            return Inventory.Shoot(___guntip); // true only for the real boomer, so the game spawns its own rocket
        }
    }
    [HarmonyPatch(typeof(RangedWeapon), "Use")]
    public class Hook_RangedWeapon_Use
    {
        public static bool Prefix()
        {
            return Inventory.CanShoot; // also false while the inventory menu is open
        }
    }
}
