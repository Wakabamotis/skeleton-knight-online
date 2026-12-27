using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance; // 单例模式
    public string[] levelNames; // 关卡名字 0为开始界面 1为第一关 2为第二关 。。。。
    private int _currentLevelIndex = 0; // 当前关卡索引
    private int _enemyCount = 0; // 当前关卡敌人数量
    public GameObject transferPos; // 传送门
    public GameObject overPanel; // 结束面板
    public Text overText; // 结束面板文字
    public GameObject pausePanel; // 暂停面板
    
    public PlayerControl playerControl; // 玩家控制器

    // 新增：实时计分、击杀与通关计时系统（用于网络同步与 SQLite 数据库存档）
    public int CurrentScore { get; private set; }
    public int TotalSessionKills { get; private set; }
    public float SessionElapsedTime { get; private set; }
    private int _unsavedKills = 0;

    private void Awake()
    {
        // 单例模式
        if (Instance != null)
        {
            Destroy(gameObject);
        }
        else
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
    }

    private void Update()
    {
        // 战斗关卡中累计通关耗时
        if (_currentLevelIndex > 0 && Time.timeScale > 0f)
        {
            SessionElapsedTime += Time.deltaTime;
        }

        // 按下Esc键打开或关闭暂停面板
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (pausePanel != null)
            {
                Pause(!pausePanel.gameObject.activeSelf);
            }
        }
    }
    
    // 打开或关闭暂停面板
    public void Pause(bool isOpen)
    {
        // 如果是开始界面则不允许暂停
        if (_currentLevelIndex == 0)
        {
            isOpen = false;
        }
        
        Time.timeScale = isOpen ? 0 : 1;
        if (pausePanel != null)
        {
            pausePanel.SetActive(isOpen);
        }
        Cursor.lockState = isOpen ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = isOpen;
    }

    // 当前关卡初始化
    public void NowSceneInit()
    {
        // 统计当前关卡敌人数量
        _enemyCount = FindObjectsOfType<DogControl>().Length;
    }
    
    // 获取玩家位置
    public Vector3 GetPlayerPos()
    {
        if (playerControl == null) return Vector3.zero;
        return playerControl.transform.position;
    }
    
    // 进入下一关
    public void NextLevel()
    {
        Time.timeScale = 1;
        int prevLevel = _currentLevelIndex;
        _currentLevelIndex++;

        // 从开始界面进入第一关时，重置本局计分与计时
        if (prevLevel == 0)
        {
            CurrentScore = 0;
            TotalSessionKills = 0;
            SessionElapsedTime = 0f;
            _unsavedKills = 0;
        }
        else
        {
            // 过关基础奖励 + 剩余血量百分比生存奖励（0~100分），使排行榜积分更具区分度
            int survivalBonus = CalculateSurvivalBonus();
            CurrentScore += 150 + survivalBonus;
        }

        if (_currentLevelIndex >= levelNames.Length)
        {
            // 通关全部关卡：额外奖励 + 速通时间奖励（90秒内通关每秒奖励2分）并上传至 SQLite 数据库
            int speedBonus = Mathf.Max(0, Mathf.RoundToInt(90f - SessionElapsedTime)) * 2;
            CurrentScore += 200 + speedBonus;
            int maxLevel = Mathf.Max(1, levelNames.Length - 1);
            if (NetworkClient.Instance != null)
            {
                NetworkClient.Instance.UploadProgressAndScore(
                    maxLevel, CurrentScore, TotalSessionKills, _unsavedKills, SessionElapsedTime, "通关胜利", true);
                _unsavedKills = 0;
            }

            _currentLevelIndex = 0;
            OpenOverPanel(true);
        }
        else
        {
            // 阶段过关：自动同步云端解锁关卡存档与全服播报
            if (prevLevel > 0 && NetworkClient.Instance != null)
            {
                NetworkClient.Instance.UploadProgressAndScore(
                    _currentLevelIndex, CurrentScore, TotalSessionKills, _unsavedKills, SessionElapsedTime, "进入下一关", false);
                _unsavedKills = 0;
            }
            UnityEngine.SceneManagement.SceneManager.LoadScene(levelNames[_currentLevelIndex]);
        }
    }
    
    // 敌人死亡（包含击杀与掉落悬崖）
    public void EnemyDead()
    {
        TotalSessionKills++;
        _unsavedKills++;
        CurrentScore += 100;

        // 敌人数量减一 如果敌人数量为0 则打开传送门
        _enemyCount--;
        if (_enemyCount <= 0)
        {
            if (transferPos != null)
            {
                transferPos.SetActive(true);
            }
            EventCenter.Publish("ServerBanner", "本关狗头骑士已全部肃清！蓝色传送门已激活！");
        }
    }
    
    // 打开结束面板 isWin为true则显示You Win!!! 否则显示Game Over!!!
    public void OpenOverPanel(bool isWin)
    {
        if (!isWin && NetworkClient.Instance != null)
        {
            int reached = Mathf.Max(1, _currentLevelIndex);
            NetworkClient.Instance.UploadProgressAndScore(
                reached, CurrentScore, TotalSessionKills, _unsavedKills, SessionElapsedTime, "战斗失败", true);
            _unsavedKills = 0;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Time.timeScale = 0;
        if (overPanel != null)
        {
            overPanel.SetActive(true);
        }
        if (overText != null)
        {
            bool showScore = NetworkClient.Instance != null && NetworkClient.Instance.OnlineModeEnabled;
            if (isWin)
            {
                overText.text = showScore ? $"You Win!!!  Score: {CurrentScore}" : "You Win!!!";
            }
            else
            {
                overText.text = showScore ? $"Game Over!!!  Score: {CurrentScore}" : "Game Over!!!";
            }
        }
    }
    
    // 重新开始
    public void GotoStart()
    {
        Time.timeScale = 1;
        if (overPanel != null) overPanel.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(false);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        UnityEngine.SceneManagement.SceneManager.LoadScene(0);
        _currentLevelIndex = 0;
    }

    // 计算过关时的剩余血量百分比生存奖励积分（0~100分）
    private int CalculateSurvivalBonus()
    {
        if (playerControl == null || playerControl.maxHp <= 0f) return 0;
        float hpRatio = Mathf.Clamp01(playerControl.CurrentHp / playerControl.maxHp);
        return Mathf.RoundToInt(hpRatio * 100f);
    }
}
