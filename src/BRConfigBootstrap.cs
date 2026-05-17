using System;
using System.IO;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using MonoMod.RuntimeDetour;
using UnityEngine;
using Object = UnityEngine.Object;

public class BRConfigBootstrap : MonoBehaviour
{
    private static GameConfig _cfg;
    private static string _configPath;
    private static FileSystemWatcher _watcher;
    private static bool _reloading;

    // MonoMod hooks (static = GC root)
    private static Hook _hookMaxHP;
    private static Hook _hookGod;

    // State
    private bool _menuOpen;
    private int _tab;
    private string _cmd = "";
    private Vector2 _scroll;
    private static bool _god, _noAmmo, _nc, _ufo;
    private float _pitch, _yaw;
    private Transform _flyT;
    private Camera _flyC;

    // Cached types
    private Type _TPlayer, _THealth, _TBB, _TGun, _TSA, _TDI, _TSC, _TWM;

    private readonly string[] _tabs = { "Player", "Combat", "World", "Config" };

    void Awake()
    {
        if (_hookMaxHP != null) return;
        try
        {
            _configPath = Path.Combine(Application.streamingAssetsPath, "game_config.json");
            LoadCfg(); Watcher(); CacheTypes(); Hooks();
            Debug.Log("[BRC] Menu F1");
        }
        catch (Exception e) { Debug.LogError("[BRC] " + e.Message); }
    }

    void Start() { if (_cfg != null && _cfg.startingMoney > 0f) StartCoroutine(LateMoney()); }

    void CacheTypes()
    {
        var g = Assembly.Load("Assembly-CSharp");
        _TPlayer = g.GetType("Player"); _THealth = g.GetType("Health");
        _TBB = g.GetType("BloodBucksBank"); _TGun = g.GetType("Gun");
        _TSA = g.GetType("StatArray"); _TDI = g.GetType("DoorInteractable");
        _TSC = g.GetType("SceneConsole"); _TWM = g.GetType("WaveManager");
    }

    // ===================================================================
    // MONOMOD HOOKS
    // ===================================================================
    void Hooks()
    {
        var g = Assembly.Load("Assembly-CSharp");

        // MaxHealth pour joueur seulement
        var mh = g.GetType("Health").GetMethod("get_MaxHealth",
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        if (mh != null)
        {
            _hookMaxHP = new Hook(mh, typeof(BRConfigBootstrap).GetMethod("OnMaxHP",
                BindingFlags.Static | BindingFlags.NonPublic));
            _hookMaxHP.Apply();
        }

        // TakeDamage godmode
        var td = g.GetType("PlayerHealth").GetMethod("TakeDamage",
            BindingFlags.Public | BindingFlags.Instance, null,
            new[] { g.GetType("DamageData") }, null);
        if (td != null)
        {
            _hookGod = new Hook(td, typeof(BRConfigBootstrap).GetMethod("OnDamage",
                BindingFlags.Static | BindingFlags.NonPublic));
            _hookGod.Apply();
        }
    }

    static float OnMaxHP(Func<Health, float> orig, Health self)
    {
        if (_cfg != null && _cfg.overrideHealth > 0f && self is PlayerHealth)
            return _cfg.overrideHealth;
        return orig(self);
    }

    static bool OnDamage(Func<PlayerHealth, DamageData, bool> orig, PlayerHealth self, DamageData d)
    {
        return !_god; // god ON → return true (skip damage)
    }

    // ===================================================================
    // UPDATE + FLIGHT
    // ===================================================================
    void Update()
    {
        try
        {
            if (Input.GetKeyDown(KeyCode.F1))
            {
                _menuOpen = !_menuOpen;
                Time.timeScale = _menuOpen ? 0f : 1f;
                Cursor.lockState = _menuOpen ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = _menuOpen;
            }
            if (_nc || _ufo) Fly();
        }
        catch { }
    }

    void Fly()
    {
        if (_flyT == null || !_flyT.gameObject.activeInHierarchy) FindP();
        if (_flyT == null) return;

        float spd = (_ufo ? 20f : 12f) * Time.unscaledDeltaTime;
        float h = Input.GetAxis("Horizontal"), v = Input.GetAxis("Vertical");
        float u = 0;
        if (Input.GetKey(KeyCode.Space) || Input.GetButton("Jump")) u = 1;
        if (Input.GetKey(KeyCode.LeftShift) || Input.GetButton("Fire3")) u = -1;

        if (_ufo)
        {
            _yaw += Input.GetAxis("Mouse X") * 3f;
            _pitch = Mathf.Clamp(_pitch - Input.GetAxis("Mouse Y") * 3f, -89f, 89f);
            _flyT.rotation = Quaternion.Euler(0, _yaw, 0);
            if (_flyC != null) _flyC.transform.localRotation = Quaternion.Euler(_pitch, 0, 0);
            Vector3 fwd = _flyC ? _flyC.transform.forward : _flyT.forward;
            Vector3 rgt = _flyC ? _flyC.transform.right : _flyT.right;
            _flyT.position += (fwd * v + rgt * h + Vector3.up * u).normalized * spd;
        }
        else
            _flyT.position += (_flyT.forward * v + _flyT.right * h + Vector3.up * u).normalized * spd;
    }

    void FindP()
    {
        try { foreach (Component p in Object.FindObjectsOfType(_TPlayer)) { _flyT = p.transform; _flyC = p.GetComponentInChildren<Camera>(); _pitch = _flyC?.transform.localEulerAngles.x ?? 0; _yaw = _flyT.eulerAngles.y; break; } } catch { _flyT = null; }
    }

    // ===================================================================
    // UI
    // ===================================================================
    void OnGUI()
    {
        if (!_menuOpen) return;
        try
        {
            float w = 550, h = 460;
            float x = (Screen.width - w) / 2f, y = (Screen.height - h) / 2f;
            GUI.Box(new Rect(x - 4, y - 4, w + 8, h + 8), "");
            GUI.Window(0, new Rect(x, y, w, h), Win, "Mod Menu — F1");
        }
        catch { }
    }

    void Win(int id)
    {
        GUILayout.BeginVertical();
        GUILayout.BeginHorizontal();
        for (int i = 0; i < _tabs.Length; i++)
            if (GUILayout.Toggle(_tab == i, _tabs[i], GUI.skin.button, GUILayout.Height(28))) _tab = i;
        GUILayout.EndHorizontal();
        GUILayout.Space(6);
        _scroll = GUILayout.BeginScrollView(_scroll);
        switch (_tab) { case 0: TabPlayer(); break; case 1: TabCombat(); break; case 2: TabWorld(); break; case 3: TabConfig(); break; }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
    }

    void Hr() { GUILayout.Space(4); }

    // ====== PLAYER TAB ======
    void TabPlayer()
    {
        Hdr("Immortality");
        _god = GUILayout.Toggle(_god, "Godmode (no damage)");
        Hr();

        Hdr("Flight");
        GUILayout.BeginHorizontal();
        bool n = GUILayout.Toggle(_nc, "NoClip");
        if (n != _nc) { _nc = n; _ufo = false; TglFly(); }
        bool u = GUILayout.Toggle(_ufo, "UFO");
        if (u != _ufo) { _ufo = u; _nc = false; TglFly(); }
        GUILayout.EndHorizontal();
        Hr();

        Hdr("Health");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Heal")) Cmd("heal");
        if (GUILayout.Button("HP 50K")) { _cfg.overrideHealth = 50000; SaveCfg(); }
        if (GUILayout.Button("HP 500K")) { _cfg.overrideHealth = 500000; SaveCfg(); }
        if (GUILayout.Button("Vanilla")) { _cfg.overrideHealth = 0; SaveCfg(); }
        GUILayout.EndHorizontal();
        Hr();

        Hdr("Movement");
        GUILayout.Label("Speed:");
        _cfg.speedMultiplier = GUILayout.HorizontalSlider(_cfg.speedMultiplier, 0.5f, 5f);
        GUILayout.Label($"{_cfg.speedMultiplier:F2}x");
        if (GUILayout.Button("Apply")) Cmd($"speed {_cfg.speedMultiplier * 7f}");
        Hr();

        Hdr("Money");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("+5K")) Cmd("money 5000");
        if (GUILayout.Button("+50K")) Cmd("money 50000");
        if (GUILayout.Button("+1M")) Cmd("money 1000000");
        GUILayout.EndHorizontal();
    }

    // ====== COMBAT TAB ======
    void TabCombat()
    {
        Hdr("Damage");
        _cfg.damageMultiplier = GUILayout.HorizontalSlider(_cfg.damageMultiplier, 0.1f, 10f);
        GUILayout.Label($"x{_cfg.damageMultiplier:F2}");
        SaveCfg();
        Hr();

        Hdr("Ammo");
        _noAmmo = GUILayout.Toggle(_noAmmo, "Infinite Ammo");
        NoAmmo(_noAmmo);
        if (GUILayout.Button("Refill Ammo")) Cmd("ammo");
        Hr();

        Hdr("Perks & Blessings");
        // Use SceneConsole's pre-wired blessings
        var sc = GSC();
        if (sc != null)
        {
            // Get all BlessingsBase fields from SceneConsole
            var bFields = new[] { "fireSale", "warding", "maxAmmo", "smite", "x2", "insta", "damageBarriers" };
            var bLabels = new[] { "Fire Sale", "Warding", "Max Ammo", "Smite", "2x Points", "Insta-Kill", "Dmg Barriers" };
            var bType = Assembly.Load("Assembly-CSharp").GetType("BlessingsBase");

            for (int i = 0; i < bFields.Length; i++)
            {
                var f = _TSC.GetField(bFields[i], BindingFlags.Public | BindingFlags.Instance);
                if (f == null) continue;
                var bless = f.GetValue(sc);
                bool has = bless != null;
                // Check if blessing is already active on player (can't really know, just show spawn button)
                if (GUILayout.Button($"Spawn: {bLabels[i]}"))
                {
                    if (bless != null && bType != null)
                    {
                        foreach (Component p in Object.FindObjectsOfType(_TPlayer))
                        {
                            var adm = Object.FindObjectOfType(
                                Type.GetType("AgentDropManager, Assembly-CSharp")) as Component;
                            if (adm != null)
                            {
                                adm.GetType().GetMethod("ForceSpawn", new[] { bType, typeof(Vector3) })
                                    ?.Invoke(adm, new object[] { bless,
                                        p.transform.position + p.transform.forward * 4f + Vector3.up * 1.5f });
                            }
                            break;
                        }
                    }
                }
            }
        }
        else GUILayout.Label("Enter a game to access blessings");
    }

    // ====== WORLD TAB ======
    void TabWorld()
    {
        Hdr("Rounds");
        if (GUILayout.Button("Force Next Wave", GUILayout.Height(30)))
            Cmd("round");
        Hr();

        Hdr("Doors");
        if (GUILayout.Button("Open All Doors", GUILayout.Height(30)))
            Cmd("doors");
        Hr();

        Hdr("Spawning");
        var sc = GSC();
        bool ss = false;
        if (sc != null)
        {
            var p = _TSC?.GetProperty("StopSpawning");
            if (p != null) ss = (bool)p.GetValue(sc, null);
        }
        bool ns = GUILayout.Toggle(ss, "Stop Enemy Spawning");
        if (ns != ss)
        {
            var p = _TSC?.GetProperty("StopSpawning");
            if (p != null) p.SetValue(GSC(), ns, null);
        }
        Hr();

        Hdr("Time");
        float ts = Time.timeScale;
        ts = GUILayout.HorizontalSlider(ts, 0.1f, 5f);
        if (Mathf.Abs(ts - Time.timeScale) > 0.01f) Time.timeScale = ts;
        GUILayout.Label($"{Time.timeScale:F2}x");
        if (GUILayout.Button("Reset 1x")) Time.timeScale = 1f;
    }

    // ====== CONFIG TAB ======
    void TabConfig()
    {
        Hdr("Config");
        if (GUILayout.Button("Reload game_config.json")) LoadCfg();
        Hr();

        Hdr("Console");
        _cmd = GUILayout.TextField(_cmd);
        if (GUILayout.Button("Exec") && !string.IsNullOrEmpty(_cmd)) { Cmd(_cmd.Trim()); _cmd = ""; }
        Hr();

        Hdr("Commands");
        GUILayout.Label("godmode — toggle invincibility");
        GUILayout.Label("ufo / noclip — toggle flight modes");
        GUILayout.Label("money N — add N blood bucks");
        GUILayout.Label("ammo — refill ammo stash");
        GUILayout.Label("doors — open all doors");
        GUILayout.Label("heal — refill health");
        GUILayout.Label("round — force next wave");
        GUILayout.Label("speed N — set movement speed");
        GUILayout.Label("time N — set time scale (0.1-10)");
        GUILayout.Label("reload — reload config file");
    }

    void Hdr(string s) { var st = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold }; GUILayout.Label(s, st); }

    object GSC()
    {
        try
        {
            var f = _TSC?.GetField("instance", BindingFlags.Public | BindingFlags.Static);
            return f?.GetValue(null);
        }
        catch { return null; }
    }

    // ===================================================================
    // COMMANDS
    // ===================================================================
    void Cmd(string c)
    {
        var p = c.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length == 0) return;
        switch (p[0].ToLower())
        {
            case "godmode": _god = !_god; break;
            case "ufo": _ufo = !_ufo; _nc = false; TglFly(); break;
            case "noclip": _nc = !_nc; _ufo = false; TglFly(); break;
            case "money": GMoney(int.TryParse(p.Length > 1 ? p[1] : "", out int m) ? m : 5000); break;
            case "ammo": GAmmo(); break;
            case "doors": GDoors(); break;
            case "heal": GHeal(); break;
            case "round":
                try { var wm = Object.FindObjectOfType(_TWM) as Component; _TWM.GetMethod("NewWave")?.Invoke(wm, null); } catch { }
                break;
            case "speed": if (p.Length > 1 && float.TryParse(p[1], out float s)) GSpeed(s); break;
            case "time": if (p.Length > 1 && float.TryParse(p[1], out float t)) Time.timeScale = Mathf.Clamp(t, 0.1f, 10f); break;
            case "reload": LoadCfg(); break;
            default: Debug.Log("[BRC] ? " + p[0]); break;
        }
    }

    void TglFly()
    {
        try
        {
            foreach (Component p in Object.FindObjectsOfType(_TPlayer))
            {
                var cc = p.GetComponent<CharacterController>();
                if (cc != null) { cc.enabled = !(_nc || _ufo); cc.detectCollisions = !(_nc || _ufo); }
                var rb = p.GetComponent<Rigidbody>();
                if (rb != null) rb.useGravity = !(_nc || _ufo);
                var pm = p.GetComponent("PlayerMovement");
                if (pm != null) pm.GetType().GetProperty("enabled")?.SetValue(pm, !(_nc || _ufo), null);
                break;
            }
        }
        catch { }
    }

    void NoAmmo(bool v) { try { var f = _TGun?.GetField("usingAmmo", BindingFlags.Public | BindingFlags.Instance); foreach (object g in Object.FindObjectsOfType(_TGun)) f?.SetValue(g, v); } catch { } }
    void GMoney(int a) { try { var m = _TBB?.GetMethod("GainBucksDebug", new[] { typeof(int) }); foreach (object o in Object.FindObjectsOfType(_TBB)) m?.Invoke(o, new object[] { a }); } catch { } }
    void GAmmo() { try { var r = _TGun?.GetMethod("RefillStash", Type.EmptyTypes); foreach (object g in Object.FindObjectsOfType(_TGun)) r?.Invoke(g, null); } catch { } }
    void GDoors() { try { var m = _TDI?.GetMethod("FinishOpen"); foreach (object d in Object.FindObjectsOfType(_TDI)) m?.Invoke(d, null); } catch { } }
    void GHeal() { try { var mx = _THealth?.GetProperty("MaxHealth"); var cu = _THealth?.GetProperty("CurrentHealth"); foreach (object o in Object.FindObjectsOfType(_THealth)) { var v = mx.GetValue(o, null); cu.SetValue(o, v, null); } } catch { } }
    void GSpeed(float v) { try { foreach (Component p in Object.FindObjectsOfType(_TPlayer)) { var sa = p.GetComponent(_TSA); _TSA.GetMethod("ChangeStatValue", new[] { typeof(string), typeof(float), typeof(bool) })?.Invoke(sa, new object[] { "MovementSpeed", v, true }); } } catch { } }

    IEnumerator LateMoney()
    {
        yield return new WaitForSeconds(2f);
        var m = _TBB?.GetMethod("GainBucksDebug", new[] { typeof(int) });
        foreach (object o in Object.FindObjectsOfType(_TBB)) m?.Invoke(o, new object[] { (int)_cfg.startingMoney });
    }

    // ===================================================================
    // CONFIG
    // ===================================================================
    void Watcher() { try { _watcher = new FileSystemWatcher(Path.GetDirectoryName(_configPath), "game_config.json") { NotifyFilter = NotifyFilters.LastWrite }; _watcher.Changed += OC; _watcher.Created += OC; _watcher.EnableRaisingEvents = true; } catch { } }
    static void OC(object s, FileSystemEventArgs e) { if (_reloading) return; _reloading = true; try { System.Threading.Thread.Sleep(200); LoadCfg(); } finally { _reloading = false; } }
    static void LoadCfg() { if (!File.Exists(_configPath)) { _cfg = new GameConfig(); SaveCfg(); return; }
        try { var ju = Type.GetType("UnityEngine.JsonUtility, UnityEngine"); var fj = ju?.GetMethod("FromJson", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null)?.MakeGenericMethod(typeof(GameConfig)); _cfg = (GameConfig)fj?.Invoke(null, new object[] { File.ReadAllText(_configPath) }); } catch { _cfg = new GameConfig(); } }
    static void SaveCfg() { if (_cfg == null) return; try { var ju = Type.GetType("UnityEngine.JsonUtility, UnityEngine"); var tj = ju?.GetMethod("ToJson", new[] { typeof(object), typeof(bool) }); File.WriteAllText(_configPath, (string)tj?.Invoke(null, new object[] { _cfg, true })); } catch { } }
}

[Serializable] public class GameConfig { public float overrideHealth; public float startingMoney; public float speedMultiplier = 1f; public float damageMultiplier = 1f; }
