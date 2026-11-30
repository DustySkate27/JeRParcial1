
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization.Settings;

public class LocalizationLanguageButton : MonoBehaviour
{
    [SerializeField] private Button button;

    private int currentLocaleIndex;

    private void Awake()
    {
        button.onClick.AddListener(ChangeLanguage);
    }

    private IEnumerator Start()
    {
        yield return LocalizationSettings.InitializationOperation;

        UpdateCurrentLocaleIndex();
    }

    public void ChangeLanguage()
    {
        var locales = LocalizationSettings.AvailableLocales.Locales;

        if (locales.Count == 0)
            return;

        currentLocaleIndex++;

        if (currentLocaleIndex >= locales.Count)
            currentLocaleIndex = 0;

        LocalizationSettings.SelectedLocale = locales[currentLocaleIndex];
    }

    private void UpdateCurrentLocaleIndex()
    {
        var locales = LocalizationSettings.AvailableLocales.Locales;

        currentLocaleIndex = locales.IndexOf(
            LocalizationSettings.SelectedLocale
        );

        if (currentLocaleIndex < 0)
            currentLocaleIndex = 0;
    }
}
