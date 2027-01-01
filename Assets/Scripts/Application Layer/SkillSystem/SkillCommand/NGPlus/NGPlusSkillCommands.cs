using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 새 게임+ 전용 특성 명령을 본편 프리팹(GameInstaller의 SkillDispatcher.skillCommands) 없이 등록한다.
/// SkillDispatcher.Initialize가 새 게임+일 때만 부른다(모드는 GameInstaller가 만들어지기 전에 메인 메뉴에서 정해진다).
/// 명령은 에셋이 아니라 실행 중에 만든 인스턴스다. 정적 변수에 들고 있지 않고 SkillDispatcher의 사전만 참조하므로,
/// GameInstaller가 사라지면(메인 메뉴로 나가면) 다음 씬 정리 때 함께 정리된다(GameInstaller마다 Types 개수만큼).
/// </summary>
public static class NGPlusSkillCommands
{
    private static readonly SkillCommandType[] Types =
    {
        SkillCommandType.BoomerangPlusOrbitDuration,
        SkillCommandType.BoomerangPlusOrbitSpeed,
        SkillCommandType.BoomerangPlusPermanentOrbit,
        SkillCommandType.AppreciationTicket,
        SkillCommandType.LumiBoomerangPlus,
        SkillCommandType.LumiDronePlus,
    };

    public static void Register(Dictionary<SkillCommandType, SkillCommand> _skillDic, Dictionary<SkillCommandType, float> _accumulatedAmounts)
    {
        if (null == _skillDic || null == _accumulatedAmounts) return;

        for (int i = 0; i < Types.Length; i++)
        {
            SkillCommandType type = Types[i];
            if (_skillDic.ContainsKey(type)) continue; // 같은 명령 에셋이 이미 목록에 있으면 그것을 쓴다

            SkillCommand command = Create(type);
            if (null == command) continue;

            _skillDic.Add(type, command);
            _accumulatedAmounts[type] = 0f;
        }
    }

    /// <summary>특성창 툴팁에서 수치 대신 해금 표시로 보여줄 명령(켜짐/꺼짐형).</summary>
    public static bool ShowsUnlockValue(SkillCommandType _type)
    {
        return _type == SkillCommandType.BoomerangPlusPermanentOrbit || _type == SkillCommandType.AppreciationTicket
            || _type == SkillCommandType.LumiBoomerangPlus || _type == SkillCommandType.LumiDronePlus;
    }

    private static SkillCommand Create(SkillCommandType _type)
    {
        SkillCommand command;
        switch (_type)
        {
            case SkillCommandType.BoomerangPlusOrbitDuration: command = ScriptableObject.CreateInstance<SC_BoomerangPlusOrbitDuration>(); break;
            case SkillCommandType.BoomerangPlusOrbitSpeed: command = ScriptableObject.CreateInstance<SC_BoomerangPlusOrbitSpeed>(); break;
            case SkillCommandType.BoomerangPlusPermanentOrbit: command = ScriptableObject.CreateInstance<SC_BoomerangPlusPermanentOrbit>(); break;
            case SkillCommandType.AppreciationTicket: command = ScriptableObject.CreateInstance<SC_AppreciationTicket>(); break;
            case SkillCommandType.LumiBoomerangPlus: command = ScriptableObject.CreateInstance<SC_LumiBoomerangPlus>(); break;
            case SkillCommandType.LumiDronePlus: command = ScriptableObject.CreateInstance<SC_LumiDronePlus>(); break;
            default: return null;
        }

        command.name = "[NGPlus] " + _type;
        command.skillCommandType = _type;
        return command;
    }
}
