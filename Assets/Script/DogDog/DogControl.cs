using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

public class DogControl : MonoBehaviour
{
    public float attackRange = 2f; // 攻击范围
    public float activeRange = 10f; // 激活范围
    public float attackInterval = 1f; // 攻击间隔时间

    public float MaxHP; // 最大生命值
    public Slider hpSlider; // 血条
    public float attackDamage = 10f; // 攻击伤害
    
    public float attackDetectionRange = 2f; // 攻击检测范围
    public float attackAngle = 30f; // 攻击有效角度
    public GameObject hitEffect; // 攻击命中特效
    public AudioSource hitAudio; // 攻击命中音效
    
    private bool _isAttack; // 是否在攻击状态
    private bool _isDead; // 防重复死亡计数标志
    private Animator _animator;  // 动画控制器
    private NavMeshAgent _agent; // 导航代理
    private float _attackTimer; // 攻击计时器
    private float hp; // 当前生命值
    
    void Start()
    {
        hp = MaxHP;
        hpSlider.maxValue = MaxHP;
        hpSlider.value = hp;
        
        _animator = GetComponent<Animator>();
        _agent = GetComponent<NavMeshAgent>();
    }

    void Update()
    {
        // 死亡或暂停时不执行逻辑
        if (Time.timeScale == 0 || hp <= 0 || _isDead)
        {
            return;
        }
        
        if (_isAttack)
        {
            AttackState();
        }
        else
        {
            IdleState();
        }
        
        // 血条始终朝向摄像机
        if (hpSlider != null && Camera.main != null)
        {
            hpSlider.transform.LookAt(Camera.main.transform);
        }
    }

    private void LateUpdate()
    {
        // 修复原版致命卡关 Bug：敌人掉落出浮空岛（y < -10）时必须先通知 GameManager.EnemyDead() 递减计数，否则传送门永远无法开启
        if (transform.position.y < -10)
        {
            if (!_isDead)
            {
                _isDead = true;
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.EnemyDead();
                }
            }
            Destroy(this.gameObject);
        }
    }

    // 空闲状态
    private void IdleState()
    {
        if (Vector3.Distance(GameManager.Instance.GetPlayerPos(), transform.position) < activeRange)
        {
            _isAttack = true;
        }
    }
    
    // 攻击状态
    private void AttackState()
    {
        if (_animator.GetCurrentAnimatorStateInfo(0).IsName("Attack01"))
        {
            AttackStateLookAtPlayer();
            return;
        }
        
        if (Vector3.Distance(GameManager.Instance.GetPlayerPos(), transform.position) < attackRange)
        {
            _agent.isStopped = true;
            if (_attackTimer > 0)
            {
                _attackTimer -= Time.deltaTime;
            }
            else
            {
                _attackTimer = attackInterval;
                _animator.SetBool("attack", true);
            }
            _animator.SetBool("run", false);
        }
        else
        {
            _agent.isStopped = false;
            _animator.SetBool("attack", false);
            _animator.SetBool("run", true);
            _agent.SetDestination(GameManager.Instance.GetPlayerPos());
        }
    }

    // 攻击状态朝向玩家
    public void AttackStateLookAtPlayer()
    {
        if (_isAttack)
        {
            Vector3 lookPos = GameManager.Instance.GetPlayerPos();
            lookPos.y = transform.position.y;
            Vector3 diff = lookPos - transform.position;
            if (diff.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.Lerp(transform.rotation, Quaternion.LookRotation(diff), 10 * Time.deltaTime);
            }
        }
    }
    
    // 攻击检测（由动画事件触发）
    public void AttackDetection()
    {
        Collider[] colliders = Physics.OverlapSphere(transform.position, attackDetectionRange, LayerMask.GetMask("Player"));
        
        for (int i = 0; i < colliders.Length; i++)
        {
            Vector3 dir = colliders[i].transform.position - transform.position;
            dir.y = 0;
            float angle = Vector3.Angle(transform.forward, dir);
            if (angle < attackAngle / 2)
            {
                PlayerControl pc = colliders[i].GetComponent<PlayerControl>();
                if (pc != null)
                {
                    pc.Damage(attackDamage);
                }
                if (hitEffect != null)
                {
                    GameObject hitPart = GameObject.Instantiate(hitEffect, colliders[i].transform.position + Vector3.up, Quaternion.identity);
                    GameObject.Destroy(hitPart, 1f);
                }
            }
        }
    }
    
    // 受伤
    public void Damage(float damage)
    {
        if (hp <= 0 || _isDead)
        {
            return;
        }
        if (hitAudio != null) hitAudio.Play();
        hp -= damage;
        if (hpSlider != null) hpSlider.value = hp;
        if (hp <= 0)
        {
            _isDead = true;
            _animator.SetBool("die", true);
            _isAttack = false;
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
            }
            GameManager.Instance.EnemyDead();
            Destroy(this.gameObject, 2f);
        }
        else
        {
            _animator.SetTrigger("hit");
        }
    }
}
