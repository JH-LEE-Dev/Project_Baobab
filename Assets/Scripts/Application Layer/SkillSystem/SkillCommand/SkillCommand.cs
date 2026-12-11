using UnityEngine;

public abstract class SkillCommand : ScriptableObject
{
    public int level = 0;
    public float amount = 0f;
    public SkillCommandType skillCommandType;

    // true면 같은 명령을 쓰는 특성 여럿의 값을 더하지 않고 가장 큰 값 하나만 적용한다(상위 특성이 하위를 대체).
    // SkillDispatcher가 누적값(툴팁 X → Z 포함)을 최댓값으로 셈하고, Execute에는 그 최댓값을 amount로 넘긴다.
    // 그래서 구매 순서 · 이어하기 불러오기 순서와 상관없이 결과가 같다.
    public virtual bool bTakesHighestAmount => false;

    public abstract void Execute(ICommandHandleSystem _system);
    public abstract void Undo(ICommandHandleSystem _system);
    // 세이브를 불러오는 동안 켠다(SkillManager.LoadSaveData). 그때는 특성마다 레벨 1부터 다시 보내므로
    // 한 프레임에 로그가 수백 줄 몰린다.
    public static bool bSuppressDebugLog;

    // 개발용 확인 로그다. 에디터에서 특성을 찍을 때만 남기고, 그 밖에서는 호출째(문자열 만들기까지) 빠진다.
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void PrintDebug()
    {
        if (true == bSuppressDebugLog) return;

        Debug.Log($"특성 스킬 실행 : {skillCommandType}, 값 : {amount}");
    }
}