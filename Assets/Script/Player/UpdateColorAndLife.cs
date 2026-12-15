using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class UpdateColorAndLife : MonoBehaviour
{
    public float delTime = 0.8f; // 消失时间
    public float delSpeed = 1; // 消失速度
    public Material mat; // 材质
    public bool usePool = false; // 是否启用对象池回收
    private Color matColor = Color.white; // 材质颜色

    public void ResetLife(float lifeTime, float speed)
    {
        delTime = lifeTime;
        delSpeed = speed;
        matColor = Color.white;
        matColor.a = delTime / 4f;
        if (mat)
        {
            mat.SetColor("_Color", matColor);
        }
    }
    
    // Update is called once per frame
    void Update()
    {
        // 计算透明度
        delTime -= Time.deltaTime * delSpeed;
        matColor.a = Mathf.Max(0f, delTime / 4f);
        if (mat)
        {
            mat.SetColor("_Color", matColor); // 设置材质颜色
        }
        
        if (delTime <= 0)
        {
            if (usePool)
            {
                AfterimagePool.Recycle(this); // 回收到对象池复用
            }
            else
            {
                GameObject.Destroy(this.gameObject); // 兼容旧销毁模式
            }
        }
    }
}
