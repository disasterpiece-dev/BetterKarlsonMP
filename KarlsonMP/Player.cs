using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace KarlsonMP
{
    public class AnimController : MonoBehaviour
    {
        public Animator Animator = null;

        void Start()
        {
            Animator = GetComponent<Animator>();
        }

        public bool isCrouched = false;
        public bool isMoving = false;
        public bool isKnife = false;
        public bool isGrounded = false;

        void FixedUpdate()
        {
            if (Animator == null) return;
            bool inAir = !isGrounded;
            Animator.SetBool("InAir", inAir);
            Animator.SetBool("IsWalking", isMoving && !inAir);
            Animator.SetBool("IsCrouch", isCrouched);
            Animator.SetBool("HasKnife", isKnife);
        }
    }

    /// <summary>
    /// Tag: other players hold no gun, just one arm stuck straight out in front of them (90 degrees from the body).
    /// Done after the animator each frame by turning the arm bones so they point where the model faces,
    /// so it works whatever way the bones are set up.
    /// </summary>
    public class TagPose : MonoBehaviour
    {
        public Player owner;
        Transform upper, lower, hand;
        bool wasTag;

        void Start()
        {
            const string arm = "Armature/Hips.Control/Hips/Waist/Torso/LeftShoulderJoint/Shoulder.L/UpperArm.L";
            upper = transform.Find(arm);
            lower = transform.Find(arm + "/LowerArm.L");
            hand = transform.Find(arm + "/LowerArm.L/Hand.L");
        }

        void LateUpdate()
        {
            bool tag = TagMode.Enabled;
            if (owner != null && (tag || wasTag)) owner.SetGunHidden(tag);
            wasTag = tag;
            if (!tag || upper == null || lower == null || hand == null) return;
            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) return;
            forward.Normalize();
            Point(upper, lower.position, forward);
            Point(lower, hand.position, forward);
        }

        static void Point(Transform bone, Vector3 child, Vector3 dir)
        {
            Vector3 now = child - bone.position;
            if (now.sqrMagnitude < 1e-6f) return;
            bone.rotation = Quaternion.FromToRotation(now.normalized, dir) * bone.rotation;
        }
    }

    /// <summary>Draws another player's grapple rope from their gun to the point they're hanging off.</summary>
    public class RemoteRope : MonoBehaviour
    {
        public Player owner;
        private LineRenderer lr;
        private GameObject lrObj;
        private bool active;
        private Vector3 target, end;

        public void Set(bool _active, Vector3 point)
        {
            if (lr == null) Build();
            if (_active && !active)
                end = owner != null ? owner.RopeStart() : point; // shoot out from the gun, like the real thing
            active = _active;
            target = point;
            lr.enabled = active;
        }

        private void Build()
        {
            // separate object so the rope isn't parented to (and moved by) the player model
            lrObj = new GameObject("Remote Grapple Rope");
            lr = lrObj.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // copy the look of the real grappler's rope if we can
            var src = KMP_PrefabManager.grappler != null ? KMP_PrefabManager.grappler.GetComponentInChildren<LineRenderer>(true) : null;
            if (src != null && src.sharedMaterial != null)
            {
                lr.sharedMaterial = src.sharedMaterial;
                lr.startWidth = src.startWidth;
                lr.endWidth = src.endWidth;
                lr.startColor = src.startColor;
                lr.endColor = src.endColor;
                lr.widthCurve = src.widthCurve;
                lr.colorGradient = src.colorGradient;
            }
            else
            {
                lr.material = new Material(Shader.Find("Sprites/Default"));
                lr.startWidth = lr.endWidth = 0.08f;
                lr.startColor = lr.endColor = Color.black;
            }
            if (lr.startWidth <= 0f && lr.endWidth <= 0f) lr.startWidth = lr.endWidth = 0.08f;
            lr.enabled = false;
        }

        void LateUpdate()
        {
            if (lr == null || !active || owner == null || owner.player == null) return;
            end = Vector3.Lerp(end, target, Time.deltaTime * 15f);
            lr.SetPosition(0, owner.RopeStart());
            lr.SetPosition(1, end);
        }

        void OnDisable() { if (lr != null) lr.enabled = false; }
        void OnEnable() { if (lr != null) lr.enabled = active; }
        void OnDestroy() { if (lrObj != null) Destroy(lrObj); }
    }

    /// <summary>
    /// Nudges a gun in another player's hand, in that player's body directions (right / up / forward, meters).
    /// Re-applied every frame after the animation, so "left" stays left while they run and aim.
    /// </summary>
    public class HeldGunOffset : MonoBehaviour
    {
        public Transform body;
        public Vector3 offset, baseLocalPosition;

        void LateUpdate()
        {
            if (body == null) return;
            transform.localPosition = baseLocalPosition;
            transform.position += body.right * offset.x + body.up * offset.y + body.forward * offset.z;
        }
    }

    public class GameObjectToPlayerId : MonoBehaviour
    {
        public ushort id;
    }

    public class Player
    {
        public ushort id;
        public string username;
        public GameObject player;
        public GameObject playerCollider;
        public bool nametagShown = false;
        public Color? nameColor = null; // set by the server (Tag: red taggers, blue runners)

        public Player(ushort _id, string _username)
        {
            try
            {
                id = _id;
                username = _username;
                player = UnityEngine.Object.Instantiate(MonoHooks.playerPrefab);
                player.name = username + " [prefab]";
                player.AddComponent<AnimController>();
                player.AddComponent<GameObjectToPlayerId>().id = _id;
                // give gun (a pistol until the server tells us what they're really holding)
                Transform gunPosition = player.transform.Find("Armature/Hips.Control/Hips/Waist/Torso/LeftShoulderJoint/Shoulder.L/UpperArm.L/LowerArm.L/Hand.L/PistolPosition");
                GameObject pistol = KMP_PrefabManager.NewPistol();
                UnityEngine.Object.Destroy(pistol.GetComponent<Rigidbody>());
                pistol.GetComponent<Pickup>().PickupWeapon(false);
                pistol.transform.parent = gunPosition;
                pistol.transform.localPosition = new Vector3(1f, -.5f, 0f);
                pistol.transform.localRotation = Quaternion.Euler(-60f, 0f, 0f);
                pistol.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
                heldGun = pistol;
                defaultPistol = pistol;
                // remember where the pistol's middle sits in the hand and how long it is: every other gun copies this
                if (BoundsInHand(pistol, gunPosition, out Bounds pb))
                {
                    pistolCenterInHand = pb.center;
                    pistolLengthInHand = Mathf.Max(0.0001f, Longest(pb.size));
                }

                // add capsule collider
                playerCollider = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                playerCollider.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
                playerCollider.transform.localScale = new Vector3(1f, 1.5f, 1f);
                playerCollider.layer = 8;
                playerCollider.GetComponent<MeshRenderer>().enabled = false;
                playerCollider.AddComponent<GameObjectToPlayerId>().id = _id;
            }
            catch (System.Exception e)
            {
                KMP_Console.Log("[Player] " + e.ToString());
            }
            nametagShown = PlaytimeLogic.showNametags;
            PlayerColors.Apply(this);
            if (player != null) player.AddComponent<TagPose>().owner = this;
            if (pendingHeld.TryGetValue(_id, out var held))
            {
                pendingHeld.Remove(_id);
                SetHeldWeapon(held);
            }
            if (pendingGrapple.TryGetValue(_id, out var gp))
            {
                pendingGrapple.Remove(_id);
                SetGrapple(true, gp);
            }
        }

        // ---- their grapple rope ----
        public static readonly Dictionary<ushort, Vector3> pendingGrapple = new Dictionary<ushort, Vector3>();
        private RemoteRope rope;

        public void SetGrapple(bool active, Vector3 point)
        {
            if (player == null) return;
            try
            {
                if (rope == null)
                {
                    if (!active) return;
                    rope = player.AddComponent<RemoteRope>();
                }
                rope.owner = this;
                rope.Set(active, point);
            }
            catch (System.Exception e)
            {
                KMP_Console.Log("[Player] grapple rope: " + e.Message);
            }
        }

        /// <summary>Where the rope starts: the tip of the gun in their hand (or the hand itself).</summary>
        public Vector3 RopeStart()
        {
            if (heldGun != null)
                return heldGun.transform.childCount > 0 ? heldGun.transform.GetChild(0).position : heldGun.transform.position;
            return player.transform.position;
        }

        // ---- the gun in their hand ----
        public struct HeldInfo
        {
            public string model;
            public Vector3 scale, rotation; // what the owner uses in first person
            public Vector3 handOffset; // meters, in the holder's body directions: x = right, y = up, z = forward
            public float handScale; // extra size multiplier in the hand
        }
        public static readonly Dictionary<ushort, HeldInfo> pendingHeld = new Dictionary<ushort, HeldInfo>();
        /// <summary>Tag: nothing in their hand.</summary>
        public void SetGunHidden(bool hidden)
        {
            if (heldGun != null && heldGun.activeSelf == hidden) heldGun.SetActive(!hidden);
        }

        private GameObject heldGun; // what's drawn in their hand right now (the default pistol, or a plain model on top of its spot)
        private GameObject defaultPistol; // the gun that always looked right: never moved, only hidden
        private string heldKey = "pistol";
        private Vector3 pistolCenterInHand = Vector3.zero;
        private float pistolLengthInHand = 1f;

        /// <summary>
        /// How long each model is in someone's hand, compared to the pistol. The server's handScale multiplies this.
        /// Sizes come from this table and not from the first person scale, because first person guns sit at
        /// different distances from the camera and their scales say nothing about real size.
        /// </summary>
        private static float LengthVsPistol(string model)
        {
            switch (model)
            {
                case "pistol": return 1f;
                case "deagle": return 1.15f;
                case "uzi": return 1.3f;
                case "grappler": return 1.3f;
                case "boomer": return 2f;
                case "shotgun": return 2.2f;
                case "shotty": return 2.3f;
                case "ak47": return 2.3f;
                default: return 1.5f;
            }
        }

        /// <summary>Box around every mesh of a gun, in the hand bone's space. Works on unreadable meshes, it only uses their bounds.</summary>
        private static bool BoundsInHand(GameObject gun, Transform hand, out Bounds result)
        {
            result = new Bounds();
            bool any = false;
            foreach (var mf in gun.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var r = mf.GetComponent<Renderer>();
                if (r != null && !r.enabled) continue;
                Bounds b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = hand.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { result = new Bounds(p, Vector3.zero); any = true; }
                    else result.Encapsulate(p);
                }
            }
            return any;
        }

        private static float Longest(Vector3 v) => Mathf.Max(v.x, Mathf.Max(v.y, v.z));

        /// <summary>
        /// Swap the gun in this player's hand. Every gun goes exactly where the old default pistol was:
        /// same parent, same rotation, its middle on the pistol's middle, sized from the pistol's length.
        /// The model in the hand is a plain mesh with no game scripts, so nothing can drag it around.
        /// </summary>
        public void SetHeldWeapon(HeldInfo held)
        {
            if (player == null || defaultPistol == null) return;
            string model = held.model;
            Vector3 scale = held.scale, rotation = held.rotation;
            float handScale = held.handScale > 0f ? Mathf.Clamp(held.handScale, 0.05f, 10f) : 1f;
            Vector3 handOffset = new Vector3(Mathf.Clamp(held.handOffset.x, -3f, 3f), Mathf.Clamp(held.handOffset.y, -3f, 3f), Mathf.Clamp(held.handOffset.z, -3f, 3f));
            string key = model + scale + rotation + handOffset + handScale;
            if (key == heldKey && heldGun != null) return;
            try
            {
                Transform hand = defaultPistol.transform.parent;
                if (model == "pistol" && handScale == 1f && handOffset == Vector3.zero)
                {
                    // the original, untouched
                    if (heldGun != null && heldGun != defaultPistol) UnityEngine.Object.Destroy(heldGun);
                    defaultPistol.GetComponent<MeshRenderer>().enabled = true;
                    heldGun = defaultPistol;
                    heldKey = key;
                    return;
                }
                GameObject gun = MakeRemoteGun(model, scale, rotation);
                if (gun == null) return; // unknown model: keep whatever they had
                if (heldGun != null && heldGun != defaultPistol) UnityEngine.Object.Destroy(heldGun);
                defaultPistol.GetComponent<MeshRenderer>().enabled = false;
                heldGun = gun;
                heldKey = key;

                // 1. same spot and rotation as the pistol
                gun.transform.SetParent(hand, false);
                gun.transform.localPosition = defaultPistol.transform.localPosition;
                gun.transform.localRotation = defaultPistol.transform.localRotation;
                // 2. size: make its longest side the length we want, compared to the pistol
                if (BoundsInHand(gun, hand, out Bounds b) && Longest(b.size) > 0.000001f)
                {
                    float k = pistolLengthInHand * LengthVsPistol(model) * handScale / Longest(b.size);
                    gun.transform.localScale = gun.transform.localScale * k;
                }
                // 3. its middle on the pistol's middle
                if (BoundsInHand(gun, hand, out b))
                    gun.transform.localPosition += pistolCenterInHand - b.center;

                if (handOffset != Vector3.zero)
                {
                    var o = gun.AddComponent<HeldGunOffset>();
                    o.body = player.transform;
                    o.offset = handOffset;
                    o.baseLocalPosition = gun.transform.localPosition;
                }
            }
            catch (System.Exception e)
            {
                KMP_Console.Log("[Player] held weapon: " + e.Message);
            }
        }

        /// <summary>A plain copy of what the owner sees in first person: just mesh + materials (+ child parts), no scripts, no physics.</summary>
        internal static GameObject MakeRemoteGun(string model, Vector3 scale, Vector3 rotation)
        {
            if (model == "grappler")
            {
                if (KMP_PrefabManager.grappler == null) return null;
                // just the model: strip the grappler script before it ever wakes up (the prefab copy is inactive)
                GameObject g = UnityEngine.Object.Instantiate(KMP_PrefabManager.grappler);
                g.name = "Remote Grappler";
                foreach (var c in g.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(c);
                foreach (var j in g.GetComponentsInChildren<Joint>(true)) UnityEngine.Object.DestroyImmediate(j);
                foreach (var c in g.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
                foreach (var l in g.GetComponentsInChildren<LineRenderer>(true)) l.enabled = false; // the rope is drawn by RemoteRope
                foreach (var rb in g.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.DestroyImmediate(rb);
                g.SetActive(true);
                return g;
            }
            GameObject import = Inventory.GetImportObject(model);
            if (import == null) return null;
            if (scale == Vector3.zero) scale = import.transform.localScale;
            // build it exactly like first person does (same mesh rotation), then keep only the looks
            GameObject fp = WeaponLib.MakeGun(import.GetComponent<MeshFilter>().mesh, import.GetComponent<MeshRenderer>().materials, scale, rotation, Vector3.zero, 0f, 0f);
            GameObject gun = new GameObject("Remote Gun " + model);
            gun.layer = fp.layer;
            gun.AddComponent<MeshFilter>().sharedMesh = fp.GetComponent<MeshFilter>().sharedMesh;
            gun.AddComponent<MeshRenderer>().sharedMaterials = fp.GetComponent<MeshRenderer>().sharedMaterials;
            gun.transform.localScale = scale; // keeps the shape (squash/stretch) the owner sees; the overall size is fixed later
            Transform tip = new GameObject("tip").transform; // for the grapple rope / anything that wants the muzzle
            tip.SetParent(gun.transform, false);
            tip.localPosition = fp.transform.childCount > 0 ? fp.transform.GetChild(0).localPosition : Vector3.zero;
            fp.SetActive(false);
            UnityEngine.Object.Destroy(fp);
            return gun;
        }

        public void Destroy()
        {
            UnityEngine.Object.Destroy(player);
            UnityEngine.Object.Destroy(playerCollider);

            // check if we were spectating this player
            if (PlaytimeLogic.spectatingId == id)
                PlaytimeLogic.StartSpectate(NetworkManager.client.Id); // spec self
        }

        private bool crouch, moving, grounded;
        public float animation_rotX { get; private set; }

        private static readonly Vector3 neck_Position = new Vector3(0, 0.01452795f, -5.94288e-10f), shouldl_Position = new Vector3(0.006016217f, 0.009278628f, 0.0007523113f), shouldr_Position = new Vector3(-0.0061f, 0.0088f, 0.0026f);
        private static readonly Quaternion neck_Rotation = Quaternion.Euler(-4.07111e-13f, 4.594629e-26f, 1.296e-11f), shouldl_Rotation = Quaternion.Euler(-7.721f, 14.76f, -62.978f), shouldr_Rotation = Quaternion.Euler(-7.721f, -14.76f, 62.978f);
        public void UpdateAnimations(bool _crouch, bool _moving, bool _grounded)
        {
            crouch = _crouch;
            moving = _moving;
            grounded = _grounded;

            player.GetComponent<AnimController>().isCrouched = crouch;
            player.GetComponent<AnimController>().isMoving = moving;
            player.GetComponent<AnimController>().isGrounded = grounded;

            // if not knife
            Transform shoulderL = player.transform.Find("Armature/Hips.Control/Hips/Waist/Torso/LeftShoulderJoint/Shoulder.L");
            Transform shoulderR = player.transform.Find("Armature/Hips.Control/Hips/Waist/Torso/RightShoulderJoint/Shoulder.R");
            Transform neck = player.transform.Find("Armature/Hips.Control/Hips/Waist/Torso/Neck");

            // reset transforms for rotation
            shoulderL.localPosition = shouldl_Position;
            shoulderL.localRotation = shouldl_Rotation;
            shoulderR.localPosition = shouldr_Position;
            shoulderR.localRotation = shouldr_Rotation;
            neck.localPosition = neck_Position;
            neck.localRotation = neck_Rotation;

            Vector3 point = neck.position + new Vector3(0f, -0.02f, 0f);

            shoulderL.RotateAround(point, player.transform.right, animation_rotX);
            shoulderR.RotateAround(point, player.transform.right, animation_rotX);
            neck.RotateAround(point, player.transform.right, animation_rotX);
        }

        public void Move(Vector3 basicPos, Vector2 rot)
        {
            playerCollider.transform.position = basicPos;
            if (crouch)
                playerCollider.transform.localScale = new Vector3(1f, 0.5f, 1f);
            else
                playerCollider.transform.localScale = new Vector3(1f, 1.5f, 1f);

            if (!crouch)
                basicPos += new Vector3(0, 1.2f, 0f);
            else
                basicPos += new Vector3(0, 0.9f, 0f);
            player.transform.position = basicPos;
            player.transform.rotation = Quaternion.Euler(0, rot.y, 0);
            animation_rotX = rot.x;
        }
    }
}
