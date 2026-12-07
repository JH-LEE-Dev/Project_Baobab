using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 나무 등급·원목 드랍 밸런스 묶음. 일반 모드 값은 GameInstaller 프리팹에 들어 있다:
///   - 나무 등급 기본 확률·등급별 체력/드랍 배율: InDungeonObjectManager.treeGradeProbs / treeGradeStatMultiplierDatas
///   - 수종별 원목 드랍 수·상위 등급 나무 드랍 수: LogItemController.logDropCntDatas / highGradeDropCntMin·Max
/// 새 게임+에서만 두 컴포넌트가 이 에셋(TreeBalanceData_NGPlus)의 값으로 갈아 끼운다. 일반 모드는 읽지 않는다.
/// 등급 확률은 시작 값이고, 특성(IncreaseTreeGradeProb)이 그 위에 더한다.
/// </summary>
[CreateAssetMenu(fileName = "TreeBalanceData", menuName = "Game/Tree Balance Data")]
public class TreeBalanceData : ScriptableObject
{
    [Header("나무 등급 (InDungeonObjectManager)")]
    [Tooltip("Normal보다 높은 등급의 시작 확률(퍼센트 0~100). Normal은 나머지를 가져간다. 특성이 여기에 더한다.")]
    public List<TreeGradeProb> treeGradeProbs;
    [Tooltip("나무 등급별 체력 배율·원목 드랍 배율. 없는 등급은 1배.")]
    public List<TreeGradeStatMultiplierData> treeGradeStatMultiplierDatas;

    [Header("원목 드랍 수 (LogItemController)")]
    [Tooltip("수종별 원목 드랍 수(min~max). 상위 등급(Fascinating 이상) 나무는 아래 값을 쓴다.")]
    public List<LogDropCntData> logDropCntDatas;
    public int highGradeDropCntMin = 4;
    public int highGradeDropCntMax = 7;
}
