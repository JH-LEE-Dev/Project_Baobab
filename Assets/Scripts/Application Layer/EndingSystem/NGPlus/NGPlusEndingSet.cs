using PresentationLayer.VFX;
using UnityEngine;

/// <summary>
/// 새 게임+ 엔딩(감사 티켓 → 프로펠러기 → 진 엔딩)이 쓰는 프리팹·재질·그림 묶음. NGPlusVfxSet이 이 에셋을 가리킨다.
/// 엔딩 씬에는 GameInstaller가 없어서 마을에서 떠날 때 NGPlusEndingContext로 넘긴다.
/// 체험판 빌드에서는 NGPlusVfxSet 참조가 비워져 함께 빠진다. 일반 모드는 이 에셋을 읽지 않는다.
/// </summary>
[CreateAssetMenu(fileName = "NGPlusEndingSet", menuName = "Scriptable Objects/NGPlus/Ending Set")]
public class NGPlusEndingSet : ScriptableObject
{
    [Header("프로펠러기")]
    public GameObject airplanePrefab;
    // 오프로드가 프로펠러기로 바뀔 때의 전리품 진화 연출. 없으면 연출 없이 바로 바뀐다.
    public NGPlusAirplaneReveal revealPrefab;
    // 상호작용 외곽선(본편 차와 같은 재질). 없으면 외곽선 없이 그린다.
    public Material outlineWriterMaterial;
    public Material outlineMaterial;

    [Header("날개에 부딪힌 나무 (본편 나무 사망 이펙트)")]
    // 1스테이지: 나무 색으로 칠하는 수관·밑동 + 고유 색 임팩트
    public ParticleSystem leafTop;
    public ParticleSystem leafBottom;
    public ParticleSystem leafImpact;
    // 2 ~ 4스테이지(포자·별·용암) 순서. 고유 색 그대로 쓴다.
    public ParticleSystem[] stageTops;
    public ParticleSystem[] stageBottoms;

    [Header("하늘 장면")]
    // 맑은 하늘을 나는 작은 비행기(Airplane_Base를 줄인 그림). 없으면 하늘만 보인다.
    public Sprite skyAirplaneSprite;
}
