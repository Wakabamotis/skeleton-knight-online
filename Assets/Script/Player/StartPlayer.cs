using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class StartPlayer : MonoBehaviour
{
    public float speed = 3; // 移动速度
    public Vector2 bound; // 移动范围
    public float waitTime = 3; // 等待时间
    private Animator _animator; // 动画控制器

    private void Start()
    {
        _animator = GetComponent<Animator>();
    }

    private void Update()
    {
        // 等待一段时间后才能移动 用于展示动画
        if (waitTime > 0)
        {
            waitTime -= Time.deltaTime;
            return;
        }

        // 仅在开启17周网络模式且尚未登录时锁定移动输入；16周单机模式下直接畅行无阻
        if (NetworkClient.Instance != null && NetworkClient.Instance.OnlineModeEnabled && !NetworkClient.Instance.IsLoggedIn)
        {
            _animator.SetFloat("speed", 0f);
            return;
        }
        
        // 获取水平输入
        float h = Input.GetAxis("Horizontal");
        
        // 移动
        transform.Translate(new Vector3(h, 0, 0) * (speed * Time.deltaTime), Space.World);
        
        _animator.SetFloat("speed", Mathf.Abs(h));
        // 朝向移动方向
        if (h != 0)
        {
            transform.rotation = Quaternion.LookRotation(new Vector3(h, 0, 0));
        }

        // 边界检测 如果到达左边界则退出游戏（兼容编辑器停止播放与打包程序退出）
        if (transform.position.x <= bound.x)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        else if (transform.position.x >= bound.y) // 如果到达右边界则进入下一关
        {
            GameManager.Instance.NextLevel();
        }
    }
}
