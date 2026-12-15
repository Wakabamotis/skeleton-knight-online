#if UNITY_EDITOR
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 期末答辩辅助菜单：无需熟悉 Unity 复杂操作，顶部菜单一键启动服务器、查看数据库、打包双开客户端 .exe
/// </summary>
public static class DefenseHelperMenu
{
    [MenuItem("期末答辩工具/1. 启动 Python 游戏服务器与数据库", false, 1)]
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

    [MenuItem("期末答辩工具/2. 打开 SQLite 数据库可视化网页后台", false, 2)]
    public static void OpenAdminWebPage()
    {
        Application.OpenURL("http://127.0.0.1:8080/admin");
    }

    [MenuItem("期末答辩工具/3. 一键打包 Windows 客户端 (.exe 用于双开演示)", false, 20)]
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
                "客户端已成功导出至：\n" + exePath + "\n\n【双开演示方法】：\n1. 先启动服务器\n2. 双击两次该 .exe 打开两个游戏窗口，分别登录 player1 和 player2 即可同屏演示！",
                "太棒了");
        }
        else
        {
            EditorUtility.DisplayDialog("打包失败", "请查看 Console 控制台错误信息：" + report.summary.result, "确定");
        }
    }
}
#endif
