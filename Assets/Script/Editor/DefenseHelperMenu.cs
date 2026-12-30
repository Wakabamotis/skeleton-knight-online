#if UNITY_EDITOR
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 期末答辩辅助菜单：支持一键切换【16周纯净单机模式】与【17周网络+数据库模式】，以及一键启动服务端和打包 .exe
/// </summary>
public static class DefenseHelperMenu
{
    private static void WriteModeConfig(bool enableOnline)
    {
        string dir = Application.streamingAssetsPath;
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
        string cfgPath = Path.Combine(dir, "mode_config.json");
        string json = "{\n    \"enableOnline\": " + (enableOnline ? "true" : "false") + "\n}\n";
        File.WriteAllText(cfgPath, json, Encoding.UTF8);
        AssetDatabase.Refresh();
    }

    [MenuItem("期末答辩工具/模式切换：设为【16周 纯净单机模式】(隐藏登录框与联网面板)", false, 0)]
    public static void SwitchToWeek16Offline()
    {
        WriteModeConfig(false);
        if (Application.isPlaying && NetworkClient.Instance != null)
        {
            NetworkClient.Instance.SetOnlineMode(false);
        }
        EditorUtility.DisplayDialog(
            "已切换为【16周 纯净单机模式】",
            "当前已完全隐藏登录框、排行榜和联机状态栏，界面与《任务书(5.0)》100% 一致！\n\n提示：游戏运行时也可随时按 F10 键临时切换开关。",
            "好的");
    }

    [MenuItem("期末答辩工具/模式切换：设为【17周 网络+数据库模式】(开启登录与双端联机)", false, 1)]
    public static void SwitchToWeek17Online()
    {
        WriteModeConfig(true);
        if (Application.isPlaying && NetworkClient.Instance != null)
        {
            NetworkClient.Instance.SetOnlineMode(true);
        }
        EditorUtility.DisplayDialog(
            "已切换为【17周 网络+数据库模式】",
            "当前已开启账号注册登录、双客户端血量同步、按 H 远程支援与 SQLite 全服排行榜！\n\n请记得先启动 Python 服务器再登录测试。",
            "好的");
    }

    [MenuItem("期末答辩工具/1. 启动 Python 游戏服务器与数据库", false, 20)]
    public static void StartPythonServer()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string batPath = Path.Combine(projectRoot, "Server", "启动服务器.bat");
        if (!File.Exists(batPath))
        {
            EditorUtility.DisplayDialog("提示", "未找到服务器启动脚本：\n" + batPath, "确定");
            return;
        }
        ProcessStartInfo psi = new ProcessStartInfo
        {
            FileName = batPath,
            WorkingDirectory = Path.Combine(projectRoot, "Server"),
            UseShellExecute = true
        };
        Process.Start(psi);
    }

    [MenuItem("期末答辩工具/2. 打开 SQLite 数据库可视化网页后台", false, 21)]
    public static void OpenAdminWebPage()
    {
        Application.OpenURL("http://127.0.0.1:18088/admin");
    }

    [MenuItem("期末答辩工具/3. 一键打包 Windows 客户端 (.exe)", false, 40)]
    public static void BuildWindowsClient()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string buildDir = Path.Combine(projectRoot, "BuildClient");
        if (!Directory.Exists(buildDir))
        {
            Directory.CreateDirectory(buildDir);
        }
        string exePath = Path.Combine(buildDir, "SkeletonKnight_Online.exe");

        string[] scenes = new string[]
        {
            "Assets/Scenes/StartGamescene.unity",
            "Assets/Scenes/Gamescene1.unity",
            "Assets/Scenes/Gamescene2.unity"
        };

        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
        PlayerSettings.runInBackground = true;

        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = exePath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        if (report.summary.result == BuildResult.Succeeded)
        {
            EditorUtility.RevealInFinder(exePath);
            EditorUtility.DisplayDialog(
                "打包成功！",
                "客户端已成功导出至：\n" + exePath + "\n\n提示：\n- 默认按当前所选模式（16周单机 或 17周联网）启动；\n- 即使不重打包，在运行窗口中按键盘 F10 键也能随时一键开启/隐藏网络登录与联机模块！",
                "太棒了");
        }
        else
        {
            EditorUtility.DisplayDialog("打包失败", "请查看 Console 控制台错误信息：" + report.summary.result, "确定");
        }
    }
}
#endif
