using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using System.Collections;

public class ReplayManager : MonoBehaviour
{
    [Header("リプレイ設定")]
    public GameObject playerPrefab;
    public string replayFileName = "replay_data";
    public int maxPlayers = 16;

    [Header("エフェクト設定")]
    public GameObject bulletTrailPrefab; // 弾道のプレハブ（LineRenderer付き）
    [Tooltip("弾が届く最大距離")]
    public float maxShootDistance = 100f;

    [Header("座標キャリブレーション")]
    public List<Transform> unityReferencePoints = new List<Transform>();
    public List<Vector3> sauerReferencePoints = new List<Vector3>();

    [Header("固定軸補正 (斜めの座標系補正)")]
    public float fixedYawCorrection = 0f;

    [Header("スムーズ補間")]
    public float smoothingFactor = 15.0f;

    [Header("最終微調整")]
    public Vector3 fineTuneOffset;

    // --- Private Variables ---
    private List<ReplayFrame> replayFrames;
    private float replayTime = 0f;
    private int currentFrameIndex = 0;
    private const float DMF = 16.0f;
    private const int CN_OFFSET = 128;

    private Vector3 positionOffset;
    private Quaternion rotationCorrection;
    private float scaleCorrection;
    private bool isCalibrated = false;

    private Dictionary<int, GameObject> playerObjects = new Dictionary<int, GameObject>();
    private Dictionary<int, Vector3> targetPositions = new Dictionary<int, Vector3>();
    private Dictionary<int, Quaternion> targetRotations = new Dictionary<int, Quaternion>();
    private Dictionary<int, Color> playerDefaultColors = new Dictionary<int, Color>();

    private bool isFirstFrame = true;
    private Quaternion fixedAxisRotation;

    void Start()
    {
        fixedAxisRotation = Quaternion.Euler(0, fixedYawCorrection, 0);
        CalibrateCoordinates();

        if (playerPrefab != null)
        {
            for (int i = 0; i < maxPlayers; i++)
            {
                GameObject newPlayer = Instantiate(playerPrefab, Vector3.zero, Quaternion.identity, transform);
                newPlayer.name = "Player_" + i;
                playerObjects.Add(i, newPlayer);
                targetPositions.Add(i, Vector3.zero);
                targetRotations.Add(i, Quaternion.identity);
            }
        }

        replayFrames = ReplayLoader.LoadReplayData(replayFileName);
    }

    void CalibrateCoordinates()
    {
        if (unityReferencePoints.Count != sauerReferencePoints.Count || unityReferencePoints.Count < 2 || unityReferencePoints.Any(t => t == null))
        {
            Debug.LogError("キャリブレーションエラー: 基準点の設定を確認してください。");
            isCalibrated = false;
            return;
        }

        int pointCount = unityReferencePoints.Count;
        Vector3 unityCentroid = Vector3.zero;
        Vector3 sauerCentroidSwapped = Vector3.zero;
        List<Vector3> unityPositions = new List<Vector3>();
        List<Vector3> sauerPositionsSwapped = new List<Vector3>();

        for (int i = 0; i < pointCount; i++)
        {
            unityPositions.Add(unityReferencePoints[i].position);
            unityCentroid += unityPositions[i];
            Vector3 sauerSwapped = new Vector3(-sauerReferencePoints[i].x, sauerReferencePoints[i].z, sauerReferencePoints[i].y);
            Vector3 correctedSauerPos = fixedAxisRotation * sauerSwapped;
            sauerPositionsSwapped.Add(correctedSauerPos);
            sauerCentroidSwapped += correctedSauerPos;
        }
        unityCentroid /= pointCount;
        sauerCentroidSwapped /= pointCount;

        rotationCorrection = Quaternion.FromToRotation(sauerPositionsSwapped[0] - sauerCentroidSwapped, unityPositions[0] - unityCentroid);

        float unityDist = 0, sauerDist = 0;
        for (int i = 0; i < pointCount; i++)
        {
            unityDist += Vector3.Distance(unityPositions[i], unityCentroid);
            sauerDist += Vector3.Distance(sauerPositionsSwapped[i], sauerCentroidSwapped);
        }
        scaleCorrection = (unityDist / pointCount) / (sauerDist / pointCount);
        positionOffset = unityCentroid - (rotationCorrection * sauerCentroidSwapped * scaleCorrection);

        isCalibrated = true;
    }

    void Update()
    {
        if (playerObjects.Count == 0 || replayFrames == null || !isCalibrated) return;

        replayTime += Time.deltaTime;
        while (currentFrameIndex < replayFrames.Count && replayFrames[currentFrameIndex].GameMillis <= replayTime * 1000)
        {
            DecodeAndSetTarget(replayFrames[currentFrameIndex]);
            currentFrameIndex++;
        }

        if (!isFirstFrame)
        {
            float lerpAmount = Time.deltaTime * smoothingFactor;

            foreach (var kvp in playerObjects)
            {
                int cn = kvp.Key;
                GameObject player = kvp.Value;

                if (targetPositions.ContainsKey(cn))
                {
                    Vector3 lastPosition = player.transform.position;

                    player.transform.position = Vector3.Lerp(player.transform.position, targetPositions[cn], lerpAmount);
                    player.transform.rotation = Quaternion.Slerp(player.transform.rotation, targetRotations[cn], lerpAmount);

                    Animator anim = player.GetComponent<Animator>();
                    if (anim != null)
                    {
                        Vector3 worldVelocity = (player.transform.position - lastPosition) / Time.deltaTime;
                        Vector3 localVelocity = player.transform.InverseTransformDirection(worldVelocity);
                        anim.SetFloat("VelX", localVelocity.x * 0.1f);
                        anim.SetFloat("VelZ", localVelocity.z * 0.1f);
                        anim.SetFloat("Speed", worldVelocity.magnitude * 0.1f);
                    }
                }
            }
        }
    }

    void DecodeAndSetTarget(ReplayFrame frame)
    {
        if (frame.DataBytes == null || frame.DataBytes.Count == 0) return;

        int messageType = frame.DataBytes[0];

        if (messageType == 4) // N_POS
        {
            PacketReader p = new PacketReader(frame.DataBytes);
            int rawCn = p.GetUint();
            int cn = rawCn - CN_OFFSET;

            int physstate = p.GetByte();
            int flags = p.GetUint();
            Vector3 o = Vector3.zero;

            for (int k = 0; k < 3; k++)
            {
                int val = p.GetByte(); val |= p.GetByte() << 8;
                if ((flags & (1 << k)) != 0)
                {
                    val |= p.GetByte() << 16;
                    if ((val & 0x800000) != 0) { val = (val << 8) >> 8; }
                }
                o[k] = val / DMF;
            }
            int dir = p.GetByte(); dir |= p.GetByte() << 8;
            float yaw = dir % 360; float pitch = Mathf.Clamp(dir / 360, 0, 180) - 90;

            if (cn < 0 || cn >= maxPlayers || !playerObjects.ContainsKey(cn)) return;

            Vector3 sauerPosSwapped = new Vector3(-o.x, o.z, o.y);
            sauerPosSwapped = fixedAxisRotation * sauerPosSwapped;
            Vector3 calculatedPosition = (rotationCorrection * sauerPosSwapped * scaleCorrection) + positionOffset;
            targetPositions[cn] = calculatedPosition + fineTuneOffset;

            Quaternion sauerRotation = Quaternion.Euler(pitch, yaw, 0);
            targetRotations[cn] = rotationCorrection * (fixedAxisRotation * sauerRotation);

            if (isFirstFrame) { isFirstFrame = false; }
        }
        else if (messageType == 7 || messageType == 13 || messageType == 14)
        {
            PacketReader p = new PacketReader(frame.DataBytes);
            int rawCn = p.GetSauerInt();
            int cn = rawCn - CN_OFFSET;

            if (cn >= 0 && cn < maxPlayers)
            {
                lastShootTime[cn] = Time.time;
                Debug.Log($"<color=red>【射撃検知】</color> Type:{messageType} プレイヤー:{cn}");

                // --- 演出の実行 ---
                ExecuteShootVisuals(cn);
            }
        }
    }

    // ★Unity側で計算して射撃演出を行うメイン関数
    void ExecuteShootVisuals(int cn)
    {
        if (!playerObjects.ContainsKey(cn)) return;
        GameObject shooter = playerObjects[cn];

        // 1. 弾道の「始点」は銃口（見た目の自然さのため）
        Transform muzzle = FindMuzzlePoint(shooter.transform);
        Vector3 startPoint = (muzzle != null) ? muzzle.position : shooter.transform.position + Vector3.up * 1.5f;

        // 2. 弾道の「方向」はプレイヤー本体の向きを使用（アニメの影響を受けない「芯」の向き）
        // shooter.transform.rotation にはリプレイの Yaw と Pitch がすでに入っています
        Vector3 fireDirection = shooter.transform.forward;

        // 3. 着弾点の計算（デフォルトは最大射程）
        Vector3 endPoint = startPoint + (fireDirection * maxShootDistance);

        // 4. レイキャストで着弾判定
        // プレイヤー自身のコライダーに当たらないよう、少し前方から飛ばすかレイヤーを設定してください
        RaycastHit hit;
        if (Physics.Raycast(startPoint, fireDirection, out hit, maxShootDistance))
        {
            endPoint = hit.point;

            // ★追加：着弾地点に小さな火花などを出すとよりリアルになります
            // CreateImpactEffect(hit.point, hit.normal); 
        }

        // 5. 演出：マズルフラッシュ再生
        if (muzzle != null)
        {
            ParticleSystem muzzlePart = muzzle.GetComponentInChildren<ParticleSystem>();
            if (muzzlePart != null) { muzzlePart.Stop(); muzzlePart.Play(); }

            Light muzzleLight = muzzle.GetComponentInChildren<Light>();
            if (muzzleLight != null) StartCoroutine(MuzzleFlashLightRoutine(muzzleLight));
        }

        // 6. 演出：弾道（LineRenderer）の生成
        if (bulletTrailPrefab != null)
        {
            StartCoroutine(BulletTrailRoutine(startPoint, endPoint));
        }

        // 7. 演出：反動アニメーション（もしAnimatorにTriggerを設定していれば）
        Animator anim = shooter.GetComponent<Animator>();
        if (anim != null) anim.SetTrigger("Fire");

        
    }

    // 銃口オブジェクトを再帰的に探すヘルパー
    Transform FindMuzzlePoint(Transform parent)
    {
        if (parent.name == "MuzzlePoint") return parent;
        foreach (Transform child in parent)
        {
            Transform result = FindMuzzlePoint(child);
            if (result != null) return result;
        }
        return null;
    }

    IEnumerator MuzzleFlashLightRoutine(Light flashLight)
    {
        flashLight.enabled = true;
        yield return new WaitForSeconds(0.05f);
        flashLight.enabled = false;
    }

    IEnumerator BulletTrailRoutine(Vector3 start, Vector3 end)
    {
        GameObject trail = Instantiate(bulletTrailPrefab);
        LineRenderer lr = trail.GetComponent<LineRenderer>();
        lr.SetPosition(0, start);
        lr.SetPosition(1, end);
        yield return new WaitForSeconds(0.08f);
        Destroy(trail);
    }

    IEnumerator ShootEffectRoutine(int cn)
    {
        if (!playerObjects.ContainsKey(cn)) yield break;
        GameObject player = playerObjects[cn];
        Renderer[] renderers = player.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) yield break;

        if (!playerDefaultColors.ContainsKey(cn))
        {
            playerDefaultColors.Add(cn, renderers[0].material.color);
        }

        Color originalColor = playerDefaultColors[cn];
        foreach (var r in renderers) { if (r != null) r.material.color = Color.red; }
        yield return new WaitForSeconds(0.08f);
        foreach (var r in renderers) { if (r != null) r.material.color = originalColor; }
    }

    public Dictionary<int, GameObject> GetPlayerObjects() { return playerObjects; }

    private Dictionary<int, float> lastShootTime = new Dictionary<int, float>();

    public bool IsRecentlyShooting(int cn)
    {
        if (!lastShootTime.ContainsKey(cn)) return false;
        return (Time.time - lastShootTime[cn]) < 1.0f;
    }
}