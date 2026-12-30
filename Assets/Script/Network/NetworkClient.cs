using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

[Serializable]
public class ModeConfigData
{
    public bool enableOnline;
}

[Serializable]
public class AuthRequestData
{
    public string username;
    public string password;
}

[Serializable]
public class AuthResponseData
{
    public bool ok;
    public string message;
    public string username;
    public int best_score;
    public int max_level;
    public int total_kills;
    public int latest_event_id;
}

[Serializable]
public class PeerClientInfo
{
    public string username;
    public string scene;
    public string raw_scene;
    public int hp;
    public int max_hp;
    public int score;
    public int kills;
    public float px;
    public float py;
    public float pz;
    public float ry;
    public int anim;
}

[Serializable]
public class ServerEventItem
{
    public int id;
    public string time;
    public string sender;
    public string target;
    public string type;
    public string message;
    public int value;
}

[Serializable]
public class HeartbeatRequestData
{
    public string username;
    public string scene;
    public string raw_scene;
    public float hp;
    public float max_hp;
    public int score;
    public int kills;
    public float px;
    public float py;
    public float pz;
    public float ry;
    public int anim;
    public int last_event_id;
}

[Serializable]
public class HeartbeatResponseData
{
    public bool ok;
    public int latest_event_id;
    public PeerClientInfo[] peers;
    public ServerEventItem[] events;
}

[Serializable]
public class SaveRecordRequestData
{
    public string username;
    public int level_reached;
    public int score;
    public int kills;
    public int delta_kills;
    public float clear_time;
    public string result;
    public bool save_history;
}

[Serializable]
public class SaveRecordResponseData
{
    public bool ok;
    public string message;
    public int best_score;
    public int max_level;
}

[Serializable]
public class InteractRequestData
{
    public string sender;
    public string target;
    public string type;
    public string message;
    public int value;
}

[Serializable]
public class SimpleResponseData
{
    public bool ok;
    public string message;
}

[Serializable]
public class LeaderboardUserItem
{
    public string username;
    public int best_score;
    public int max_level;
    public int total_kills;
    public int play_count;
    public string last_login;
}

[Serializable]
public class LeaderboardResponseData
{
    public bool ok;
    public LeaderboardUserItem[] leaders;
}

/// <summary>
/// 网络通信客户端管理器（单例常驻）
/// 负责与 Python + SQLite 服务器进行 HTTP/JSON 异步通信，实现多客户端状态同步、云端存档与双端远程互动
/// </summary>
public class NetworkClient : MonoBehaviour
{
    public static NetworkClient Instance { get; private set; }

    public string serverUrl = "http://127.0.0.1:18088";
    public bool OnlineModeEnabled { get; private set; } = false;
    public bool IsLoggedIn { get; private set; }
    public bool IsOfflineMode { get; private set; }
    public bool IsServerConnected { get; private set; }
    public string CurrentUser { get; private set; } = "";
    public int BestScore { get; private set; }
    public int MaxUnlockedLevel { get; private set; } = 1;
    public int TotalKills { get; private set; }

    public List<PeerClientInfo> OnlinePeers { get; private set; } = new List<PeerClientInfo>();
    public List<LeaderboardUserItem> Leaderboard { get; private set; } = new List<LeaderboardUserItem>();
    public List<string> BroadcastFeed { get; private set; } = new List<string>();

    private int _lastEventId = 0;
    private float _heartbeatTimer = 0f;
    private bool _heartbeatInFlight = false;
    private float _supportCooldown = 0f;
    private StartPlayer _cachedStartPlayer;
    private string _cachedSceneName = "";

    public float SupportCooldownRemaining => Mathf.Max(0f, _supportCooldown);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        Application.runInBackground = true;
        LoadModeConfig();
    }

    private void LoadModeConfig()
    {
        try
        {
            string cfgPath = Path.Combine(Application.streamingAssetsPath, "mode_config.json");
            if (File.Exists(cfgPath))
            {
                string json = File.ReadAllText(cfgPath, Encoding.UTF8);
                ModeConfigData cfg = JsonUtility.FromJson<ModeConfigData>(json);
                if (cfg != null)
                {
                    OnlineModeEnabled = cfg.enableOnline;
                }
            }
        }
        catch (Exception)
        {
            OnlineModeEnabled = false;
        }
    }

    public void SetOnlineMode(bool enabled)
    {
        OnlineModeEnabled = enabled;
    }

    private void Update()
    {
        if (_supportCooldown > 0f)
        {
            _supportCooldown -= Time.unscaledDeltaTime;
        }

        if (OnlineModeEnabled && IsLoggedIn && !IsOfflineMode)
        {
            _heartbeatTimer -= Time.unscaledDeltaTime;
            if (_heartbeatTimer <= 0f && !_heartbeatInFlight)
            {
                _heartbeatTimer = 0.08f; // ~12.5Hz 同屏实时位置与动画同步
                StartCoroutine(SendHeartbeatRoutine());
            }

            // 双客户端联机快捷键：H 键远程给另一客户端队友回血，G 键发送联机战况助威，J 键发送 SOS 求救信号
            if (Input.GetKeyDown(KeyCode.H) && _supportCooldown <= 0f)
            {
                SendSupportHeal(30);
            }
            if (Input.GetKeyDown(KeyCode.G))
            {
                SendCheerBroadcast();
            }
            if (Input.GetKeyDown(KeyCode.J))
            {
                SendSosBroadcast();
            }
        }
    }

    public void EnableOfflineMode()
    {
        IsOfflineMode = true;
        IsLoggedIn = true;
        CurrentUser = "离线测试员";
        PushLocalFeed("[系统] 已进入离线单机练习模式（连接服务器可体验双客户端联机与数据库存档）");
    }

    public void Register(string username, string password, Action<bool, string> callback)
    {
        var req = new AuthRequestData { username = username, password = password };
        StartCoroutine(PostJsonRoutine("/api/register", JsonUtility.ToJson(req), (ok, json) =>
        {
            if (!ok)
            {
                callback?.Invoke(false, $"无法连接服务器（{json}），请确认已运行 Server/启动服务器.bat");
                return;
            }
            var resp = JsonUtility.FromJson<AuthResponseData>(json);
            if (resp != null && resp.ok)
            {
                OnAuthSuccess(resp);
                callback?.Invoke(true, resp.message);
            }
            else
            {
                callback?.Invoke(false, resp != null ? resp.message : "注册失败");
            }
        }));
    }

    public void Login(string username, string password, Action<bool, string> callback)
    {
        var req = new AuthRequestData { username = username, password = password };
        StartCoroutine(PostJsonRoutine("/api/login", JsonUtility.ToJson(req), (ok, json) =>
        {
            if (!ok)
            {
                callback?.Invoke(false, $"无法连接服务器（{json}），请确认已运行 Server/启动服务器.bat");
                return;
            }
            var resp = JsonUtility.FromJson<AuthResponseData>(json);
            if (resp != null && resp.ok)
            {
                OnAuthSuccess(resp);
                callback?.Invoke(true, resp.message);
            }
            else
            {
                callback?.Invoke(false, resp != null ? resp.message : "登录失败");
            }
        }));
    }

    private void OnAuthSuccess(AuthResponseData resp)
    {
        IsOfflineMode = false;
        IsLoggedIn = true;
        IsServerConnected = true;
        CurrentUser = resp.username;
        BestScore = resp.best_score;
        MaxUnlockedLevel = Mathf.Max(1, resp.max_level);
        TotalKills = resp.total_kills;
        _lastEventId = Mathf.Max(0, resp.latest_event_id - 1);
        _heartbeatTimer = 0.1f;
        RefreshLeaderboard();
    }

    private IEnumerator SendHeartbeatRoutine()
    {
        float curHp = 200f;
        float maxHp = 200f;
        int curScore = 0;
        int curKills = 0;

        float px = 0f, py = 0f, pz = 0f, ry = 0f;
        int animState = 0;
        string rawScene = SceneManager.GetActiveScene().name;
        if (_cachedSceneName != rawScene)
        {
            _cachedSceneName = rawScene;
            _cachedStartPlayer = FindObjectOfType<StartPlayer>();
        }

        Transform localTf = null;
        Animator localAnim = null;
        if (GameManager.Instance != null)
        {
            curScore = GameManager.Instance.CurrentScore;
            curKills = GameManager.Instance.TotalSessionKills;
            if (GameManager.Instance.playerControl != null)
            {
                curHp = Mathf.Max(0f, GameManager.Instance.playerControl.CurrentHp);
                maxHp = Mathf.Max(1f, GameManager.Instance.playerControl.maxHp);
                localTf = GameManager.Instance.playerControl.transform;
                localAnim = GameManager.Instance.playerControl.GetComponent<Animator>();
            }
        }
        if (localTf == null && _cachedStartPlayer != null)
        {
            localTf = _cachedStartPlayer.transform;
            localAnim = _cachedStartPlayer.GetComponent<Animator>();
        }

        if (localTf != null)
        {
            Vector3 p = localTf.position;
            px = p.x; py = p.y; pz = p.z;
            ry = localTf.eulerAngles.y;
        }
        if (localAnim != null)
        {
            AnimatorStateInfo st = localAnim.GetCurrentAnimatorStateInfo(0);
            if (curHp <= 0f || st.IsName("Die")) animState = 4;
            else if (st.IsName("Attack01") || st.IsName("Attack02")) animState = 3;
            else
            {
                float spd = localAnim.GetFloat("speed");
                bool isRun = false;
                foreach (var param in localAnim.parameters)
                {
                    if (param.name == "run" && param.type == AnimatorControllerParameterType.Bool)
                    {
                        isRun = localAnim.GetBool("run");
                        break;
                    }
                }
                if (spd > 0.1f) animState = isRun ? 2 : 1;
                else animState = 0;
            }
        }

        var req = new HeartbeatRequestData
        {
            username = CurrentUser,
            scene = GetReadableSceneName(),
            raw_scene = rawScene,
            hp = curHp,
            max_hp = maxHp,
            score = curScore,
            kills = curKills,
            px = px,
            py = py,
            pz = pz,
            ry = ry,
            anim = animState,
            last_event_id = _lastEventId
        };

        _heartbeatInFlight = true;
        yield return PostJsonRoutine("/api/heartbeat", JsonUtility.ToJson(req), (ok, json) =>
        {
            _heartbeatInFlight = false;
            IsServerConnected = ok;
            if (!ok || string.IsNullOrEmpty(json)) return;

            var resp = JsonUtility.FromJson<HeartbeatResponseData>(json);
            if (resp == null || !resp.ok) return;

            _lastEventId = Mathf.Max(_lastEventId, resp.latest_event_id);

            OnlinePeers.Clear();
            if (resp.peers != null)
            {
                OnlinePeers.AddRange(resp.peers);
            }

            if (resp.events != null)
            {
                foreach (var ev in resp.events)
                {
                    HandleServerEvent(ev);
                }
            }
        });
    }

    private void HandleServerEvent(ServerEventItem ev)
    {
        if (ev == null) return;
        PushLocalFeed($"[{ev.time}] {ev.message}");
        EventCenter.Publish("ServerBanner", ev.message);

        // 如果收到另一个客户端发给自己的远程回血支援
        if (ev.type == "heal" && ev.target == CurrentUser && ev.sender != CurrentUser)
        {
            if (GameManager.Instance != null && GameManager.Instance.playerControl != null)
            {
                GameManager.Instance.playerControl.ReceiveRemoteHeal(ev.value, ev.sender);
            }
        }
    }

    public void UploadProgressAndScore(int levelReached, int score, int sessionKills, int deltaKills, float elapsedSeconds, string result, bool saveHistory)
    {
        if (!OnlineModeEnabled || !IsLoggedIn || IsOfflineMode) return;

        var req = new SaveRecordRequestData
        {
            username = CurrentUser,
            level_reached = levelReached,
            score = score,
            kills = sessionKills,
            delta_kills = deltaKills,
            clear_time = elapsedSeconds,
            result = result,
            save_history = saveHistory
        };

        StartCoroutine(PostJsonRoutine("/api/save_record", JsonUtility.ToJson(req), (ok, json) =>
        {
            if (!ok || string.IsNullOrEmpty(json)) return;
            var resp = JsonUtility.FromJson<SaveRecordResponseData>(json);
            if (resp != null && resp.ok)
            {
                BestScore = Mathf.Max(BestScore, resp.best_score);
                MaxUnlockedLevel = Mathf.Max(MaxUnlockedLevel, resp.max_level);
                RefreshLeaderboard();
            }
        }));
    }

    public void SendSupportHeal(int healValue = 30)
    {
        if (!IsLoggedIn || IsOfflineMode) return;
        _supportCooldown = 5f;
        var req = new InteractRequestData
        {
            sender = CurrentUser,
            target = "",
            type = "heal",
            value = healValue,
            message = ""
        };
        StartCoroutine(PostJsonRoutine("/api/interact", JsonUtility.ToJson(req), (ok, json) =>
        {
            if (!ok)
            {
                EventCenter.Publish("ServerBanner", "服务器连接断开，支援发送失败");
                return;
            }
            var resp = JsonUtility.FromJson<SimpleResponseData>(json);
            if (resp != null && !resp.ok)
            {
                _supportCooldown = 0.5f;
                EventCenter.Publish("ServerBanner", resp.message);
            }
        }));
    }

    public void SendCheerBroadcast()
    {
        if (!IsLoggedIn || IsOfflineMode) return;
        string sceneName = GetReadableSceneName();
        int curScore = GameManager.Instance != null ? GameManager.Instance.CurrentScore : 0;
        var req = new InteractRequestData
        {
            sender = CurrentUser,
            target = "*",
            type = "cheer",
            value = 0,
            message = $"正在【{sceneName}】奋战（当前 {curScore} 分），大家加油！"
        };
        StartCoroutine(PostJsonRoutine("/api/interact", JsonUtility.ToJson(req), null));
    }

    public void SendSosBroadcast()
    {
        if (!IsLoggedIn || IsOfflineMode) return;
        string sceneName = GetReadableSceneName();
        int curHp = 200;
        if (GameManager.Instance != null && GameManager.Instance.playerControl != null)
        {
            curHp = Mathf.RoundToInt(Mathf.Max(0f, GameManager.Instance.playerControl.CurrentHp));
        }
        var req = new InteractRequestData
        {
            sender = CurrentUser,
            target = "*",
            type = "sos",
            value = curHp,
            message = $"紧急求救！我在【{sceneName}】仅剩 {curHp} HP，请求队友按 [H] 支援回血！"
        };
        StartCoroutine(PostJsonRoutine("/api/interact", JsonUtility.ToJson(req), null));
    }

    public void RefreshLeaderboard(Action callback = null)
    {
        if (IsOfflineMode) return;
        StartCoroutine(GetJsonRoutine("/api/leaderboard", (ok, json) =>
        {
            if (ok && !string.IsNullOrEmpty(json))
            {
                var resp = JsonUtility.FromJson<LeaderboardResponseData>(json);
                if (resp != null && resp.ok && resp.leaders != null)
                {
                    Leaderboard.Clear();
                    Leaderboard.AddRange(resp.leaders);
                }
            }
            callback?.Invoke();
        }));
    }

    public void PushLocalFeed(string line)
    {
        BroadcastFeed.Add(line);
        if (BroadcastFeed.Count > 6)
        {
            BroadcastFeed.RemoveAt(0);
        }
    }

    private string GetReadableSceneName()
    {
        string s = SceneManager.GetActiveScene().name;
        if (s == "StartGamescene") return "开始大厅";
        if (s == "Gamescene1") return "第一关·浮空林地";
        if (s == "Gamescene2") return "第二关·弹跳群岛";
        return s;
    }

    private IEnumerator PostJsonRoutine(string endpoint, string jsonBody, Action<bool, string> callback)
    {
        string url = serverUrl.TrimEnd('/') + endpoint;
        using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);
            req.uploadHandler = new UploadHandlerRaw(bodyRaw);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 5;

            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                callback?.Invoke(true, req.downloadHandler.text);
            }
            else
            {
                callback?.Invoke(false, req.error);
            }
        }
    }

    private IEnumerator GetJsonRoutine(string endpoint, Action<bool, string> callback)
    {
        string url = serverUrl.TrimEnd('/') + endpoint;
        using (UnityWebRequest req = UnityWebRequest.Get(url))
        {
            req.timeout = 5;
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                callback?.Invoke(true, req.downloadHandler.text);
            }
            else
            {
                callback?.Invoke(false, req.error);
            }
        }
    }
}
