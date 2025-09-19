// ReplayManager.cs (基準点の数を任意に設定できる最終版)
using UnityEngine;
using System.Collections.Generic; // Listを使うために必要
using System.Linq; // Listのチェックを簡単にするために必要

public class ReplayManager : MonoBehaviour
{
    [Header("リプレイ設定")]
    public GameObject playerObject;
    public string replayFileName = "replay_data";

    [Header("座標キャリブレーション")]
    [Tooltip("Unity上で配置した目印オブジェクトのリスト")]
    public List<Transform> unityReferencePoints = new List<Transform>();
    [Tooltip("Sauerbraten内で記録した座標のリスト")]
    public List<Vector3> sauerReferencePoints = new List<Vector3>();

    [Header("スムーズ補間")]
    [Tooltip("数値を大きくすると、より速く目標に追従します")]
    public float smoothingFactor = 15.0f;

    [Header("最終微調整")]
    [Tooltip("再生しながらこの値を調整して、ズレを完璧に補正します")]
    public Vector3 fineTuneOffset;

    // --- Private Variables ---
    private List<ReplayFrame> replayFrames;
    private float replayTime = 0f;
    private int currentFrameIndex = 0;
    private const float DMF = 16.0f;
    private Vector3 positionOffset;
    private Quaternion rotationCorrection;
    private float scaleCorrection;
    private bool isCalibrated = false;
    private Vector3 targetPosition;
    private Quaternion targetRotation;
    private bool isFirstFrame = true;

    void Start()
    {
        CalibrateCoordinates();

        replayFrames = ReplayLoader.LoadReplayData(replayFileName);
        if (replayFrames != null && replayFrames.Count > 0)
        {
            Debug.Log("Loaded " + replayFrames.Count + " replay frames successfully!");
        }
    }

    void CalibrateCoordinates()
    {
        // 基準点の数が一致しているか、2つ以上あるか、Nullが含まれていないかを確認
        if (unityReferencePoints.Count != sauerReferencePoints.Count || unityReferencePoints.Count < 2 || unityReferencePoints.Any(t => t == null))
        {
            Debug.LogError("キャリブレーションエラー: Unity側とSauerbraten側の基準点の数を同じにし、少なくとも2つ以上設定してください。また、Unity側のリストに空の要素がないか確認してください。");
            isCalibrated = false;
            return;
        }

        int pointCount = unityReferencePoints.Count;

        // --- 1. 基準点の中心（重心）を計算 ---
        Vector3 unityCentroid = Vector3.zero;
        Vector3 sauerCentroidSwapped = Vector3.zero;
        List<Vector3> unityPositions = new List<Vector3>();
        List<Vector3> sauerPositionsSwapped = new List<Vector3>();

        for (int i = 0; i < pointCount; i++)
        {
            unityPositions.Add(unityReferencePoints[i].position);
            unityCentroid += unityPositions[i];

            sauerPositionsSwapped.Add(new Vector3(sauerReferencePoints[i].x, sauerReferencePoints[i].z, sauerReferencePoints[i].y));
            sauerCentroidSwapped += sauerPositionsSwapped[i];
        }
        unityCentroid /= pointCount;
        sauerCentroidSwapped /= pointCount;

        // --- 2. 回転のズレを計算 ---
        Vector3 representativeSauerVec = sauerPositionsSwapped[0] - sauerCentroidSwapped;
        Vector3 representativeUnityVec = unityPositions[0] - unityCentroid;
        rotationCorrection = Quaternion.FromToRotation(representativeSauerVec, representativeUnityVec);

        // --- 3. 縮尺のズレを計算 ---
        float unityDist = 0, sauerDist = 0;
        for (int i = 0; i < pointCount; i++)
        {
            unityDist += Vector3.Distance(unityPositions[i], unityCentroid);
            sauerDist += Vector3.Distance(sauerPositionsSwapped[i], sauerCentroidSwapped);
        }
        scaleCorrection = (unityDist / pointCount) / (sauerDist / pointCount);

        // --- 4. 位置のズレ（オフセット）を計算 ---
        positionOffset = unityCentroid - (rotationCorrection * sauerCentroidSwapped * scaleCorrection);

        isCalibrated = true;
        Debug.Log(pointCount + "点キャリブレーション完了！ Scale: " + scaleCorrection);
    }

    void Update()
    {
        if (playerObject == null || replayFrames == null || !isCalibrated) return;

        replayTime += Time.deltaTime;
        while (currentFrameIndex < replayFrames.Count && replayFrames[currentFrameIndex].GameMillis <= replayTime * 1000)
        {
            DecodeAndSetTarget(replayFrames[currentFrameIndex]);
            currentFrameIndex++;
        }

        if (!isFirstFrame)
        {
            float lerpAmount = Time.deltaTime * smoothingFactor;
            playerObject.transform.position = Vector3.Lerp(playerObject.transform.position, targetPosition, lerpAmount);
            playerObject.transform.rotation = Quaternion.Slerp(playerObject.transform.rotation, targetRotation, lerpAmount);
        }
    }

    void DecodeAndSetTarget(ReplayFrame frame)
    {
        if (frame.Channel != 0 || frame.DataBytes.Count == 0) return;
        int messageType = frame.DataBytes[0];

        if (messageType == 4) // N_POS
        {
            PacketReader p = new PacketReader(frame.DataBytes);
            int cn = p.GetUint(); int physstate = p.GetByte(); int flags = p.GetUint();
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

            Vector3 sauerPosSwapped = new Vector3(o.x, o.z, o.y);
            Vector3 calculatedPosition = (rotationCorrection * sauerPosSwapped * scaleCorrection) + positionOffset;
            targetPosition = calculatedPosition + fineTuneOffset;

            Quaternion sauerRotation = Quaternion.Euler(pitch, -yaw - 90, 0);
            targetRotation = rotationCorrection * sauerRotation;

            if (isFirstFrame)
            {
                playerObject.transform.position = targetPosition;
                playerObject.transform.rotation = targetRotation;
                isFirstFrame = false;
            }
        }
    }
}