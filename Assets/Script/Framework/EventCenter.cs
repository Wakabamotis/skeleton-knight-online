using System;
using System.Collections.Generic;

/// <summary>
/// 全局事件中心（观察者模式 / 发布-订阅模式）
/// 用于解耦战斗逻辑、计分系统、UI 更新与网络广播模块
/// </summary>
public static class EventCenter
{
    private static readonly Dictionary<string, Action<object>> EventTable = new Dictionary<string, Action<object>>();

    public static void Subscribe(string eventName, Action<object> callback)
    {
        if (string.IsNullOrEmpty(eventName) || callback == null) return;
        if (EventTable.TryGetValue(eventName, out Action<object> existing))
        {
            EventTable[eventName] = existing + callback;
        }
        else
        {
            EventTable[eventName] = callback;
        }
    }

    public static void Unsubscribe(string eventName, Action<object> callback)
    {
        if (string.IsNullOrEmpty(eventName) || callback == null) return;
        if (EventTable.TryGetValue(eventName, out Action<object> existing))
        {
            existing -= callback;
            if (existing == null)
            {
                EventTable.Remove(eventName);
            }
            else
            {
                EventTable[eventName] = existing;
            }
        }
    }

    public static void Publish(string eventName, object payload = null)
    {
        if (EventTable.TryGetValue(eventName, out Action<object> callback))
        {
            callback?.Invoke(payload);
        }
    }
}
