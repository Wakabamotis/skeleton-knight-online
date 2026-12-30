using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class PlayerControl : MonoBehaviour
{
    public float speed = 10f; // 移动速度
    public float runspeed = 20f; // 跑步速度

    public float teleportTime = 0.5f; // 瞬移时间
    public float teleportSpeed = 10f; // 瞬移速度
    public float afterimageTime = 0.2f; // 残影时间
    public float attackRange = 2f; // 攻击范围
    public float attackAngle = 30f; // 攻击有效角度
    public GameObject hitEffect; // 攻击命中特效
    public float damage; // 攻击伤害
    public float maxHp; // 最大生命值
    public Slider hpSlider; // 血条
    public AudioSource hitAudio; // 攻击命中音效
    
    public SkinnedMeshRenderer[] skinList; // SkinnedMeshRenderer列表 用于残影效果
    public Material bakeMat; // 残影材质
    private Vector3 oldPos; // 上一帧位置

    private bool _isTeleporting; // 是否在瞬移
    private Animator _animator; // 动画控制器
    private float _teleportTimer; // 瞬移计时器
    private float _afterimageTimer; // 残影计时器
    private float hp; // 当前生命值

    public float CurrentHp => hp; // 供网络心跳同步实时生命值

    void Start()
    {
        GameManager.Instance.playerControl = this;
        
        hp = maxHp;
        hpSlider.maxValue = maxHp;
        hpSlider.value = hp;
        
        _animator = GetComponent<Animator>();
        GameManager.Instance.NowSceneInit();
        
        // 锁定鼠标（16周单机模式或已登录时）
        if (NetworkClient.Instance == null || !NetworkClient.Instance.OnlineModeEnabled || NetworkClient.Instance.IsLoggedIn)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    void Update()
    {
        if (Time.timeScale == 0 || hp <= 0)
        {
            return;
        }

        if (NetworkClient.Instance != null && NetworkClient.Instance.OnlineModeEnabled && !NetworkClient.Instance.IsLoggedIn)
        {
            return;
        }
        
        Move();
        Attack();
        
        // 血条始终朝向摄像机
        if (hpSlider != null && Camera.main != null)
        {
            hpSlider.transform.LookAt(Camera.main.transform);
        }

        // 如果掉落到地面以下 则死亡
        if (transform.position.y <= -10)
        {
            Damage(maxHp);
        }
    }
    
    // 移动
    public void Move()
    {
        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");
        
        Vector3 dir = new Vector3(h, 0, v);
        if (Camera.main != null)
        {
            dir = Camera.main.transform.TransformDirection(dir);
        }
        dir.y = 0;
        if (dir.sqrMagnitude > 0)
        {
            dir.Normalize();
        }
        
        // 判断是否按下了瞬移键 并且不在瞬移状态
        if (Input.GetKeyDown(KeyCode.Space) && !_isTeleporting)
        {
            _isTeleporting = true;
            _teleportTimer = teleportTime;
            _afterimageTimer = afterimageTime;
        }
        
        if (_isTeleporting)
        {
            _teleportTimer -= Time.deltaTime;
            if (_teleportTimer <= 0)
            {
                _isTeleporting = false;
            }
            
            _afterimageTimer -= Time.deltaTime;
            if (_afterimageTimer <= 0)
            {
                _afterimageTimer = afterimageTime;
                BakeFun(); // 对象池残影效果
            }

            if (dir != Vector3.zero)
            {
                transform.Translate(dir * teleportSpeed * Time.deltaTime, Space.World);
            }
            else
            {
                transform.Translate(transform.forward * teleportSpeed * Time.deltaTime, Space.World);
            }
        }
        
        // 如果播放的是攻击动画 则不允许移动
        if (_animator.GetCurrentAnimatorStateInfo(0).IsName("Attack01") || _animator.GetCurrentAnimatorStateInfo(0).IsName("Attack02"))
        {
            return;
        }
        
        if (!_isTeleporting)
        {
            float movespeed = Input.GetKey(KeyCode.LeftShift) ? runspeed : speed;
            transform.Translate(dir * movespeed * Time.deltaTime, Space.World);
        
            if (dir != Vector3.zero)
            {
                transform.rotation = Quaternion.Lerp(transform.rotation, Quaternion.LookRotation(dir), 10 * Time.deltaTime);
            }
        
            _animator.SetFloat("speed", dir.magnitude);
            _animator.SetBool("run", Input.GetKey(KeyCode.LeftShift));
        }
    }
    
    private float attackInterval = 0.4f; // 攻击间隔 
    private float _lastAttackTime = 0f; // 上次攻击时间

    // 攻击
    private void Attack()
    {
        // 当鼠标未锁定（如打开了排行榜弹窗）时不误触发挥剑
        if (Cursor.lockState != CursorLockMode.Locked) return;

        if (Input.GetMouseButtonDown(0) && Time.time - _lastAttackTime > attackInterval)
        {
            // 检测周围半径5米内是否有敌人并自动锁敌转向
            Collider[] colliders = Physics.OverlapSphere(transform.position, 5f, LayerMask.GetMask("Enemy"));
            if (colliders.Length > 0)
            {
                Collider minCollider = colliders[0];
                float minDistance = Vector3.Distance(transform.position, minCollider.transform.position);
                for (int i = 1; i < colliders.Length; i++)
                {
                    float distance = Vector3.Distance(transform.position, colliders[i].transform.position);
                    if (distance < minDistance)
                    {
                        minDistance = distance;
                        minCollider = colliders[i];
                    }
                }
                Vector3 lookTarget = minCollider.transform.position;
                lookTarget.y = transform.position.y;
                transform.LookAt(lookTarget);
            }
            
            _lastAttackTime = Time.time;
            _animator.SetTrigger("attack");
        }
    }
    
    // 残影效果：使用对象池 AfterimagePool 复用烘焙网格与材质，避免频繁 GC
    private void BakeFun()
    {
        if (Vector3.Distance(this.gameObject.transform.position, oldPos) > 0)
        {
            oldPos = this.gameObject.transform.position;
            for (int i = 0; i < skinList.Length; i++)
            {
                AfterimagePool.Spawn(skinList[i], bakeMat, this.transform.position, skinList[i].transform.rotation);
            }
        }
    }

    // 攻击检测（由 Attack01 / Attack02 动画事件触发）
    public void AttackDetection()
    {
        Collider[] colliders = Physics.OverlapSphere(transform.position, attackRange, LayerMask.GetMask("Enemy"));
        
        for (int i = 0; i < colliders.Length; i++)
        {
            Vector3 dir = colliders[i].transform.position - transform.position;
            dir.y = 0;
            float angle = Vector3.Angle(transform.forward, dir);
            if (angle < attackAngle / 2)
            {
                DogControl dogControl = colliders[i].GetComponent<DogControl>();
                if (dogControl)
                {
                    dogControl.Damage(damage);
                }
                if (hitEffect != null)
                {
                    GameObject hitPart = Instantiate(hitEffect, colliders[i].transform.position + Vector3.up, Quaternion.identity);
                    Destroy(hitPart, 1f);
                }
            }
        }
    }
    
    // 受伤
    public void Damage(float damage)
    {
        if (hp <= 0)
        {
            return;
        }
        if (hitAudio != null) hitAudio.Play();
        hp = Mathf.Max(0f, hp - damage);
        if (hpSlider != null) hpSlider.value = hp;
        if (hp <= 0)
        {
            // 修复原版 Bug：Animator 中 die 参数为 Trigger 类型，原版误用 SetBool
            _animator.SetTrigger("die");
            Invoke(nameof(Dead), 3);
        }
    }

    // 新增：接收另一客户端队友发送的远程回血支援
    public void ReceiveRemoteHeal(int healAmount, string senderName)
    {
        if (hp <= 0) return;
        hp = Mathf.Min(maxHp, hp + healAmount);
        if (hpSlider != null) hpSlider.value = hp;
        if (hitEffect != null)
        {
            GameObject fx = Instantiate(hitEffect, transform.position + Vector3.up, Quaternion.identity);
            Destroy(fx, 1f);
        }
    }
    
    // 死亡打开结束面板
    public void Dead()
    {
        GameManager.Instance.OpenOverPanel(false);
    }
}
