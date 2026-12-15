using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Portals : MonoBehaviour
{
    // Start is called before the first frame update
    void Start()
    {
        // 传送门初始化时隐藏自己
        GameManager.Instance.transferPos = gameObject;
        gameObject.SetActive(false);
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    // 玩家进入传送门时切换到下一关
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            GameManager.Instance.NextLevel();
        }
    }
}
