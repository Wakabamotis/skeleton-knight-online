using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 瞬移残影对象池（对象池设计模式）
/// 解决原项目中每次瞬移频繁 new Mesh() / new Material() 导致的 GC 卡顿与内存泄漏问题
/// </summary>
public static class AfterimagePool
{
    private static readonly Queue<UpdateColorAndLife> Pool = new Queue<UpdateColorAndLife>();
    private static Transform _poolRoot;

    private static void EnsureRoot()
    {
        if (_poolRoot == null)
        {
            GameObject rootObj = new GameObject("[AfterimagePool]");
            Object.DontDestroyOnLoad(rootObj);
            _poolRoot = rootObj.transform;
        }
    }

    public static void Spawn(SkinnedMeshRenderer skin, Material templateMat, Vector3 worldPos, Quaternion worldRot)
    {
        if (skin == null || templateMat == null) return;
        EnsureRoot();

        UpdateColorAndLife item = null;
        while (Pool.Count > 0 && item == null)
        {
            item = Pool.Dequeue();
        }

        MeshFilter mf;
        MeshRenderer mr;

        if (item == null)
        {
            GameObject go = new GameObject("Afterimage_Pooled");
            go.transform.SetParent(_poolRoot);
            mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = new Mesh();
            mr = go.AddComponent<MeshRenderer>();
            mr.material = new Material(templateMat);
            item = go.AddComponent<UpdateColorAndLife>();
            item.mat = mr.material;
            item.usePool = true;
        }
        else
        {
            mf = item.GetComponent<MeshFilter>();
            mr = item.GetComponent<MeshRenderer>();
            if (mf.sharedMesh == null) mf.sharedMesh = new Mesh();
            if (item.mat == null)
            {
                mr.material = new Material(templateMat);
                item.mat = mr.material;
            }
        }

        mf.sharedMesh.Clear();
        skin.BakeMesh(mf.sharedMesh);

        Transform t = item.transform;
        t.position = worldPos;
        t.rotation = worldRot;
        item.ResetLife(0.8f, 1f);
        item.gameObject.SetActive(true);
    }

    public static void Recycle(UpdateColorAndLife item)
    {
        if (item == null) return;
        EnsureRoot();
        item.gameObject.SetActive(false);
        item.transform.SetParent(_poolRoot);
        Pool.Enqueue(item);
    }
}
