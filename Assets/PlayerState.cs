// PlayerState.cs
using UnityEngine;

[System.Serializable]
public class PlayerState
{
    public int clientNum; // プレイヤーID
    public Vector3 position; // プレイヤーの位置 (Unity座標系: X, Y, Z)
    public float yaw; // ヨー角 (水平回転)
    public float pitch; // ピッチ角 (垂直回転)
    // バイオメトリクスデータはこのクラスに追加する
    // public float heartRate; 
}