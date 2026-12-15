using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Bounce : MonoBehaviour
{
   public Vector3 bounceForce; // 弹跳力

   private void OnTriggerEnter(Collider other)
   {
      // 碰撞到玩家时给玩家添加一个跳跃力
      if (other.CompareTag("Player"))
      {
         other.GetComponent<Rigidbody>().AddForce(bounceForce, ForceMode.Impulse);
      }
   }
}
