using UnityEngine;

public sealed class NGPlusAbilityPictures : ScriptableObject
{
    [SerializeField] private Sprite boomerangOrbitSpeed;
    [SerializeField] private Sprite boomerangOrbitDuration;
    [SerializeField] private Sprite boomerangPermanentOrbit;

    public Sprite Resolve(SkillType _type)
    {
        switch (_type)
        {
            case SkillType.BoomerangPlusOrbitSpeed1:
            case SkillType.BoomerangPlusOrbitSpeed2: return boomerangOrbitSpeed;
            case SkillType.BoomerangPlusOrbitDuration1: return boomerangOrbitDuration;
            case SkillType.BoomerangPlusPermanentOrbit: return boomerangPermanentOrbit;
            default: return null;
        }
    }
}
