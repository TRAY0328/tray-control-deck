using TrayDeck.Core;
using TrayDeck.Core.Model;

namespace TrayDeck.Tests;

/// <summary>
/// Language support on the engine side: the tray/window strings and the validator messages that the
/// Studio displays. (The HTML Studio has its own dictionaries, checked by scripts/verify-i18n.py.)
/// </summary>
public class LocalizationTests
{
    [Fact] public void KoreanIsTheSourceAndAlwaysAvailable()
    {
        L10n.SetLanguage("ko");
        Assert.Equal("Studio 열기", L10n.T("Studio 열기"));
        Assert.False(L10n.IsEnglish);
    }

    [Fact] public void EnglishTranslationIsUsedWhenAvailable()
    {
        L10n.SetLanguage("en");
        Assert.Equal("Open Studio", L10n.T("Studio 열기"));
        Assert.True(L10n.IsEnglish);
    }

    [Fact] public void UnknownKeyFallsBackToKoreanInsteadOfBreaking()
    {
        L10n.SetLanguage("en");
        Assert.Equal("번역 없는 문구", L10n.T("번역 없는 문구"));
    }

    [Fact] public void PlaceholdersAreFilled()
    {
        L10n.SetLanguage("en");
        Assert.Equal("The engine is running (port 43728).", L10n.T("엔진이 실행 중입니다 (포트 {0}).", 43728));
        L10n.SetLanguage("ko");
        Assert.Equal("엔진이 실행 중입니다 (포트 43728).", L10n.T("엔진이 실행 중입니다 (포트 {0}).", 43728));
    }

    [Fact] public void AnUnknownLanguageFollowsTheOs()
    {
        L10n.SetLanguage("fr");
        // "fr" is not shipped: the OS UI language decides, and it must still be one of the two
        Assert.Contains(L10n.Language, new[] { "ko", "en" });
    }

    [Fact] public void ValidatorMessagesAreLocalized()
    {
        L10n.SetLanguage("en");
        var p = new Profile { SchemaVersion = 99 };
        var issues = ProfileValidator.Validate(p);
        Assert.Contains(issues, i => i.Message == "Unsupported schema version");
        L10n.SetLanguage("ko");
        var koIssues = ProfileValidator.Validate(p);
        Assert.Contains(koIssues, i => i.Message == "지원하지 않는 스키마 버전");
    }

    [Fact] public void ActionCatalogCarriesEnglishNames()
    {
        var info = ActionCatalog.Get("app.launch")!;
        Assert.Equal("프로그램 실행", info.NameKo);
        Assert.Equal("Launch a program", info.NameEn);
        Assert.Equal("Apps", info.CategoryEn);
        // every action type has an English name, so the English editor never shows Korean
        Assert.All(ActionCatalog.All, a => Assert.False(string.IsNullOrWhiteSpace(a.NameEn)));
        Assert.All(ActionCatalog.All, a => Assert.False(string.IsNullOrWhiteSpace(a.CategoryEn)));
    }
}
