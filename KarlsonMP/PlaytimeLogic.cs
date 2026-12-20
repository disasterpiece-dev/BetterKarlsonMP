using KarlsonMapEditor.LevelLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Diagnostics;
using UnityEngine.SceneManagement;

namespace KarlsonMP
{
    class PlaytimeLogic
    {
        public static bool paused = false;
        public static int hp = 100;
        public static int spectatingId { get; private set; } = -1;
        public static bool showNametags = true;
        public static bool suicided = false;
        public static bool enableCollisions = true;
        public static float specOffset = 10f;
        public static float nametagDistance = 50f;
        public static void StartSpectate(int targetId)
        {
            // set dead
            PlayerMovement.Instance.dead = true;
            //specOffset = 10f;
            spectatingId = targetId;
            GameObject.Find("Camera/Main Camera/GunCam").SetActive(false);
            PlayerMovement.Instance.GetPlayerCollider().enabled = false;
            PlayerMovement.Instance.rb.isKinematic = true;
            PlayerMovement.Instance.rb.velocity = Vector3.zero;
        }
        public static void ExitSpectate()
        {
            spectatingId = -1;
            GameObject.Find("Camera/Main Camera/GunCam").SetActive(true);
            PlayerMovement.Instance.GetPlayerCollider().enabled = true;
            PlayerMovement.Instance.rb.isKinematic = false;
            foreach (var p in players)
                p.player.SetActive(true);
        }

        public static void ForcePause(bool toggle)
        {
            paused = toggle;
            pauseTick = 0;
            pauseState = 0;
            chatOpened = false;
        }

        static bool NetStatsOpen = false;
        static float SendRate, SendRateMsg, RecvRate, RecvRateMsg, NetStatsTimeSinceLastUpdate = 0;

        public static void Update()
        {
            Crosshair.SaveColorIfDirty();
            if (Input.GetKeyDown(KeyCode.BackQuote))
                console.show = !console.show;

            if (NetworkManager.client == null || !NetworkManager.client.IsConnected || !PlayerMovement.Instance)
                return;

            if (ClientHandle.PlayerList)
                KEngine.RenderFrame();

            if (Input.GetKeyDown(KeyCode.F5))
                NetStatsOpen = !NetStatsOpen;
            if (NetStatsOpen)
            {
                NetStatsTimeSinceLastUpdate += Time.deltaTime;
                if (NetStatsTimeSinceLastUpdate >= 0.5f)
                {
                    (SendRate, SendRateMsg) = NetworkManager.client.Connection.Metrics.SendRate();
                    SendRate /= NetStatsTimeSinceLastUpdate;
                    SendRateMsg /= NetStatsTimeSinceLastUpdate;
                    (RecvRate, RecvRateMsg) = NetworkManager.client.Connection.Metrics.RecvRate();
                    RecvRate /= NetStatsTimeSinceLastUpdate;
                    RecvRateMsg /= NetStatsTimeSinceLastUpdate;
                    NetStatsTimeSinceLastUpdate = 0;
                }
            }

            if (spectatingId != -1)
            {
                if (!paused)
                {
                    if (Input.mouseScrollDelta.y > 0 && specOffset > 0)
                        specOffset -= 1f;
                    if (Input.mouseScrollDelta.y < 0 && specOffset < 10)
                        specOffset += 1f;
                }
                var playerCam = PlayerMovement.Instance.playerCam;
                if (specOffset > 0)
                {
                    float num = Input.GetAxis("Mouse X") * GameState.Instance.GetSensitivity() * 50f * Time.fixedDeltaTime;
                    float num2 = Input.GetAxis("Mouse Y") * GameState.Instance.GetSensitivity() * 50f * Time.fixedDeltaTime;
                    if (paused)
                        num = num2 = 0;
                    float desiredX = playerCam.transform.localRotation.eulerAngles.y + num;
                    float xRotation = playerCam.transform.localRotation.eulerAngles.x - num2;
                    if (xRotation > 180f) xRotation -= 360f;
                    xRotation = Mathf.Clamp(xRotation, -90f, 90f);
                    playerCam.transform.localRotation = Quaternion.Euler(xRotation, desiredX, 0f);
                }
                else
                {
                    var player = (from x in PlaytimeLogic.players where x.id == spectatingId select x).FirstOrDefault();
                    if (player != null)
                        playerCam.transform.localRotation = Quaternion.Euler(player.animation_rotX, player.player.transform.rotation.eulerAngles.y, 0);
                }
                if (spectatingId != NetworkManager.client.Id)
                {
                    var player = (from x in PlaytimeLogic.players where x.id == spectatingId select x).FirstOrDefault();
                    if (player != null)
                    {
                        if (specOffset > 0)
                        {
                            PlayerMovement.Instance.transform.position = player.player.transform.position - playerCam.transform.forward * specOffset;
                            player.player.SetActive(true);
                        }
                        else
                        {
                            PlayerMovement.Instance.transform.position = player.playerCollider.transform.position;
                            player.player.SetActive(false);
                        }
                    }
                }
                else
                {
                    PlayerMovement.Instance.rb.velocity = Vector3.zero;
                }
            }

            if (Input.GetButtonDown("Cancel"))
            {
                if (chatOpened)
                    chatOpened = false;
                else if (Inventory.MenuOpen)
                    Inventory.CloseMenu();
                else if (VoteMenu.Open)
                    VoteMenu.Close();
                else if (AdminMenu.Open)
                    AdminMenu.Close();
                else
                    ForcePause(!paused);
            }
            if (!paused && !AnyMenuOpen)
            {
                if (Input.GetKeyDown(KeyCode.Y) || Input.GetKeyDown(KeyCode.Return))
                    chatOpened = true;
            }

            if (paused || AnyMenuOpen)
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
            else
            {
                Cursor.visible = false;
                Cursor.lockState = CursorLockMode.Locked;
            }
        }

        public static void FixedUpdate()
        {
            if (NetworkManager.client == null || !NetworkManager.client.IsConnected)
                return;

            // process download queue
            FileHandler.ProcessDownloadQueue();

            if (paused)
            {
                if (pauseState < watermark.Length + 5)
                {
                    pauseTick++;
                    if (pauseTick == 2)
                    {
                        pauseState++;
                        pauseTick = 0;
                    }
                }
            }

            if (spectatingId == -1)
                ClientSend.PositionData();
        }

        public static void PrepareMapChange()
        {
            // clear old player list
            players.Clear();
            ClientHandle.ResetPlayerList();
            // delete old props
            PropManager.ClearProps();
            BulletRenderer.DeleteBullets();
        }

        public static class PasswordDialog
        {
            public static bool Opened = false;
            public static string Caption;
            public static byte[] CspBlob;
            public static string Input;
            public static void Prompt(string prompt, byte[] cspBlob)
            {
                if (prompt == "")
                    prompt = "Server prompted you for a password.";
                Caption = prompt;
                CspBlob = cspBlob;
                Opened = true;
                Input = "";
                ForcePause(true);
            }
            public static void SendPassword()
            {
                Opened = false;
                if (Input.Length == 0)
                {
                    ClientSend.Password(Array.Empty<byte>());
                    return;
                }
                using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider())
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.ImportCspBlob(CspBlob);
                    byte[] pwEnc = rsa.Encrypt(Encoding.UTF8.GetBytes(Input), false);
                    ClientSend.Password(pwEnc);
                    ForcePause(false);
                }
            }
        }

        private static int pauseState = 0, pauseTick = 0;
        private const string watermark = "made by devilexe.\nmodels by nonagon.\nupdated with love by disasterpiece <3";
        public static bool showDebug = true;
        private static string ConsoleInput = "";

        private static bool chatOpened = false;
        // true while typing in chat/console, paused or in the inventory menu, so hotkeys (weapon switch etc.) don't fire
        public static bool InputBlocked => paused || chatOpened || AnyMenuOpen || (console != null && console.show);
        /// <summary>A full screen menu that needs the mouse (inventory, vote menu).</summary>
        public static bool AnyMenuOpen => Inventory.MenuOpen || VoteMenu.Open || AdminMenu.Open;
        private static string chatContent = "";
        private static string chat = "Press <b>Y</b> or <b>Enter</b> to chat.";
        static string chat_stripped = "Press <b>Y</b> or <b>Enter</b> to chat.";
        public static void AddChat(string msg)
        {
            chat += "\n" + msg;
            while (chat.Split('\n').Length > 15)
                chat = chat.Substring(chat.IndexOf("\n") + 1);
            chat_stripped = StripColor(chat);
        }
        public static void ClearChat() => chat = chat_stripped = "";

        private static Texture2D hpBar_black, hpBar_green;
        private static GUIStyle nameStyle;
        private static readonly Color defaultNameColor = new Color(0.7f, 0.7f, 0.7f, 0.7f);
        public static void Start()
        {
            hpBar_black = new Texture2D(1, 1);
            hpBar_black.SetPixel(0, 0, Color.black);
            hpBar_black.Apply();
            hpBar_green = new Texture2D(1, 1);
            hpBar_green.SetPixel(0, 0, new Color(0f, 0.5f, 0f));
            hpBar_green.Apply();
            nameStyle = new GUIStyle();
            nameStyle.normal.textColor = new Color(0.7f, 0.7f, 0.7f, 0.7f);

            console = new GuiWindow("console", 50, 50, 800, 500, () =>
            {
                Vector2 scroll;
                bool bottom;
                float oldY;
                (scroll, bottom, oldY) = ((Vector2, bool, float))console.storage;
                if (GUI.Button(new Rect(750, 0, 50, 20), "Close")) console.show = false;
                Vector2 size = GUI.skin.label.CalcSize(new GUIContent(KMP_Console.Content));
                if (bottom && size.y > oldY)
                    scroll.y = size.y - 460;
                bottom = scroll.y >= size.y - 460;
                scroll = GUI.BeginScrollView(new Rect(5, 20, 785, 460), scroll, new Rect(0, 0, size.x, size.y));
                GUI.Label(new Rect(0, 0, size.x, size.y), KMP_Console.Content);
                GUI.EndScrollView();
                GUI.SetNextControlName("ConsoleInput");
                ConsoleInput = GUI.TextArea(new Rect(0, 480, 800, 20), ConsoleInput);
                GUI.FocusControl("ConsoleInput");
                if (ConsoleInput.Contains("\n"))
                {
                    try { KMP_Console._processCommand(ConsoleInput.Replace("\n", "")); } catch { }
                    ConsoleInput = "";
                }
                if (ConsoleInput.Contains("`"))
                {
                    ConsoleInput = ConsoleInput.Replace("`", "");
                    console.show = !console.show;
                }
                console.storage = (scroll, bottom, size.y);
            }, (new Vector2(0, 0), true, 0f));

            settings = new GuiWindow("settings", Screen.width / 2 - 220, Screen.height / 2 - 112, 440, 225, () =>
            {
                if (!(bool)settings.storage && GameState.Instance != null)
                {
                    settings_graphics = new GuiSwitch(GameState.Instance.SetGraphics, GameState.Instance.GetGraphics(), new Rect(5f, 65f, 100f, 20f), "Good", "Fast");
                    settings_motion_blur = new GuiSwitch(GameState.Instance.SetBlur, GameState.Instance.blur, new Rect(5f, 110f, 100f, 20f), "On", "Off");
                    settings_cam_shake = new GuiSwitch(GameState.Instance.SetShake, GameState.Instance.shake, new Rect(5f, 155f, 100f, 20f), "On", "Off");
                    settings_sensitivity = new GuiSliderAndTextbox(GameState.Instance.SetSensitivity, GameState.Instance.GetSensitivity(), 0.1f, 3.0f, new Rect(120f, 65f, 120f, 20f), new Rect(240f, 65f, 30f, 20f));
                    settings_volume = new GuiSliderAndTextbox(GameState.Instance.SetVolume, GameState.Instance.GetVolume(), 0f, 1f, new Rect(120f, 110f, 120f, 20f), new Rect(240f, 110f, 30f, 20f));
                    settings_music = new GuiSliderAndTextbox(GameState.Instance.SetMusic, GameState.Instance.GetMusic(), 0f, 1f, new Rect(120f, 155f, 120f, 20f), new Rect(240f, 155f, 30f, 20f));
                    settings_fov = new GuiSliderAndTextbox(GameState.Instance.SetFov, GameState.Instance.GetFov(), 50f, 150f, new Rect(120f, 200f, 120f, 20f), new Rect(240f, 200f, 30f, 20f));
                    var debugInstance = UnityEngine.Object.FindObjectOfType<Debug>();
                    settings_fps_on = new GuiReflectionCheckbox(typeof(Debug).GetField("fpsOn", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic), debugInstance, new Rect(285f, 45f, 100f, 20f), "Show FPS");
                    settings_speed_on = new GuiReflectionCheckbox(typeof(Debug).GetField("speedOn", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic), debugInstance, new Rect(285f, 65f, 100f, 20f), "Show Speed");

                    crosshairRef = GameObject.Find("/Managers (1)/UI/Game/Crosshair");
                    Crosshair.ApplyShape();
                    crosshair_thick = new GuiSliderAndTextbox(Crosshair.SetThick, crosshairRef.transform.GetChild(0).transform.localScale.y * 100, 0, 10, new Rect(5f, 65f, 120f, 20f), new Rect(125f, 65f, 30f, 20f));
                    crosshair_gap = new GuiSliderAndTextbox(Crosshair.SetGap, -crosshairRef.transform.GetChild(0).transform.localPosition.x * 2, 0, 100, new Rect(5f, 110f, 120f, 20f), new Rect(125f, 110f, 30f, 20f));
                    crosshair_len = new GuiSliderAndTextbox(Crosshair.SetLen, crosshairRef.transform.GetChild(0).transform.localScale.x * 20, 0, 10, new Rect(5f, 155f, 120f, 20f), new Rect(125f, 155f, 30f, 20f));
                    settings.storage = true;
                }
                if (!(bool)settings.storage)
                    return;

                if (GUI.Button(new Rect(390, 0, 50, 20), "Close")) settings.show = false;
                settings_tab = GUI.Toolbar(new Rect(5f, 20f, 430f, 20f), settings_tab, settings_tabs);
                if (settings_tab == 0)
                {
                    GUI.Label(new Rect(5f, 45f, 100f, 20f), "<b>Graphics</b>");
                    settings_graphics.draw();

                    GUI.Label(new Rect(5f, 90f, 100f, 20f), "<b>Motion Blur</b>");
                    settings_motion_blur.draw();

                    GUI.Label(new Rect(5f, 135f, 100f, 20f), "<b>Cam Shake</b>");
                    settings_cam_shake.draw();

                    GUI.Label(new Rect(5f, 180f, 100f, 20f), "<b>Slow-mo</b>");
                    GUI.Label(new Rect(5f, 200f, 100f, 20f), "Off by KMP");

                    GUI.Label(new Rect(120f, 45f, 150f, 20f), "<b>Sensitivity</b>");
                    settings_sensitivity.draw();

                    GUI.Label(new Rect(120f, 90f, 150f, 20f), "<b>Volume</b>");
                    settings_volume.draw();

                    GUI.Label(new Rect(120f, 135f, 150f, 20f), "<b>Music</b>");
                    settings_music.draw();

                    GUI.Label(new Rect(120f, 180f, 150f, 20f), "<b>FOV</b>");
                    settings_fov.draw();

                    settings_fps_on.draw();
                    settings_speed_on.draw();
                    showDebug = GUI.Toggle(new Rect(285f, 85f, 130f, 20f), showDebug, "Show RTT (ping)");
                }
                else if (settings_tab == 1)
                {
                    GUI.Label(new Rect(5f, 45f, 150f, 20f), "<b>Crosshair Thickness</b>");
                    crosshair_thick.draw();
                    GUI.Label(new Rect(5f, 90f, 150f, 20f), "<b>Crosshair Gap</b>");
                    crosshair_gap.draw();
                    GUI.Label(new Rect(5f, 135f, 150f, 20f), "<b>Crosshair Length</b>");
                    crosshair_len.draw();

                    Inventory.EnableHitmarker = GUI.Toggle(new Rect(170f, 45f, 130f, 20f), Inventory.EnableHitmarker, "Show Hitmarker");
                    Inventory.ShowDamage = GUI.Toggle(new Rect(170f, 65f, 130f, 20f), Inventory.ShowDamage, "Show Damage");

                    DrawCrosshairColorPicker();
                }
                else if (settings_tab == 2)
                {
                    PlayerColors.DrawSettings(new Rect(5f, 45f, 430f, 175f));
                }
            }, false);

            password = new GuiWindow("Enter Password (E2E encrypted)", Screen.width / 2 - 150, Screen.height / 2 - 75, 300, 150, () =>
            {
                GUI.Label(new Rect(5f, 20f, 300, 100), PasswordDialog.Caption);
                GUI.SetNextControlName("passfield");
                PasswordDialog.Input = GUI.PasswordField(new Rect(10f, 120f, 280f, 20f), PasswordDialog.Input, '●');
                GUI.FocusControl("passfield");
                if (Event.current.type == EventType.KeyDown && Event.current.character == '\n')
                    PasswordDialog.SendPassword();
            }, null, _show: true);

            gray = new Texture2D(1, 1);
            gray.SetPixel(0, 0, Color.gray);
            gray.Apply();
            white = new Texture2D(1, 1);
            white.SetPixel(0, 0, Color.white);
            white.Apply();

            download = new GuiWindow("Download progress", Screen.width / 2 - 150, Screen.height - 70, 300, 70, () =>
            {
                var dlp = FileHandler.GetDownloadProgress();
                GUI.Label(new Rect(5f, 20f, 300, 100), $"Remaining files: {dlp.Item2}\nCurrent file: <b><color=yellow>{dlp.Item3}</color></b> ({dlp.Item1 * 100:0.0}%)");
                GUI.DrawTexture(new Rect(5f, 58f, 290f, 5f), gray);
                GUI.DrawTexture(new Rect(5f, 58f, 290f * dlp.Item1, 5f), white);
            }, null, _show: true);
        }

        static Texture2D gray, white;
        static GuiWindow settings, console, password, download;
        static GuiSwitch settings_graphics, settings_motion_blur, settings_cam_shake;
        static GuiSliderAndTextbox settings_sensitivity, settings_volume, settings_music, settings_fov;
        public static GuiReflectionCheckbox settings_fps_on, settings_speed_on;
        static string[] settings_tabs = new string[] { "Vanilla", "Crosshair", "Player" };
        static int settings_tab = 0;
        static GameObject crosshairRef;
        static GuiSliderAndTextbox crosshair_thick, crosshair_gap, crosshair_len;

        static readonly (string name, Color color)[] crosshairPresets = new (string, Color)[] {
            ("W", Color.white), ("R", Color.red), ("G", Color.green),
            ("C", Color.cyan), ("Y", Color.yellow), ("M", Color.magenta),
        };
        static Texture2D crosshairPreviewTx;

        static void DrawCrosshairColorPicker()
        {
            Color c = Crosshair.CrosshairColor;
            GUI.Label(new Rect(170f, 88f, 150f, 20f), "<b>Crosshair Color</b>");

            // presets
            for (int i = 0; i < crosshairPresets.Length; i++)
            {
                var preset = crosshairPresets[i];
                Color old = GUI.backgroundColor;
                GUI.backgroundColor = preset.color;
                if (GUI.Button(new Rect(170f + i * 36f, 108f, 32f, 20f), preset.name))
                    c = new Color(preset.color.r, preset.color.g, preset.color.b, c.a);
                GUI.backgroundColor = old;
            }

            // channel sliders (0-255)
            float ChannelSlider(string label, float v, float y)
            {
                GUI.Label(new Rect(170f, y - 4f, 15f, 20f), label);
                v = GUI.HorizontalSlider(new Rect(185f, y, 150f, 20f), v * 255f, 0f, 255f) / 255f;
                GUI.Label(new Rect(340f, y - 4f, 35f, 20f), Mathf.RoundToInt(v * 255f).ToString());
                return v;
            }
            c.r = ChannelSlider("R", c.r, 136f);
            c.g = ChannelSlider("G", c.g, 156f);
            c.b = ChannelSlider("B", c.b, 176f);
            c.a = ChannelSlider("A", c.a, 196f);

            // preview swatch
            if (crosshairPreviewTx == null)
            {
                crosshairPreviewTx = new Texture2D(1, 1);
                crosshairPreviewTx.SetPixel(0, 0, Color.white);
                crosshairPreviewTx.Apply();
            }
            Color oldColor = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(380f, 132f, 50f, 76f), crosshairPreviewTx);
            GUI.color = oldColor;

            if (c != Crosshair.CrosshairColor)
                Crosshair.SetColor(c);
        }

        public static class Crosshair
        {
            // ---- color ----
            public static Color CrosshairColor { get; private set; } = Color.white;
            static bool colorDirty = false;
            static float colorChangedAt = 0f;
            static string ColorFile => System.IO.Path.Combine(Loader.KMP_ROOT, "crosshair_color.txt");

            /// <summary>Set the crosshair color, applies right away and gets saved shortly after.</summary>
            public static void SetColor(Color c)
            {
                CrosshairColor = c;
                ApplyColor();
                colorDirty = true;
                colorChangedAt = Time.unscaledTime;
            }

            /// <summary>Paint the crosshair with the current color (call when a level loads, the crosshair may be new).</summary>
            public static void ApplyColor()
            {
                if (crosshairRef == null)
                    crosshairRef = GameObject.Find("/Managers (1)/UI/Game/Crosshair");
                if (crosshairRef == null) return;
                foreach (var img in crosshairRef.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                    img.color = CrosshairColor;
                ApplyShape();
            }

            /// <summary>Read the saved color (doesn't apply it, the crosshair might not exist yet).</summary>
            public static void LoadColor()
            {
                LoadShape();
                try
                {
                    if (!System.IO.File.Exists(ColorFile)) return;
                    var parts = System.IO.File.ReadAllText(ColorFile).Trim().Split(' ');
                    if (parts.Length != 4) return;
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    CrosshairColor = new Color(
                        float.Parse(parts[0], inv), float.Parse(parts[1], inv),
                        float.Parse(parts[2], inv), float.Parse(parts[3], inv));
                }
                catch (Exception e)
                {
                    KMP_Console.Log("[Crosshair] Couldn't load saved color: " + e.Message);
                }
            }

            /// <summary>Save once the color stopped changing for a bit (sliders change it every frame while dragging).</summary>
            public static void SaveColorIfDirty()
            {
                if (!colorDirty || Time.unscaledTime - colorChangedAt < 0.5f) return;
                colorDirty = false;
                SaveShape();
                try
                {
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    var c = CrosshairColor;
                    System.IO.File.WriteAllText(ColorFile, string.Format(inv, "{0} {1} {2} {3}", c.r, c.g, c.b, c.a));
                }
                catch (Exception e)
                {
                    KMP_Console.Log("[Crosshair] Couldn't save color: " + e.Message);
                }
            }

            // ---- shape (thickness / gap / length) ----
            // null = leave the game's default. Saved in crosshair_shape.txt as "thick gap len" (same units as the sliders, - = default)
            static float? thick, gap, len;
            static string ShapeFile => System.IO.Path.Combine(Loader.KMP_ROOT, "crosshair_shape.txt");

            public static void SetThick(float val) { thick = val; ApplyShape(); MarkDirty(); }
            public static void SetGap(float val) { gap = val; ApplyShape(); MarkDirty(); }
            public static void SetLen(float val) { len = val; ApplyShape(); MarkDirty(); }

            static void MarkDirty()
            {
                colorDirty = true; // saves color and shape together
                colorChangedAt = Time.unscaledTime;
            }

            /// <summary>Put the saved thickness / gap / length on the crosshair (call when a level loads).</summary>
            public static void ApplyShape()
            {
                if (crosshairRef == null)
                    crosshairRef = GameObject.Find("/Managers (1)/UI/Game/Crosshair");
                if (crosshairRef == null || crosshairRef.transform.childCount < 4) return;
                var tr = crosshairRef.transform;
                Vector3 cur = tr.GetChild(0).localScale;
                var scale = new Vector3(len.HasValue ? len.Value / 20f : cur.x, thick.HasValue ? thick.Value / 100f : cur.y, 1f);
                for (int i = 0; i < 4; i++) tr.GetChild(i).localScale = scale;
                if (gap.HasValue)
                {
                    float g = gap.Value / 2f;
                    tr.GetChild(0).localPosition = new Vector3(-g, 0, 0);
                    tr.GetChild(1).localPosition = new Vector3(g, 0, 0);
                    tr.GetChild(2).localPosition = new Vector3(0, g, 0);
                    tr.GetChild(3).localPosition = new Vector3(0, -g, 0);
                }
            }

            static string F(float? v) => v.HasValue ? v.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-";
            static float? P(string s) => float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : (float?)null;

            static void LoadShape()
            {
                try
                {
                    if (!System.IO.File.Exists(ShapeFile)) return;
                    var parts = System.IO.File.ReadAllText(ShapeFile).Trim().Split(' ');
                    if (parts.Length != 3) return;
                    thick = P(parts[0]); gap = P(parts[1]); len = P(parts[2]);
                }
                catch (Exception e) { KMP_Console.Log("[Crosshair] Couldn't load saved size: " + e.Message); }
            }

            static void SaveShape()
            {
                try
                {
                    if (thick.HasValue || gap.HasValue || len.HasValue)
                        System.IO.File.WriteAllText(ShapeFile, $"{F(thick)} {F(gap)} {F(len)}");
                }
                catch (Exception e) { KMP_Console.Log("[Crosshair] Couldn't save size: " + e.Message); }
            }
        }

        static string StripColor(string s)
        {
            while (s.Contains("<color"))
            {
                int idx = s.IndexOf("<color");
                int close = s.IndexOf('>', idx);
                s = s.Substring(0, idx) + s.Substring(close + 1);
            }
            return s.Replace("</color>", "");
        }

        static readonly (int, int)[] chatOutline = new (int, int)[] { (-2, -1), (-2, 0), (-2, 1), (-1, -2), (-1, -1), (-1, 0), (-1, 1), (-1, 2), (0, -2), (0, -1), (0, 1), (0, 2), (1, -2), (1, -1), (1, 0), (1, 1), (1, 2), (2, -1), (2, 0), (2, 1) };

        public static void OnGUI()
        {
            if (PasswordDialog.Opened)
                password.draw();

            if (FileHandler.downloadQueue.Count > 0 || FileHandler.Downloading)
                download.draw();

            console.draw();

            if (!ClientHandle.PlayerList) return;
            // hp
            if (spectatingId == -1 && hp > 0)
            {
                DrawHealth();
            }

            // draw names
            foreach (Player p in players)
            {
                if (!p.nametagShown) continue;
                string text = "(" + p.id + ") " + p.username;

                var dist = Vector3.Distance(p.player.transform.position, PlayerMovement.Instance.transform.position);
                Vector3 pos = Camera.main.WorldToScreenPoint(p.player.transform.position + new Vector3(0f, 0.5f + dist * 0.01f, 0f));
                if (dist >= nametagDistance)
                    continue; // player is too far
                if (pos.z < 0)
                    continue; // point is behind our camera
                // TODO: check if we have line of sight to the player maybe?
                Vector2 textSize = GUI.skin.label.CalcSize(new GUIContent(text));
                textSize.x += 10f;
                nameStyle.normal.textColor = p.nameColor ?? defaultNameColor;
                GUI.Label(new Rect(pos.x - textSize.x / 2, (Screen.height - pos.y) - textSize.y / 2, textSize.x, textSize.y), text, nameStyle);
            }

            if (showDebug)
                GUI.Label(new Rect(Screen.width - 78f, Screen.height - 35f, 100f, 20f), $"<color=white>RTT: {NetworkManager.client.SmoothRTT}</color>");

            if (NetStatsOpen)
            {
                GUI.Label(new Rect(5f, 25f, Screen.width, Screen.height), $"<size=25>[Network Statistics]\n" +
                    $"Received messages: {NetworkManager.client.Connection.Metrics.MessagesIn} ({NetworkManager.client.Connection.Metrics.BytesIn} bytes)\n" +
                    $"Sent messages: {NetworkManager.client.Connection.Metrics.MessagesOut} ({NetworkManager.client.Connection.Metrics.BytesOut} bytes)\n" +
                    $"Send rate: {SendRate / 1000:0.00}kB/s ({SendRateMsg:0.00}msg/s)\n" +
                    $"Recv rate: {RecvRate / 1000:0.00}kB/s ({RecvRateMsg:0.00}msg/s)\n" +
                    $"RTT: {NetworkManager.client.RTT}ms (avg {NetworkManager.client.SmoothRTT}ms)\n\n" +
                    $"[KMP_Engine Debug]\n" +
                    $"KTickManager:\n" +
                    $"ServerTick: {KTickManager.debug_ServerTick}\n" +
                    $"DT: {Time.deltaTime}\n" +
                    $"RenderTick: {KTickManager.debug_RenderTick}\n" +
                    $"Subtick: {KTickManager.debug_subtick}\n" +
                    $"Interp Ratio: {KTickManager.debug_interpRatio}</size>");
            }
            else
            {
                // chat
                var sz = GUI.skin.label.CalcSize(new GUIContent(chat));
                foreach ((int i, int j) in chatOutline)
                    GUI.Label(new Rect(5 + i, 25 + j, sz.x + 10, sz.y + 10), "<color=black>" + chat_stripped + "</color>");
                GUI.Label(new Rect(5f, 25f, sz.x + 10, sz.y + 10), chat);
                if (chatOpened)
                {
                    GUI.SetNextControlName("chatcontrol");
                    chatContent = GUI.TextArea(new Rect(0f, Math.Max(30f + sz.y, 265f), 500f, 20f), chatContent);
                    GUI.FocusControl("chatcontrol");
                    if (chatContent.Contains('\n'))
                    {
                        chatContent = chatContent.Replace("\n", "");
                        if (chatContent.Trim().Length > 0)
                            ClientSend.ChatMessage(chatContent.Trim());
                        chatContent = "";
                        chatOpened = false;
                    }
                    if (chatContent.Contains('`'))
                    {
                        chatContent = "";
                        chatOpened = false;
                    }
                }
            }

            // pause screen
            if (!paused)
                return;
            DrawPauseMenu();

            settings.draw();
        }

        // ---- hp block, bottom left (the hotbar stacks above it) ----
        static void DrawHealth()
        {
            float U(float v) => KmpUI.U(v);
            float w = U(Inventory.HudBlockW), h = U(Inventory.HudBlockH);
            Rect r = new Rect(U(Inventory.HudMargin), Screen.height - U(Inventory.HudMargin) - h, w, h);
            Color c = hp > 50 ? KmpUI.Good : hp > 25 ? KmpUI.Warn : KmpUI.Bad;
            KmpUI.Rect(r, KmpUI.PanelSoft);
            KmpUI.Rect(new Rect(r.x, r.y, U(4), r.height), c);
            GUI.Label(new Rect(r.x + U(16), r.y + U(6), w, U(18)), "HEALTH", new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold });
            GUI.Label(new Rect(r.x + U(16), r.y + U(18), w - U(32), U(44)), hp.ToString(), new GUIStyle(KmpUI.Big) { fontSize = KmpUI.F(38) });
            KmpUI.Bar(new Rect(r.x + U(110), r.y + U(40), w - U(126), U(8)), hp / 100f, c, new Color(1f, 1f, 1f, 0.08f));
        }

        // ---- pause menu: a dark panel down the left side ----
        static void DrawPauseMenu()
        {
            float U(float v) => KmpUI.U(v);
            KmpUI.Rect(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f));
            float pw = U(340);
            KmpUI.Rect(new Rect(0, 0, pw, Screen.height), new Color(0.03f, 0.03f, 0.035f, 0.92f));
            KmpUI.Rect(new Rect(pw - 1, 0, 1, Screen.height), KmpUI.Line);

            float x = U(40), bw = pw - U(80), bh = U(46), gap = U(10);
            float y = Screen.height * 0.22f;
            GUI.Label(new Rect(x, y, bw, U(40)), $"KARLSON<color={KmpUI.AccentHex}>MP</color>", KmpUI.Title);
            y += U(40);
            GUI.Label(new Rect(x, y, bw, U(22)), "PAUSED", new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold });
            y += U(52);

            // buttons pop in one by one (pauseState counts up while paused)
            if (pauseState > 1 && KmpUI.Button(new Rect(x, y, bw, bh), "RESUME", true)) paused = false;
            y += bh + gap;
            if (pauseState > 3 && KmpUI.Button(new Rect(x, y, bw, bh), "SETTINGS")) settings.show = !settings.show;
            y += bh + gap;
            if (pauseState > 4 && KmpUI.Button(new Rect(x, y, bw, bh), "CONSOLE")) console.show = !console.show;
            y += bh + gap;
            if (pauseState > 4 && VoteMenu.Available && KmpUI.Button(new Rect(x, y, bw, bh), "VOTE MAP / MODE")) VoteMenu.Toggle();
            if (VoteMenu.Available) y += bh + gap;
            if (pauseState > 4 && AdminMenu.IsAdmin && KmpUI.Button(new Rect(x, y, bw, bh), "ADMIN PANEL (F3)")) AdminMenu.Toggle();
            if (AdminMenu.IsAdmin) y += bh + gap;
            y += U(16);
            if (pauseState > 2 && KmpUI.Button(new Rect(x, y, bw, bh), "DISCONNECT")) DisconnectToBrowser();
            y += bh + gap;
            if (pauseState > 0 && KmpUI.Button(new Rect(x, y, bw, bh), "EXIT GAME")) Application.Quit();

            if (pauseState > 5)
            {
                var credits = new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.LowerLeft, wordWrap = true };
                GUI.Label(new Rect(x, Screen.height - U(40) - U(70), bw, U(70)), watermark.Substring(0, pauseState - 5), credits);
            }
        }

        public static List<Player> players = new List<Player>();

        public static void Disconnect()
        {
            try
            {
                LevelPlayer.ExitedLevel();
            }
            catch { }
            // reset everything and prepare for next server
            NetworkManager.Quit();
            paused = false;
            NetworkManager.client = null;
            ClientHandle.ResetPlayerList();
            players.Clear();
            PropManager.ClearProps();
            BulletRenderer.DeleteBullets();
            Inventory.ReloadAll();
            chat = chat_stripped = "Press <b>Y</b> or <b>Enter</b> to chat.";
            HUDMessages.ClearMessages();
            Inventory.selfBulletColor = Color.blue;
            Physics.IgnoreLayerCollision(8, 8, false);
            Physics.IgnoreLayerCollision(8, 12, false);
            CrouchFixes.Reset();
            KTickManager.Reset();
            nametagDistance = 50f;
            TagMode.Reset();
            VoteHud.Reset();
            VoteMenu.Reset();
            AdminMenu.Reset();
            FileHandler.Reset();
        }

        public static void DisconnectToBrowser()
        {
            Disconnect();

            Game.Instance.MainMenu();
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }
    }
}
