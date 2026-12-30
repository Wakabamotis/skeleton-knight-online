using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 同屏多客户端远程玩家分身管理器（自动挂载在 [NetworkSystem] 常驻节点）
/// 当两名及以上玩家位于同一场景时，在 3D 地图中实时克隆并平滑插值同步队友的骨骼位置、朝向、挥砍动画与头顶名字血条
/// </summary>
public class RemotePlayerManager : MonoBehaviour
{
    public static RemotePlayerManager Instance { get; private set; }

    private readonly Dictionary<string, RemoteAvatarPuppet> _avatars = new Dictionary<string, RemoteAvatarPuppet>();
    private readonly HashSet<string> _activeUsers = new HashSet<string>();
    private readonly List<string> _toRemove = new List<string>();

    private StartPlayer _cachedStartPlayer;
    private string _lastSceneName = "";
    private GUIStyle _nameTagStyle;
    private Texture2D _tagBgTex;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        ClearAllAvatars();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ClearAllAvatars();
        _lastSceneName = scene.name;
        _cachedStartPlayer = FindObjectOfType<StartPlayer>();
    }

    private void ClearAllAvatars()
    {
        foreach (var kv in _avatars)
        {
            if (kv.Value != null)
            {
                Destroy(kv.Value.gameObject);
            }
        }
        _avatars.Clear();
    }

    private GameObject GetLocalPlayerTemplate()
    {
        if (GameManager.Instance != null && GameManager.Instance.playerControl != null)
        {
            return GameManager.Instance.playerControl.gameObject;
        }
        string curScene = SceneManager.GetActiveScene().name;
        if (_lastSceneName != curScene || _cachedStartPlayer == null)
        {
            _lastSceneName = curScene;
            _cachedStartPlayer = FindObjectOfType<StartPlayer>();
        }
        return _cachedStartPlayer != null ? _cachedStartPlayer.gameObject : null;
    }

    private void Update()
    {
        NetworkClient net = NetworkClient.Instance;
        if (net == null || !net.OnlineModeEnabled || !net.IsLoggedIn || net.IsOfflineMode)
        {
            if (_avatars.Count > 0) ClearAllAvatars();
            return;
        }

        string curScene = SceneManager.GetActiveScene().name;
        GameObject template = GetLocalPlayerTemplate();
        if (template == null) return;

        _activeUsers.Clear();
        foreach (var peer in net.OnlinePeers)
        {
            if (peer == null || string.IsNullOrEmpty(peer.username)) continue;
            if (peer.username == net.CurrentUser) continue;
            if (peer.raw_scene != curScene) continue;

            _activeUsers.Add(peer.username);
            if (!_avatars.TryGetValue(peer.username, out RemoteAvatarPuppet puppet) || puppet == null)
            {
                puppet = SpawnRemotePuppet(template, peer);
                _avatars[peer.username] = puppet;
            }
            puppet.ApplyNetworkState(peer);
        }

        _toRemove.Clear();
        foreach (var kv in _avatars)
        {
            if (!_activeUsers.Contains(kv.Key) || kv.Value == null)
            {
                _toRemove.Add(kv.Key);
            }
        }
        foreach (var key in _toRemove)
        {
            if (_avatars.TryGetValue(key, out RemoteAvatarPuppet p) && p != null)
            {
                Destroy(p.gameObject);
            }
            _avatars.Remove(key);
        }
    }

    private RemoteAvatarPuppet SpawnRemotePuppet(GameObject template, PeerClientInfo peer)
    {
        // PlayerControl 与 StartPlayer 仅实现 Start() 而无 Awake()，Instantiate 后立刻 DestroyImmediate 可零副作用剥离本地脚本，且不干扰本机 Animator
        GameObject clone = Instantiate(template, new Vector3(peer.px, peer.py, peer.pz), Quaternion.Euler(0f, peer.ry, 0f));

        clone.name = "[RemoteTeammate]_" + peer.username;
        clone.tag = "Untagged";
        SetLayerRecursively(clone, 0);

        // 剥离所有本地操控、物理碰撞与音频组件，仅保留 3D 骨骼模型、武器、动画器与头顶血条
        var pc = clone.GetComponent<PlayerControl>();
        if (pc != null) DestroyImmediate(pc);

        var sp = clone.GetComponent<StartPlayer>();
        if (sp != null) DestroyImmediate(sp);

        var rb = clone.GetComponent<Rigidbody>();
        if (rb != null) DestroyImmediate(rb);

        foreach (var col in clone.GetComponentsInChildren<Collider>(true))
        {
            DestroyImmediate(col);
        }
        foreach (var audio in clone.GetComponentsInChildren<AudioSource>(true))
        {
            DestroyImmediate(audio);
        }

        RemoteAvatarPuppet puppet = clone.AddComponent<RemoteAvatarPuppet>();
        puppet.Init(peer);
        return puppet;
    }

    private static void SetLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, layer);
        }
    }

    private void OnGUI()
    {
        if (_avatars.Count == 0 || Camera.main == null) return;
        NetworkClient net = NetworkClient.Instance;
        if (net == null || !net.OnlineModeEnabled || !net.IsLoggedIn || net.IsOfflineMode) return;

        if (_nameTagStyle == null)
        {
            _tagBgTex = new Texture2D(2, 2);
            Color c = new Color(0.05f, 0.16f, 0.24f, 0.82f);
            _tagBgTex.SetPixels(new Color[] { c, c, c, c });
            _tagBgTex.Apply();

            _nameTagStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = _tagBgTex, textColor = new Color(0.32f, 0.95f, 0.65f) }
            };
        }

        Camera cam = Camera.main;
        foreach (var kv in _avatars)
        {
            RemoteAvatarPuppet puppet = kv.Value;
            if (puppet == null) continue;
            Vector3 worldPos = puppet.transform.position + Vector3.up * 2.35f;
            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
            if (screenPos.z <= 0.1f) continue;

            float guiX = screenPos.x;
            float guiY = Screen.height - screenPos.y;
            string label = $"[队友] {puppet.Username}";
            Vector2 size = _nameTagStyle.CalcSize(new GUIContent(label));
            float w = Mathf.Max(84f, size.x + 14f);
            GUI.Box(new Rect(guiX - w * 0.5f, guiY - 22f, w, 22f), label, _nameTagStyle);
        }
    }
}

/// <summary>
/// 挂在远程队友 3D 骨骼分身上的平滑插值与动画驱动脚本
/// </summary>
public class RemoteAvatarPuppet : MonoBehaviour
{
    public string Username { get; private set; }

    private Animator _animator;
    private Slider _hpSlider;
    private Vector3 _targetPos;
    private Quaternion _targetRot;
    private int _lastAnimState = 0;
    private bool _hasRunParam = false;
    private bool _hasAttackParam = false;
    private bool _hasDieParam = false;
    private bool _hasSpeedParam = false;

    public void Init(PeerClientInfo peer)
    {
        Username = peer.username;
        _targetPos = new Vector3(peer.px, peer.py, peer.pz);
        _targetRot = Quaternion.Euler(0f, peer.ry, 0f);
        transform.position = _targetPos;
        transform.rotation = _targetRot;

        _animator = GetComponent<Animator>();
        if (_animator != null)
        {
            foreach (var p in _animator.parameters)
            {
                if (p.name == "speed") _hasSpeedParam = true;
                else if (p.name == "run") _hasRunParam = true;
                else if (p.name == "attack") _hasAttackParam = true;
                else if (p.name == "die") _hasDieParam = true;
            }
        }

        _hpSlider = GetComponentInChildren<Slider>(true);
        if (_hpSlider != null)
        {
            // 把队友头顶血条填充色改成青绿色，方便与本机主角区分
            if (_hpSlider.fillRect != null)
            {
                Image fillImg = _hpSlider.fillRect.GetComponent<Image>();
                if (fillImg != null) fillImg.color = new Color(0.18f, 0.85f, 0.55f, 1f);
            }
        }
    }

    public void ApplyNetworkState(PeerClientInfo peer)
    {
        _targetPos = new Vector3(peer.px, peer.py, peer.pz);
        _targetRot = Quaternion.Euler(0f, peer.ry, 0f);

        if (_hpSlider != null)
        {
            _hpSlider.maxValue = Mathf.Max(1, peer.max_hp);
            _hpSlider.value = Mathf.Clamp(peer.hp, 0, peer.max_hp);
        }

        if (_animator != null)
        {
            if (_hasSpeedParam) _animator.SetFloat("speed", (peer.anim == 1 || peer.anim == 2) ? 1f : 0f);
            if (_hasRunParam) _animator.SetBool("run", peer.anim == 2);
            if (peer.anim == 3 && _lastAnimState != 3 && _hasAttackParam)
            {
                _animator.SetTrigger("attack");
            }
            if (peer.anim == 4 && _lastAnimState != 4 && _hasDieParam)
            {
                _animator.SetTrigger("die");
            }
        }
        _lastAnimState = peer.anim;
    }

    private void Update()
    {
        float dist = Vector3.Distance(transform.position, _targetPos);
        if (dist > 8f)
        {
            // 跨平台瞬移或场景刚进入时直接吸附，避免拉丝
            transform.position = _targetPos;
        }
        else
        {
            transform.position = Vector3.Lerp(transform.position, _targetPos, Time.deltaTime * 14f);
        }
        transform.rotation = Quaternion.Slerp(transform.rotation, _targetRot, Time.deltaTime * 14f);

        if (_hpSlider != null && Camera.main != null)
        {
            _hpSlider.transform.LookAt(Camera.main.transform);
        }
    }

    // 静默接收挥剑动画关键帧事件，防止远程分身在 Console 报 AnimationEvent has no receiver
    public void AttackDetection()
    {
    }
}
