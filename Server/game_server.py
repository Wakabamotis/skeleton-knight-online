#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
《骷髅小兵打狗头骑士》网络版服务端 + SQLite 数据库系统
支持：1 个服务器同时连接多个 Unity 客户端（账号注册登录、云端存档、全服排行榜、双端实时在线状态同步与远程支援互动）
依赖：Python 3 标准库（零第三方依赖，开箱即用），内置浏览器可视化数据库监控面板 http://127.0.0.1:8080/
"""

import csv
import hashlib
import html
import io
import json
import os
import sqlite3
import threading
import time
from datetime import datetime
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

HOST = "0.0.0.0"
PORT = 18088
BASE_DIR = os.path.dirname(os.path.abspath(__file__))
DB_PATH = os.path.join(BASE_DIR, "skeleton_game.db")

db_lock = threading.Lock()
state_lock = threading.Lock()

# 内存实时状态：支持双客户端/多客户端高频同步
# online_clients[username] = { "username", "scene", "hp", "max_hp", "score", "kills", "last_seen" }
online_clients = {}
# 全局事件广播队列：events = [ { "id", "time", "sender", "target", "type", "message", "value" } ]
event_counter = 0
recent_events = []


def now_str():
    return datetime.now().strftime("%Y-%m-%d %H:%M:%S")


def hash_password(password: str) -> str:
    return hashlib.sha256(("skeleton_salt_" + password).encode("utf-8")).hexdigest()


def get_conn():
    conn = sqlite3.connect(DB_PATH, check_same_thread=False)
    conn.row_factory = sqlite3.Row
    return conn


def init_db():
    with db_lock:
        conn = get_conn()
        cur = conn.cursor()
        # 1. 用户账号与云端存档表
        cur.execute("""
            CREATE TABLE IF NOT EXISTS users (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                username TEXT UNIQUE NOT NULL,
                password_hash TEXT NOT NULL,
                best_score INTEGER DEFAULT 0,
                max_level INTEGER DEFAULT 1,
                total_kills INTEGER DEFAULT 0,
                play_count INTEGER DEFAULT 0,
                created_at TEXT NOT NULL,
                last_login TEXT NOT NULL
            )
        """)
        # 2. 历史对局战绩表
        cur.execute("""
            CREATE TABLE IF NOT EXISTS game_records (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                username TEXT NOT NULL,
                level_reached INTEGER NOT NULL,
                score INTEGER NOT NULL,
                kills INTEGER NOT NULL,
                clear_time REAL NOT NULL,
                result TEXT NOT NULL,
                created_at TEXT NOT NULL
            )
        """)
        # 3. 双客户端联机互动日志表
        cur.execute("""
            CREATE TABLE IF NOT EXISTS interaction_logs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                sender TEXT NOT NULL,
                target TEXT NOT NULL,
                action_type TEXT NOT NULL,
                message TEXT NOT NULL,
                value INTEGER DEFAULT 0,
                created_at TEXT NOT NULL
            )
        """)
        # 4. 建立排行榜与历史战绩查询索引，提升多客户端并发读取性能
        cur.execute("""
            CREATE INDEX IF NOT EXISTS idx_users_leaderboard
            ON users (best_score DESC, total_kills DESC)
        """)
        cur.execute("""
            CREATE INDEX IF NOT EXISTS idx_records_username
            ON game_records (username, created_at DESC)
        """)
        cur.execute("""
            CREATE INDEX IF NOT EXISTS idx_logs_created_at
            ON interaction_logs (created_at DESC)
        """)
        conn.commit()
        conn.close()


def push_event(sender: str, target: str, ev_type: str, message: str, value: int = 0, log_to_db: bool = False):
    global event_counter
    with state_lock:
        event_counter += 1
        ev = {
            "id": event_counter,
            "time": datetime.now().strftime("%H:%M:%S"),
            "sender": sender,
            "target": target,  # "*" 表示全服广播，或者指定某个客户端用户名
            "type": ev_type,   # "broadcast" | "heal" | "cheer"
            "message": message,
            "value": value
        }
        recent_events.append(ev)
        if len(recent_events) > 100:
            del recent_events[:-100]

    if log_to_db:
        with db_lock:
            conn = get_conn()
            conn.execute(
                "INSERT INTO interaction_logs (sender, target, action_type, message, value, created_at) VALUES (?, ?, ?, ?, ?, ?)",
                (sender, target, ev_type, message, value, now_str())
            )
            conn.commit()
            conn.close()
    return ev


def get_active_peers():
    now_ts = time.time()
    peers = []
    with state_lock:
        expired = [u for u, info in online_clients.items() if now_ts - info["last_seen"] > 15.0]
        for u in expired:
            del online_clients[u]
        for _, info in online_clients.items():
            peers.append({
                "username": info["username"],
                "scene": info["scene"],
                "raw_scene": info.get("raw_scene", ""),
                "hp": info["hp"],
                "max_hp": info["max_hp"],
                "score": info["score"],
                "kills": info["kills"],
                "px": info.get("px", 0.0),
                "py": info.get("py", 0.0),
                "pz": info.get("pz", 0.0),
                "ry": info.get("ry", 0.0),
                "anim": info.get("anim", 0)
            })
    return peers


class GameRequestHandler(BaseHTTPRequestHandler):
    def log_message(self, fmt, *args):
        # 简化心跳日志刷屏，重要接口打印清晰日志
        if "/api/heartbeat" not in self.path:
            print(f"[{now_str()}] {self.address_string()} - {fmt % args}")

    def _send_json(self, data: dict, status: int = 200):
        body = json.dumps(data, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Access-Control-Allow-Origin", "*")
        self.end_headers()
        self.wfile.write(body)

    def _send_html(self, html_str: str):
        body = html_str.encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def _read_json(self) -> dict:
        length = int(self.headers.get("Content-Length", "0"))
        if length <= 0:
            return {}
        raw = self.rfile.read(length).decode("utf-8")
        return json.loads(raw) if raw else {}

    def do_GET(self):
        parsed = urlparse(self.path)
        path = parsed.path

        if path in ("/", "/admin"):
            self._handle_admin_page()
        elif path == "/api/ping":
            with state_lock:
                latest_id = event_counter
            self._send_json({"ok": True, "message": "服务器运行正常", "latest_event_id": latest_id})
        elif path == "/api/leaderboard":
            self._handle_leaderboard()
        elif path == "/api/export_csv":
            self._handle_export_csv()
        else:
            self._send_json({"ok": False, "message": "未知接口"}, 404)

    def do_POST(self):
        parsed = urlparse(self.path)
        path = parsed.path
        try:
            payload = self._read_json()
        except Exception as e:
            self._send_json({"ok": False, "message": f"JSON 解析错误: {e}"}, 400)
            return

        if path == "/api/register":
            self._handle_register(payload)
        elif path == "/api/login":
            self._handle_login(payload)
        elif path == "/api/heartbeat":
            self._handle_heartbeat(payload)
        elif path == "/api/save_record":
            self._handle_save_record(payload)
        elif path == "/api/interact":
            self._handle_interact(payload)
        else:
            self._send_json({"ok": False, "message": "未知接口"}, 404)

    def _handle_register(self, data: dict):
        username = str(data.get("username", "")).strip()
        password = str(data.get("password", "")).strip()
        if len(username) < 2 or len(password) < 3:
            self._send_json({"ok": False, "message": "用户名至少2位，密码至少3位"})
            return

        pw_hash = hash_password(password)
        t = now_str()
        with db_lock:
            conn = get_conn()
            cur = conn.cursor()
            cur.execute("SELECT id FROM users WHERE username = ?", (username,))
            if cur.fetchone():
                conn.close()
                self._send_json({"ok": False, "message": "该用户名已存在，请直接登录"})
                return
            cur.execute(
                "INSERT INTO users (username, password_hash, best_score, max_level, total_kills, play_count, created_at, last_login) VALUES (?, ?, 0, 1, 0, 0, ?, ?)",
                (username, pw_hash, t, t)
            )
            conn.commit()
            conn.close()

        push_event(username, "*", "broadcast", f"新玩家【{username}】完成注册并加入服务器！")
        with state_lock:
            latest_id = event_counter
        self._send_json({
            "ok": True,
            "message": "注册并登录成功！",
            "username": username,
            "best_score": 0,
            "max_level": 1,
            "total_kills": 0,
            "latest_event_id": latest_id
        })

    def _handle_login(self, data: dict):
        username = str(data.get("username", "")).strip()
        password = str(data.get("password", "")).strip()
        if not username or not password:
            self._send_json({"ok": False, "message": "请输入用户名和密码"})
            return

        pw_hash = hash_password(password)
        with db_lock:
            conn = get_conn()
            cur = conn.cursor()
            cur.execute("SELECT * FROM users WHERE username = ?", (username,))
            row = cur.fetchone()
            if not row or row["password_hash"] != pw_hash:
                conn.close()
                self._send_json({"ok": False, "message": "用户名不存在或密码错误"})
                return
            cur.execute("UPDATE users SET last_login = ? WHERE id = ?", (now_str(), row["id"]))
            conn.commit()
            user_info = dict(row)
            conn.close()

        push_event(username, "*", "broadcast", f"玩家【{username}】已上线！(历史最高分: {user_info['best_score']})")
        with state_lock:
            latest_id = event_counter
        self._send_json({
            "ok": True,
            "message": "登录成功！已同步云端存档",
            "username": username,
            "best_score": user_info["best_score"],
            "max_level": user_info["max_level"],
            "total_kills": user_info["total_kills"],
            "latest_event_id": latest_id
        })

    def _handle_heartbeat(self, data: dict):
        username = str(data.get("username", "")).strip()
        if not username:
            self._send_json({"ok": False, "message": "未登录"})
            return

        last_event_id = int(data.get("last_event_id", 0))
        with state_lock:
            online_clients[username] = {
                "username": username,
                "scene": str(data.get("scene", "开始界面")),
                "raw_scene": str(data.get("raw_scene", "")),
                "hp": int(float(data.get("hp", 200))),
                "max_hp": int(float(data.get("max_hp", 200))),
                "score": int(data.get("score", 0)),
                "kills": int(data.get("kills", 0)),
                "px": round(float(data.get("px", 0.0)), 3),
                "py": round(float(data.get("py", 0.0)), 3),
                "pz": round(float(data.get("pz", 0.0)), 3),
                "ry": round(float(data.get("ry", 0.0)), 2),
                "anim": int(data.get("anim", 0)),
                "last_seen": time.time()
            }
            new_events = [
                ev for ev in recent_events
                if ev["id"] > last_event_id and (ev["target"] == "*" or ev["target"] == username or ev["sender"] == username)
            ]
            latest_id = event_counter

        peers = get_active_peers()
        self._send_json({
            "ok": True,
            "latest_event_id": latest_id,
            "peers": peers,
            "events": new_events
        })

    def _handle_save_record(self, data: dict):
        username = str(data.get("username", "")).strip()
        if not username:
            self._send_json({"ok": False, "message": "未登录"})
            return

        level_reached = int(data.get("level_reached", 1))
        score = int(data.get("score", 0))
        kills = int(data.get("kills", 0))
        clear_time = round(float(data.get("clear_time", 0.0)), 1)
        result = str(data.get("result", "通关"))  # "阶段存档" / "通关胜利" / "战斗失败"
        save_history = bool(data.get("save_history", True))

        with db_lock:
            conn = get_conn()
            cur = conn.cursor()
            if save_history:
                cur.execute(
                    "INSERT INTO game_records (username, level_reached, score, kills, clear_time, result, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
                    (username, level_reached, score, kills, clear_time, result, now_str())
                )
            cur.execute("SELECT best_score, max_level, total_kills, play_count FROM users WHERE username = ?", (username,))
            row = cur.fetchone()
            best_score = score
            max_level = level_reached
            if row:
                best_score = max(int(row["best_score"]), score)
                max_level = max(int(row["max_level"]), level_reached)
                add_play = 1 if save_history else 0
                cur.execute(
                    "UPDATE users SET best_score = ?, max_level = ?, total_kills = total_kills + ?, play_count = play_count + ? WHERE username = ?",
                    (best_score, max_level, max(0, int(data.get("delta_kills", 0))), add_play, username)
                )
            conn.commit()
            conn.close()

        if result == "通关胜利":
            push_event(username, "*", "broadcast", f"捷报！玩家【{username}】成功通关！得分 {score} 分，用时 {clear_time}s！", score, True)
        elif result == "进入下一关":
            push_event(username, "*", "broadcast", f"玩家【{username}】肃清敌人，进入第 {level_reached} 关！(当前 {score} 分)")

        self._send_json({
            "ok": True,
            "message": "云端数据已保存",
            "best_score": best_score,
            "max_level": max_level
        })

    def _handle_interact(self, data: dict):
        sender = str(data.get("sender", "")).strip()
        action_type = str(data.get("type", "cheer")).strip()
        if not sender:
            self._send_json({"ok": False, "message": "未登录"})
            return

        peers = [p["username"] for p in get_active_peers() if p["username"] != sender]
        target = str(data.get("target", "")).strip()
        if not target:
            target = peers[0] if peers else "*"

        if action_type == "heal":
            if not peers and target == "*":
                self._send_json({"ok": False, "message": "当前暂无其他在线客户端可支援（请开启第2个客户端）"})
                return
            heal_val = int(data.get("value", 30))
            msg = f"联机支援！【{sender}】向【{target}】施放了圣光祝福，恢复 +{heal_val} HP！"
            push_event(sender, target, "heal", msg, heal_val, log_to_db=True)
            self._send_json({"ok": True, "message": f"已向队友 {target} 发送 +{heal_val} HP 支援！"})
        else:
            custom_msg = str(data.get("message", "骷髅小兵冲锋！一起击败狗头骑士！"))
            msg = f"【{sender}】：{custom_msg}"
            push_event(sender, "*", "broadcast", msg, 0, log_to_db=True)
            self._send_json({"ok": True, "message": "全服消息已广播"})

    def _handle_leaderboard(self):
        with db_lock:
            conn = get_conn()
            cur = conn.cursor()
            cur.execute("""
                SELECT username, best_score, max_level, total_kills, play_count, last_login
                FROM users
                ORDER BY best_score DESC, total_kills DESC
                LIMIT 10
            """)
            leaders = [dict(r) for r in cur.fetchall()]
            conn.close()
        self._send_json({"ok": True, "leaders": leaders})

    def _handle_export_csv(self):
        with db_lock:
            conn = get_conn()
            rows = conn.execute("""
                SELECT id, username, level_reached, score, kills, clear_time, result, created_at
                FROM game_records
                ORDER BY id DESC
            """).fetchall()
            conn.close()

        buf = io.StringIO()
        writer = csv.writer(buf)
        writer.writerow(["记录ID", "玩家账号", "到达关卡", "对局积分", "击杀数", "耗时(秒)", "结算状态", "记录时间"])
        for r in rows:
            writer.writerow([
                r["id"], r["username"], f"第{r['level_reached']}关",
                r["score"], r["kills"], r["clear_time"], r["result"], r["created_at"]
            ])

        body = buf.getvalue().encode("utf-8-sig")
        self.send_response(200)
        self.send_header("Content-Type", "text/csv; charset=utf-8")
        self.send_header("Content-Disposition", 'attachment; filename="skeleton_game_records.csv"')
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def _handle_admin_page(self):
        peers = get_active_peers()
        with db_lock:
            conn = get_conn()
            users = [dict(r) for r in conn.execute("SELECT id, username, best_score, max_level, total_kills, play_count, last_login FROM users ORDER BY best_score DESC").fetchall()]
            records = [dict(r) for r in conn.execute("SELECT * FROM game_records ORDER BY id DESC LIMIT 15").fetchall()]
            logs = [dict(r) for r in conn.execute("SELECT * FROM interaction_logs ORDER BY id DESC LIMIT 15").fetchall()]
            conn.close()

        peer_rows = "".join(
            f"<tr><td><span class='badge on'>在线</span> {html.escape(p['username'])}</td><td>{html.escape(p['scene'])}</td><td>{p['hp']} / {p['max_hp']}</td><td>{p['score']}</td><td>{p['kills']}</td></tr>"
            for p in peers
        ) or "<tr><td colspan='5' style='text-align:center;color:#94a3b8;'>暂无在线客户端（请在 Unity 或打包程序中登录）</td></tr>"

        user_rows = "".join(
            f"<tr><td>{u['id']}</td><td><b>{html.escape(u['username'])}</b></td><td>{u['best_score']}</td><td>第 {u['max_level']} 关</td><td>{u['total_kills']}</td><td>{u['play_count']}</td><td>{u['last_login']}</td></tr>"
            for u in users
        ) or "<tr><td colspan='7' style='text-align:center;color:#94a3b8;'>暂无注册用户</td></tr>"

        rec_rows = "".join(
            f"<tr><td>{r['id']}</td><td>{html.escape(r['username'])}</td><td>第 {r['level_reached']} 关</td><td>{r['score']}</td><td>{r['kills']}</td><td>{r['clear_time']}s</td><td>{html.escape(r['result'])}</td><td>{r['created_at']}</td></tr>"
            for r in records
        ) or "<tr><td colspan='8' style='text-align:center;color:#94a3b8;'>暂无对局记录</td></tr>"

        log_rows = "".join(
            f"<tr><td>{l['id']}</td><td>{html.escape(l['sender'])}</td><td>{html.escape(l['target'])}</td><td>{html.escape(l['action_type'])}</td><td>{html.escape(l['message'])}</td><td>{l['created_at']}</td></tr>"
            for l in logs
        ) or "<tr><td colspan='6' style='text-align:center;color:#94a3b8;'>暂无联机互动记录</td></tr>"

        page = f"""<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<meta http-equiv="refresh" content="3">
<title>《骷髅小兵打狗头骑士》服务器与数据库实时监控后台</title>
<style>
  body {{ font-family: "Microsoft YaHei", sans-serif; background: #0f172a; color: #e2e8f0; margin: 0; padding: 24px; }}
  h1 {{ margin: 0 0 8px 0; color: #38bdf8; font-size: 24px; }}
  .sub {{ color: #94a3b8; margin-bottom: 20px; font-size: 14px; }}
  .card {{ background: #1e293b; border: 1px solid #334155; border-radius: 10px; padding: 16px; margin-bottom: 20px; }}
  h2 {{ margin: 0 0 12px 0; font-size: 17px; color: #f8fafc; border-left: 4px solid #38bdf8; padding-left: 10px; }}
  table {{ width: 100%; border-collapse: collapse; font-size: 14px; }}
  th, td {{ padding: 8px 10px; border-bottom: 1px solid #334155; text-align: left; }}
  th {{ color: #94a3b8; background: #0f172a; }}
  .badge {{ padding: 2px 8px; border-radius: 99px; font-size: 12px; }}
  .on {{ background: #166534; color: #86efac; }}
  .topbar {{ display: flex; justify-content: space-between; align-items: center; margin-bottom: 16px; }}
  .btn-export {{ background: #0284c7; color: #fff; text-decoration: none; padding: 8px 14px; border-radius: 6px; font-size: 13px; font-weight: bold; }}
  .btn-export:hover {{ background: #0369a1; }}
</style>
</head>
<body>
  <div class="topbar">
    <div>
      <h1>《骷髅小兵打狗头骑士》游戏服务器 &amp; SQLite 数据库监控台</h1>
      <div class="sub" style="margin-bottom:0;">数据库路径：{html.escape(DB_PATH)} | 每 3 秒自动刷新 | 当前在线客户端数：<b>{len(peers)}</b></div>
    </div>
    <a class="btn-export" href="/api/export_csv">导出战绩报表 (.csv)</a>
  </div>

  <div class="card">
    <h2>1. 实时在线客户端列表（多客户端同步会话）</h2>
    <table><tr><th>玩家账号</th><th>当前所在场景</th><th>实时生命值 (HP)</th><th>当前局积分</th><th>本局击杀</th></tr>{peer_rows}</table>
  </div>

  <div class="card">
    <h2>2. SQLite 数据表：users（账号与云端最高进度存档表）</h2>
    <table><tr><th>ID</th><th>用户名</th><th>历史最高分</th><th>解锁最高关卡</th><th>累计总击杀</th><th>游玩局数</th><th>最后登录时间</th></tr>{user_rows}</table>
  </div>

  <div class="card">
    <h2>3. SQLite 数据表：game_records（历史战绩记录表）</h2>
    <table><tr><th>ID</th><th>用户名</th><th>到达关卡</th><th>得分</th><th>击杀数</th><th>耗时</th><th>结果</th><th>记录时间</th></tr>{rec_rows}</table>
  </div>

  <div class="card">
    <h2>4. SQLite 数据表：interaction_logs（双客户端远程支援与广播表）</h2>
    <table><tr><th>ID</th><th>发送客户端</th><th>接收目标</th><th>互动类型</th><th>消息详情</th><th>时间</th></tr>{log_rows}</table>
  </div>
</body>
</html>"""
        self._send_html(page)


if __name__ == "__main__":
    init_db()
    server = ThreadingHTTPServer((HOST, PORT), GameRequestHandler)
    print("=" * 64)
    print("  《骷髅小兵打狗头骑士》网络版服务器 + SQLite 数据库已启动！")
    print(f"  客户端连接地址: http://127.0.0.1:{PORT}")
    print(f"  可视化数据库后台(浏览器打开): http://127.0.0.1:{PORT}/admin")
    print(f"  SQLite 数据库文件: {DB_PATH}")
    print("=" * 64)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("\n服务器已关闭。")
        server.server_close()
