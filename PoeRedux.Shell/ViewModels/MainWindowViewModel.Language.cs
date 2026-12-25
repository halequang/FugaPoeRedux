using PoeRedux.Services;

namespace PoeRedux.ViewModels;

// The language of the window. The LG rules are in docs/product/requirements.md.
public partial class MainWindowViewModel
{
    public bool IsEnglish { get => Phrase.Language == Language.English; set => ChooseLanguage(value, Language.English); }
    public bool IsVietnamese { get => Phrase.Language == Language.Vietnamese; set => ChooseLanguage(value, Language.Vietnamese); }

    /// <summary>Changes every text at once, also while the app works: a run only reads the choices it started with (LG-1, LG-3).</summary>
    private void ChooseLanguage(bool chosen, Language language)
    {
        // A radio button also reports that it was switched off.
        if (!chosen || language == Phrase.Language)
            return;
        (Phrase.Language, _settings.Language) = (language, language);
        foreach (var group in Groups)
            group.Retranslate();
        OnPropertyChanged("");
        SaveWindowSoon();
    }

    // Not SaveSoon: a language or a mode is no choice of patches, so it must not replace those of a file that was out of reach (SC-5).
    private void SaveWindowSoon()
    {
        _savePending = true;
        _saveTimer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
    }
}
