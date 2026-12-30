#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
《骷髅小兵打狗头骑士》课程设计 - 服务端与 SQLite 数据库自动化联调测试脚本
测试覆盖：账号注册/登录、双客户端心跳状态同步、跨客户端远程回血支援、战绩落库、排行榜与 CSV 报表导出
"""

import json
import threading
import time
import urllib.request
import game_server


def post_json(port: int, path: str, payload: dict) -> dict:
    url = f"http://127.0.0.1:{port}{path}"
    body = json.dumps(payload).encode("utf-8")
    req = urllib.request.Request(url, data=body, headers={"Content-Type": "application/json"}, method="POST")
    with urllib.request.urlopen(req, timeout=5) as resp:
        return json.loads(resp.read().decode("utf-8"))


def get_text(port: int, path: str) -> str:
    url = f"http://127.0.0.1:{port}{path}"
    with urllib.request.urlopen(url, timeout=5) as resp:
        return resp.read().decode("utf-8-sig")


def run_all_tests():
    test_port = 18080
    game_server.init_db()
    httpd = game_server.ThreadingHTTPServer(("127.0.0.1", test_port), game_server.GameRequestHandler)
    server_thread = threading.Thread(target=httpd.serve_forever, daemon=True)
    server_thread.start()
    time.sleep(0.2)

    try:
        # 1. 验证双客户端账号鉴权
        for user in ("player1", "player2"):
            res = post_json(test_port, "/api/login", {"username": user, "password": "123456"})
            if not res.get("ok"):
                res = post_json(test_port, "/api/register", {"username": user, "password": "123456"})
            assert res.get("ok"), f"{user} 登录/注册失败: {res}"

        # 2. 验证双客户端同时在线心跳同步
        hb1 = post_json(test_port, "/api/heartbeat", {
            "username": "player1", "scene": "第一关·浮空林地",
            "hp": 190, "max_hp": 200, "score": 200, "kills": 2, "last_event_id": 0
        })
        hb2 = post_json(test_port, "/api/heartbeat", {
            "username": "player2", "scene": "第二关·弹跳群岛",
            "hp": 110, "max_hp": 200, "score": 350, "kills": 3, "last_event_id": 0
        })
        assert hb1["ok"] and hb2["ok"] and len(hb2["peers"]) >= 2

        # 3. 验证跨客户端远程回血支援 (+30 HP) 与 SOS 求救事件队列
        support = post_json(test_port, "/api/interact", {
            "sender": "player1", "target": "player2", "type": "heal", "value": 30, "message": ""
        })
        assert support["ok"], support

        hb2_poll = post_json(test_port, "/api/heartbeat", {
            "username": "player2", "scene": "第二关·弹跳群岛",
            "hp": 140, "max_hp": 200, "score": 350, "kills": 3, "last_event_id": hb2["latest_event_id"]
        })
        assert any(e["type"] == "heal" and e["value"] == 30 for e in hb2_poll["events"])

        # 4. 验证战绩存档写入 SQLite、排行榜查询与 CSV 报表导出
        save_res = post_json(test_port, "/api/save_record", {
            "username": "player1", "level_reached": 2, "score": 680,
            "kills": 5, "delta_kills": 1, "clear_time": 38.4, "result": "通关胜利", "save_history": True
        })
        assert save_res["ok"] and save_res["best_score"] >= 680

        lb = json.loads(get_text(test_port, "/api/leaderboard"))
        assert lb["ok"] and len(lb["leaders"]) >= 2

        csv_text = get_text(test_port, "/api/export_csv")
        assert "记录ID,玩家账号,到达关卡" in csv_text

        print("[PASS] 全部 4 组服务端并发与 SQLite 数据库接口回归测试通过！")
    finally:
        httpd.shutdown()
        httpd.server_close()


if __name__ == "__main__":
    run_all_tests()
