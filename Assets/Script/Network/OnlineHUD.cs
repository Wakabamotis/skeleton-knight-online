using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 网络版全自动联机 UI 界面（零场景耦合，启动自动挂载并跨场景常驻）
/// 包含：账号注册/登录界面、顶部实时积分与广播横幅、右上角双客户端联机状态面板、SQLite 全服排行榜弹窗
/// </summary>
public class OnlineHUD : MonoBehaviour
{
    public static OnlineHUD Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject sysObj = new GameObject("[NetworkSystem]");
        DontDestroyOnLoad(sysObj);
        if (sysObj.GetComponent<NetworkClient>() == null)
        {
            sysObj.AddComponent<NetworkClient>();
        }
        sysObj.AddComponent<OnlineHUD>();
    }

    private string _inputUrl = "http://127.0.0.1:8080";
    private string _inputUser = "player1";
    private string _inputPass = "123456";
    private string _authTip = "请先启动 Server/启动服务器.bat，再注册或登录账号";
    private bool _authTipIsError = false;
    private bool _isAuthPending = false;

    private bool _showLeaderboard = false;
    private string _bannerMsg = "";
    private float _bannerTimer = 0f;

    private bool _stylesReady = false;
    private Texture2D _panelTex;
    private Texture2D _headerTex;
    private Texture2D _btnTex;
    private Texture2D _btnHoverTex;
    private Texture2D _hpBgTex;
    private Texture2D _hpFillTex;
    private Texture2D _bannerTex;

    private GUIStyle _windowStyle;
    private GUIStyle _titleStyle;
    private GUIStyle _labelStyle;
    private GUIStyle _smallStyle;
    private GUIStyle _inputStyle;
    private GUIStyle _btnStyle;
    private GUIStyle _bannerStyle;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        EventCenter.Subscribe("ServerBanner", OnServerBanner);
    }

    private void OnDestroy()
    {
        EventCenter.Unsubscribe("ServerBanner", OnServerBanner);
    }

    private void OnServerBanner(object payload)
    {
        if (payload != null)
        {
            _bannerMsg = payload.ToString();
            _bannerTimer = 5.0f;
        }
    }

    private void Update()
    {
        if (_bannerTimer > 0f)
        {
            _bannerTimer -= Time.unscaledDeltaTime;
        }

        if (NetworkClient.Instance == null) return;

        // 隐藏应急快捷键 F10：无需重打包即可在【16周纯净单机模式】与【17周网络+数据库模式】之间一键切换
        if (Input.GetKeyDown(KeyCode.F10))
        {
            bool nextMode = !NetworkClient.Instance.OnlineModeEnabled;
            NetworkClient.Instance.SetOnlineMode(nextMode);
            _showLeaderboard = false;
            if (!nextMode)
            {
                RestoreCursorState();
            }
        }

        // 16周纯净单机模式下完全隐藏所有联网 UI，不干预原版鼠标与按键逻辑
        if (!NetworkClient.Instance.OnlineModeEnabled)
        {
            return;
        }

        if (NetworkClient.Instance.IsLoggedIn)
        {
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                _showLeaderboard = !_showLeaderboard;
                if (_showLeaderboard)
                {
                    NetworkClient.Instance.RefreshLeaderboard();
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else
                {
                    RestoreCursorState();
                }
            }
        }
        else
        {
            // 未登录前保持鼠标可见可点击
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void RestoreCursorState()
    {
        string scene = SceneManager.GetActiveScene().name;
        bool isBattle = scene != "StartGamescene";
        bool pausedOrOver = Time.timeScale == 0f;
        if (isBattle && !pausedOrOver)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private Texture2D MakeTex(Color col)
    {
        Texture2D tex = new Texture2D(2, 2);
        Color[] pix = new Color[4] { col, col, col, col };
        tex.SetPixels(pix);
        tex.Apply();
        return tex;
    }

    private void InitStyles()
    {
        if (_stylesReady) return;
        _stylesReady = true;

        _panelTex = MakeTex(new Color(0.08f, 0.11f, 0.18f, 0.90f));
        _headerTex = MakeTex(new Color(0.14f, 0.22f, 0.36f, 0.95f));
        _btnTex = MakeTex(new Color(0.16f, 0.42f, 0.68f, 0.95f));
        _btnHoverTex = MakeTex(new Color(0.22f, 0.55f, 0.86f, 1.0f));
        _hpBgTex = MakeTex(new Color(0.25f, 0.12f, 0.14f, 0.9f));
        _hpFillTex = MakeTex(new Color(0.18f, 0.78f, 0.42f, 0.95f));
        _bannerTex = MakeTex(new Color(0.12f, 0.32f, 0.24f, 0.92f));

        _windowStyle = new GUIStyle(GUI.skin.box)
        {
            normal = { background = _panelTex, textColor = Color.white },
            padding = new RectOffset(14, 14, 12, 12)
        };

        _titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 17,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = new Color(0.35f, 0.82f, 1f) }
        };

        _labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            richText = true,
            wordWrap = true,
            normal = { textColor = new Color(0.92f, 0.95f, 0.98f) }
        };

        _smallStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            richText = true,
            wordWrap = true,
            normal = { textColor = new Color(0.75f, 0.82f, 0.90f) }
        };

        _inputStyle = new GUIStyle(GUI.skin.textField)
        {
            fontSize = 14,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(8, 8, 4, 4)
        };

        _btnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            normal = { background = _btnTex, textColor = Color.white },
            hover = { background = _btnHoverTex, textColor = Color.white },
            active = { background = _headerTex, textColor = Color.white }
        };

        _bannerStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            richText = true,
            alignment = TextAnchor.MiddleCenter,
            normal = { background = _bannerTex, textColor = new Color(0.95f, 1f, 0.85f) }
        };
    }

    private void OnGUI()
    {
        NetworkClient net = NetworkClient.Instance;
        if (net == null || !net.OnlineModeEnabled) return;

        InitStyles();

        if (!net.IsLoggedIn)
        {
            DrawAuthWindow(net);
            return;
        }

        DrawTopScoreBar(net);
        DrawPeersPanel(net);

        if (_bannerTimer > 0f && !string.IsNullOrEmpty(_bannerMsg))
        {
            GUI.Box(new Rect(Screen.width * 0.5f - 260f, 48f, 520f, 34f), "★ " + _bannerMsg, _bannerStyle);
        }

        if (_showLeaderboard)
        {
            DrawLeaderboardModal(net);
        }
    }

    private void DrawAuthWindow(NetworkClient net)
    {
        float w = 430f;
        float h = 345f;
        Rect rect = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.Box(rect, GUIContent.none, _windowStyle);

        GUILayout.BeginArea(new Rect(rect.x + 18f, rect.y + 14f, rect.width - 36f, rect.height - 28f));
        GUILayout.Label("《骷髅小兵打狗头骑士》网络版 · 登录中心", _titleStyle);
        GUILayout.Space(8f);

        GUILayout.Label("服务器地址 (Python + SQLite 服务端)：", _smallStyle);
        _inputUrl = GUILayout.TextField(_inputUrl, _inputStyle, GUILayout.Height(26f));
        net.serverUrl = _inputUrl;

        GUILayout.Space(6f);
        GUILayout.BeginHorizontal();
        GUILayout.Label("快捷切换测试号：", _smallStyle, GUILayout.Width(105f));
        if (GUILayout.Button("填入 客户端1 (player1)", _btnStyle, GUILayout.Height(24f)))
        {
            _inputUser = "player1";
            _inputPass = "123456";
        }
        if (GUILayout.Button("填入 客户端2 (player2)", _btnStyle, GUILayout.Height(24f)))
        {
            _inputUser = "player2";
            _inputPass = "123456";
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(6f);
        GUILayout.Label("玩家账号：", _smallStyle);
        _inputUser = GUILayout.TextField(_inputUser, _inputStyle, GUILayout.Height(26f));

        GUILayout.Label("登录密码：", _smallStyle);
        _inputPass = GUILayout.PasswordField(_inputPass, '*', _inputStyle, GUILayout.Height(26f));

        GUILayout.Space(10f);
        GUI.enabled = !_isAuthPending;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(_isAuthPending ? "请求处理中..." : "登录账号", _btnStyle, GUILayout.Height(34f)))
        {
            if (ValidateAuthInputs(out string err))
            {
                _isAuthPending = true;
                _authTip = "正在连接服务器验证账号...";
                _authTipIsError = false;
                net.Login(_inputUser.Trim(), _inputPass.Trim(), (ok, msg) =>
                {
                    _isAuthPending = false;
                    _authTip = msg;
                    _authTipIsError = !ok;
                    if (ok) RestoreCursorState();
                });
            }
            else
            {
                _authTip = err;
                _authTipIsError = true;
            }
        }
        if (GUILayout.Button(_isAuthPending ? "请稍候..." : "注册新账号", _btnStyle, GUILayout.Height(34f)))
        {
            if (ValidateAuthInputs(out string err))
            {
                _isAuthPending = true;
                _authTip = "正在提交注册信息至 SQLite 数据库...";
                _authTipIsError = false;
                net.Register(_inputUser.Trim(), _inputPass.Trim(), (ok, msg) =>
                {
                    _isAuthPending = false;
                    _authTip = msg;
                    _authTipIsError = !ok;
                    if (ok) RestoreCursorState();
                });
            }
            else
            {
                _authTip = err;
                _authTipIsError = true;
            }
        }
        GUILayout.EndHorizontal();
        GUI.enabled = true;

        GUILayout.Space(6f);
        if (GUILayout.Button("离线单机练习模式（无需服务器）", GUI.skin.button, GUILayout.Height(24f)))
        {
            net.EnableOfflineMode();
            RestoreCursorState();
        }

        GUILayout.Space(6f);
        string colorHex = _authTipIsError ? "#ff7b7b" : "#7ee787";
        GUILayout.Label($"<color={colorHex}>{_authTip}</color>", _smallStyle);
        GUILayout.EndArea();
    }

    private bool ValidateAuthInputs(out string errorMessage)
    {
        string url = (_inputUrl ?? "").Trim();
        if (string.IsNullOrEmpty(url) || (!url.StartsWith("http://") && !url.StartsWith("https://")))
        {
            errorMessage = "服务器地址格式有误，需以 http:// 开头（例如 http://127.0.0.1:8080）";
            return false;
        }
        string u = (_inputUser ?? "").Trim();
        if (u.Length < 2)
        {
            errorMessage = "玩家账号不能为空，且长度至少为 2 个字符";
            return false;
        }
        string p = (_inputPass ?? "").Trim();
        if (p.Length < 3)
        {
            errorMessage = "登录密码不能为空，且长度至少为 3 个字符";
            return false;
        }
        errorMessage = "";
        return true;
    }

    private void DrawTopScoreBar(NetworkClient net)
    {
        int score = GameManager.Instance != null ? GameManager.Instance.CurrentScore : 0;
        int kills = GameManager.Instance != null ? GameManager.Instance.TotalSessionKills : 0;
        float elapsed = GameManager.Instance != null ? GameManager.Instance.SessionElapsedTime : 0f;

        Rect barRect = new Rect(12f, 10f, 540f, 32f);
        GUI.Box(barRect, GUIContent.none, _windowStyle);

        string modeTag = net.IsOfflineMode
            ? "<color=#fbbf24>[离线]</color>"
            : (net.IsServerConnected ? "<color=#4ade80>[在线已同步]</color>" : "<color=#f87171>[重连中]</color>");

        string text = $"{modeTag} 账号: <b>{net.CurrentUser}</b>  |  本局积分: <color=#38bdf8><b>{score}</b></color>  |  击杀: <b>{kills}</b>  |  最高分存档: <b>{net.BestScore}</b>  |  用时: {elapsed:F1}s";
        GUI.Label(new Rect(22f, 15f, 525f, 24f), text, _smallStyle);
    }

    private void DrawPeersPanel(NetworkClient net)
    {
        float w = 285f;
        int peerCount = Mathf.Max(1, net.OnlinePeers.Count);
        float h = 133f + peerCount * 42f;
        Rect rect = new Rect(Screen.width - w - 12f, 10f, w, h);
        GUI.Box(rect, GUIContent.none, _windowStyle);

        GUILayout.BeginArea(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, rect.height - 16f));
        GUILayout.Label($"<b>多客户端联机监控 ({net.OnlinePeers.Count} 人在线)</b>", _labelStyle);

        if (net.IsOfflineMode)
        {
            GUILayout.Label("当前为离线模式。开启服务器并双开客户端可体验实时联机支援！", _smallStyle);
        }
        else if (net.OnlinePeers.Count == 0)
        {
            GUILayout.Label("正在同步在线客户端列表...", _smallStyle);
        }
        else
        {
            foreach (var p in net.OnlinePeers)
            {
                bool isMe = p.username == net.CurrentUser;
                string tag = isMe ? "<color=#38bdf8>[本机]</color>" : "<color=#4ade80>[队友]</color>";
                GUILayout.Label($"{tag} <b>{p.username}</b> ({p.scene})  <color=#fbbf24>{p.score}分</color>", _smallStyle);

                Rect barBg = GUILayoutUtility.GetRect(rect.width - 24f, 12f);
                GUI.DrawTexture(barBg, _hpBgTex);
                float ratio = p.max_hp > 0 ? Mathf.Clamp01((float)p.hp / p.max_hp) : 0f;
                GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * ratio, barBg.height), _hpFillTex);
                GUI.Label(new Rect(barBg.x + 4f, barBg.y - 3f, barBg.width, 16f), $"HP: {p.hp}/{p.max_hp}", _smallStyle);
                GUILayout.Space(3f);
            }
        }

        GUILayout.Space(4f);
        string cdText = net.SupportCooldownRemaining > 0f ? $"({net.SupportCooldownRemaining:F0}s)" : "就绪";
        GUILayout.Label($"<color=#a5f3fc>[H] 远程支援队友+30HP {cdText}</color>", _smallStyle);
        GUILayout.Label("<color=#fca5a5>[J] 发送SOS求救</color>   <color=#cbd5e1>[G] 战况广播</color>", _smallStyle);
        GUILayout.Label("<color=#cbd5e1>[Tab] 查看 SQLite 全服排行榜</color>", _smallStyle);
        GUILayout.EndArea();
    }

    private void DrawLeaderboardModal(NetworkClient net)
    {
        float w = 520f;
        float h = 370f;
        Rect rect = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.Box(rect, GUIContent.none, _windowStyle);

        GUILayout.BeginArea(new Rect(rect.x + 18f, rect.y + 14f, rect.width - 36f, rect.height - 28f));
        GUILayout.Label("SQLite 数据库 · 全服积分排行榜 (Top 10)", _titleStyle);
        GUILayout.Space(6f);
        GUILayout.Label($"当前登录：<b>{net.CurrentUser}</b>  |  云端最高解锁：<b>第 {net.MaxUnlockedLevel} 关</b>  |  个人最高分：<b>{net.BestScore}</b>", _smallStyle);
        GUILayout.Space(8f);

        GUILayout.BeginHorizontal();
        GUILayout.Label("<b>排名</b>", _smallStyle, GUILayout.Width(45f));
        GUILayout.Label("<b>玩家账号</b>", _smallStyle, GUILayout.Width(120f));
        GUILayout.Label("<b>最高积分</b>", _smallStyle, GUILayout.Width(85f));
        GUILayout.Label("<b>最高关卡</b>", _smallStyle, GUILayout.Width(80f));
        GUILayout.Label("<b>总击杀数</b>", _smallStyle, GUILayout.Width(80f));
        GUILayout.EndHorizontal();

        if (net.Leaderboard.Count == 0)
        {
            GUILayout.Space(20f);
            GUILayout.Label("暂无排行数据（通关或击杀敌人后将自动写入 SQLite 数据库）", _labelStyle);
        }
        else
        {
            for (int i = 0; i < net.Leaderboard.Count; i++)
            {
                var item = net.Leaderboard[i];
                string hl = item.username == net.CurrentUser ? "#38bdf8" : "#e2e8f0";
                GUILayout.BeginHorizontal();
                GUILayout.Label($"<color={hl}>#{i + 1}</color>", _smallStyle, GUILayout.Width(45f));
                GUILayout.Label($"<color={hl}><b>{item.username}</b></color>", _smallStyle, GUILayout.Width(120f));
                GUILayout.Label($"<color=#fbbf24>{item.best_score}</color>", _smallStyle, GUILayout.Width(85f));
                GUILayout.Label($"第 {item.max_level} 关", _smallStyle, GUILayout.Width(80f));
                GUILayout.Label($"{item.total_kills}", _smallStyle, GUILayout.Width(80f));
                GUILayout.EndHorizontal();
            }
        }

        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("刷新数据库排行", _btnStyle, GUILayout.Height(30f)))
        {
            net.RefreshLeaderboard();
        }
        if (GUILayout.Button("关闭窗口 (Tab)", _btnStyle, GUILayout.Height(30f)))
        {
            _showLeaderboard = false;
            RestoreCursorState();
        }
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }
}
