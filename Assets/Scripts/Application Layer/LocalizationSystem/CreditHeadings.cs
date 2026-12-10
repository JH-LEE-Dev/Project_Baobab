using TMPro;
using UnityEngine;

public static class CreditHeadings
{
    // The main-menu and ending rolls share these section names. Only the headings are localized.
    private static readonly (string section, string key)[] Sections =
    {
        ("Core Team", "CreditDeveloper"),
        ("Music", "CreditMusic"),
        ("Additional Sound Design", "CreditAdditionalSound"),
        ("Capsule Artwork", "CreditCapsuleArtwork"),
        ("Third-Party Audio", "CreditExternalAudio"),
        ("Special Thanks", "CreditSpecialThanks"),
        ("Ending", "EndingThanks")
    };

    public static void Apply(RectTransform content, LocalizationManager localization)
    {
        if (content == null || localization == null) return;
        foreach (Transform section in content)
        {
            var heading = section.Find("Title");
            if (heading == null || !heading.TryGetComponent<TMP_Text>(out var text)) continue;
            foreach (var entry in Sections)
            {
                if (section.name.TrimEnd() != entry.section) continue;
                var translation = localization.GetText(entry.key);
                if (!string.IsNullOrEmpty(translation)) text.text = translation;
                break;
            }
        }
    }
}
