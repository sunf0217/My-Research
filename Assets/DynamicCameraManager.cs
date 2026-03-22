using UnityEngine;
using System.Collections.Generic;
using System.Linq;

public class DynamicCameraManager : MonoBehaviour
{
    public ReplayManager replayManager;

    [Header("カメラモード設定")]
    public int cameraMode = 1;
    public float switchCooldown = 3.0f;
    public float smoothSpeed = 10.0f;
    public LayerMask obstacleLayer;

    [Header("1人称視点 (Mode 3) 設定")]
    [Range(0f, 20f)] public float fpHeight = 1.6f; // 目の高さ調整用

    [Header("3人称視点 (Mode 1, 2, 5) 設定")]
    public float tpDistance = 5.0f;      // プレイヤーからの距離（引き）
    public float tpHeightOffset = 1.5f; // カメラの高さ

    private int currentTargetID = -1;
    private float lastSwitchTime = 0f;

    // モード3用のインデックス管理
    private int manualTargetIndex = 0;

    void Update()
    {
        // 数字キー 1-6 でモード切替
        for (int i = 1; i <= 6; i++)
        {
            if (Input.GetKeyDown(i.ToString()))
            {
                cameraMode = i;
                Debug.Log($"Camera Mode Changed to: {cameraMode}");

                // モード3に切り替えた瞬間に初期ターゲット(ID順で最初)を設定
                if (cameraMode == 3) InitializeManualTarget();
            }
        }

        // ★モード3の時だけ左クリックでターゲットを切り替える
        if (cameraMode == 3)
        {
            if (Input.GetMouseButtonDown(0))
            {
                SwitchManualTarget();
            }
        }

        HandleCameraLogic();
    }

    void HandleCameraLogic()
    {
        float currentTime = Time.time;

        // ★モード3, 4, 6 以外はスコアリングによる自動ターゲット選定を行う
        if (cameraMode != 3 && cameraMode != 4 && cameraMode != 6)
        {
            if (currentTime - lastSwitchTime >= switchCooldown || currentTargetID == -1)
            {
                int newTarget = GetTargetPlayerID();
                if (newTarget != -1)
                {
                    currentTargetID = newTarget;
                    lastSwitchTime = currentTime;
                }
            }
        }

        // 各モードの挙動。引数にInspectorで設定した変数を渡すように修正
        switch (cameraMode)
        {
            case 1: // 3人称（標準）
                FollowThirdPerson(currentTargetID, true, tpDistance, tpHeightOffset);
                break;
            case 2: // ショルダービュー（近め・低め）
                FollowThirdPerson(currentTargetID, false, tpDistance * 0.5f, tpHeightOffset * 0.8f);
                break;
            case 3: // 1人称（クリックで切替）
                FollowFirstPerson(currentTargetID);
                break;
            case 4: // 俯瞰（2人の中間）
                FollowTopDownMidpoint();
                break;
            case 5: // ロングレンジ3人称（より引き）
                FollowThirdPerson(currentTargetID, true, tpDistance * 2.0f, tpHeightOffset * 2.0f);
                break;
            case 6: // 固定マップ俯瞰
                FollowFixedMapOverview();
                break;
        }
    }

    // --- モード3用：ターゲットの初期化と切替ロジック ---

    void InitializeManualTarget()
    {
        var playerIDs = replayManager.GetPlayerObjects().Keys.OrderBy(id => id).ToList();
        if (playerIDs.Count > 0)
        {
            manualTargetIndex = 0;
            currentTargetID = playerIDs[manualTargetIndex];
            Debug.Log($"Manual Target Initialized: Player {currentTargetID}");
        }
    }

    void SwitchManualTarget()
    {
        var playerIDs = replayManager.GetPlayerObjects().Keys.OrderBy(id => id).ToList();
        if (playerIDs.Count == 0) return;

        // インデックスを1進めて、最後まで行ったら0に戻る
        manualTargetIndex = (manualTargetIndex + 1) % playerIDs.Count;
        currentTargetID = playerIDs[manualTargetIndex];

        Debug.Log($"Manual Switch: Tracking Player {currentTargetID}");
    }

    // --- スコアリングロジック (変更なし) ---
    int GetTargetPlayerID()
    {
        int bestID = -1;
        float bestScore = float.MaxValue;
        foreach (var kvp in replayManager.GetPlayerObjects())
        {
            int id = kvp.Key;
            GameObject obj = kvp.Value;
            float distanceScore = float.MaxValue;
            foreach (var other in replayManager.GetPlayerObjects())
            {
                if (id == other.Key) continue;
                float dist = Vector3.Distance(obj.transform.position, other.Value.transform.position);
                if (dist < distanceScore) distanceScore = dist;
            }
            float actionScore = replayManager.IsRecentlyShooting(id) ? 0f : 10f;
            float totalScore = distanceScore + actionScore;
            if (totalScore < bestScore) { bestScore = totalScore; bestID = id; }
        }
        return bestID;
    }

    // --- 各カメラ挙動の改良版 ---

    // 3人称視点：引数で距離と高さを指定可能に
    void FollowThirdPerson(int id, bool avoidObstacles, float dist, float hOffset)
    {
        if (!replayManager.GetPlayerObjects().ContainsKey(id)) return;
        Transform target = replayManager.GetPlayerObjects()[id].transform;

        // 目の高さをピボット（中心点）にする
        Vector3 pivotPos = target.position + Vector3.up * fpHeight;
        Vector3 rayDir = -target.forward;

        // プレイヤーの背後に距離分だけ離し、高さを加える
        Vector3 desiredPos = pivotPos + rayDir * dist + Vector3.up * hOffset;

        if (avoidObstacles)
        {
            RaycastHit hit;
            // 足元からではなくピボット位置からレイを飛ばすことで地面判定を避ける
            if (Physics.Raycast(pivotPos, (desiredPos - pivotPos).normalized, out hit, dist, obstacleLayer))
                desiredPos = hit.point + hit.normal * 0.2f;
        }

        transform.position = Vector3.Lerp(transform.position, desiredPos, Time.deltaTime * smoothSpeed);
        // 足元ではなく、ピボット（顔付近）を見るようにする
        transform.LookAt(pivotPos);
    }

    // 1人称視点：目の高さ(fpHeight)を使用
    void FollowFirstPerson(int id)
    {
        if (!replayManager.GetPlayerObjects().ContainsKey(id)) return;
        Transform target = replayManager.GetPlayerObjects()[id].transform;

        // 足元(target.position)に高さを足して目の位置にする
        Vector3 eyePos = target.position + Vector3.up * fpHeight;

        transform.position = Vector3.Lerp(transform.position, eyePos, Time.deltaTime * smoothSpeed);
        transform.rotation = Quaternion.Slerp(transform.rotation, target.rotation, Time.deltaTime * smoothSpeed);
    }

    void FollowTopDownMidpoint()
    {
        var players = replayManager.GetPlayerObjects().Values.ToList();
        if (players.Count < 2) return;
        float minDist = float.MaxValue;
        Vector3 p1 = Vector3.zero, p2 = Vector3.zero;
        for (int i = 0; i < players.Count; i++)
        {
            for (int j = i + 1; j < players.Count; j++)
            {
                float d = Vector3.Distance(players[i].transform.position, players[j].transform.position);
                if (d < minDist) { minDist = d; p1 = players[i].transform.position; p2 = players[j].transform.position; }
            }
        }
        Vector3 midpoint = (p1 + p2) / 2f;
        Vector3 cameraPos = midpoint + Vector3.up * 300f;
        transform.position = Vector3.Lerp(transform.position, cameraPos, Time.deltaTime * smoothSpeed);
        transform.rotation = Quaternion.Euler(90, 0, 0);
    }

    void FollowFixedMapOverview()
    {
        Vector3 fixedPos = new Vector3(0f, 1000f, 0f);
        Quaternion fixedRot = Quaternion.Euler(90f, 0f, 0f);
        transform.position = Vector3.Lerp(transform.position, fixedPos, Time.deltaTime * smoothSpeed);
        transform.rotation = Quaternion.Slerp(transform.rotation, fixedRot, Time.deltaTime * smoothSpeed);
    }
}