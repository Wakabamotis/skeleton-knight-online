# 《骷髅小兵打狗头骑士》3D 动作闯关游戏（网络与数据库版）

2024 级数字媒体技术《游戏设计与开发》期末课程设计项目。基于 **Unity 2022.3 LTS** 与 **Python 多线程服务器 + SQLite 数据库** 开发，采用 C/S（Client/Server）网络架构，支持多客户端同时在线状态同步、跨客户端远程回血支援、云端进度存档与全服积分排行榜。

---

## 一、 核心功能模块

1. **核心动作玩法（Unity 3D 客户端）**
   - **角色操控（`PlayerControl`）**：基于 `Cinemachine` 防遮挡相机坐标系移动、`Shift` 加速奔跑、`Space` 瞬移冲刺（基于 `SkinnedMeshRenderer.BakeMesh` 与对象池 `AfterimagePool` 实现渐变残影）、5 米自动锁敌二段连击（`Attack01 -> Attack02`）及动画事件（`Animation Event`）扇形伤害检测。
   - **敌人 AI（`DogControl`）**：基于静态烘焙 `NavMesh` 与 `NavMeshAgent` 自动寻路，包含待机警戒、追击、冷却攻击、受击硬直与死亡状态机。
   - **关卡与机关（`GameManager` / `Portals` / `Bounce`）**：共包含开始大厅（`StartGamescene`）、第一关（`Gamescene1`）、第二关（`Gamescene2`）三个场景，支持清怪激活传送门与触发器脉冲弹跳台。
2. **C/S 网络通信模块（1 服务器 + 多客户端）**
   - 服务端基于 Python `ThreadingHTTPServer` 实现多线程并发处理，客户端通过 `NetworkClient`（`UnityWebRequest` + JSON）异步通信。
   - 支持双客户端实时在线状态面板（同步展示队友所在关卡、实时血条与积分）、**按 `H` 键跨客户端远程回血支援（+30 HP）** 以及 **按 `G` 键全服战况广播**。
3. **SQLite 数据存储模块**
   - 服务端内置关系型数据库 `Server/skeleton_game.db`，包含：
     - `users`：账号信息、SHA-256 加盐密码哈希、历史最高分与最高解锁关卡；
     - `game_records`：每局通关/结算得分、击杀数与耗时记录；
     - `interaction_logs`：多客户端联机支援与广播日志。
   - 提供浏览器实时可视化数据库监控后台：`http://127.0.0.1:8080/admin`。
4. **框架与设计模式**
   - 单例模式（`GameManager`、`NetworkClient`）、观察者模式（`EventCenter` 全局事件总线）、对象池模式（`AfterimagePool` 残影复用）、有限状态机（FSM）。

---

## 二、 快速运行与双客户端联机演示指南

1. **启动服务端与数据库**：
   双击运行 `Server/启动服务器.bat`（或执行 `python Server/game_server.py`），可在浏览器访问 `http://127.0.0.1:8080/admin` 查看数据库监控面板。
2. **启动双客户端**：
   - 在 Unity Editor 顶部菜单点击 **`期末答辩工具 -> 3. 一键打包 Windows 客户端 (.exe)`** 导出独立可执行程序；
   - 双击两次导出的 `SkeletonKnight_Online.exe` 并排开启两个客户端窗口，分别登录测试账号 `player1` 与 `player2`（默认密码 `123456`，亦支持现场注册新账号）。
3. **操作按键说明**：
   - `W / A / S / D`：移动  |  `Left Shift`：奔跑  |  `鼠标左键`：锁敌连击  |  `Space`：残影瞬移
   - `H`：向在线队友发送远程回血支援（+30 HP）  |  `G`：发送全服战况广播
   - `Tab`：打开/关闭 SQLite 全服排行榜  |  `Esc`：暂停菜单

---

## 三、 工程目录结构

```text
├── Assets/
│   ├── GameRes/            # 3D角色与地形模型、骨骼动画、材质贴图、特效与音效
│   ├── Scenes/             # StartGamescene / Gamescene1 / Gamescene2
│   ├── Script/
│   │   ├── DogDog/         # 敌人 NavMesh 寻路与状态机 (DogControl.cs)
│   │   ├── Editor/         # 编辑器一键启动与打包菜单 (DefenseHelperMenu.cs)
│   │   ├── Framework/      # 事件中心与残影对象池 (EventCenter.cs, AfterimagePool.cs)
│   │   ├── Game/           # 全局管理、传送门与弹跳机关 (GameManager.cs 等)
│   │   ├── Network/        # 网络通信客户端与联机 HUD (NetworkClient.cs, OnlineHUD.cs)
│   │   └── Player/         # 玩家移动连击与残影控制 (PlayerControl.cs 等)
│   └── Skybox/             # 天空盒资源
├── Server/
│   ├── game_server.py      # Python 多线程游戏服务器 + SQLite 数据库管理与 Web 监控台
│   └── 启动服务器.bat       # Windows 一键启动脚本
├── Packages/               # Unity 依赖包清单 (Cinemachine, AI Navigation, TMP 等)
└── ProjectSettings/        # Unity 工程配置
```
