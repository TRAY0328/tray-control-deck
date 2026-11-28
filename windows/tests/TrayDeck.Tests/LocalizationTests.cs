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
        // v1.5.0: ProfileValidator reads its messages from the catalogue through Loc (not the legacy L10n table).
        var before = TrayDeck.Core.I18n.Loc.Lang;
        try
        {
            TrayDeck.Core.I18n.Loc.Set("en");
            var p = new Profile { SchemaVersion = 99 };
            var issues = ProfileValidator.Validate(p);
            Assert.Contains(issues, i => i.Message == "Unsupported schema version");

            TrayDeck.Core.I18n.Loc.Set("ko");
            var koIssues = ProfileValidator.Validate(p);
            Assert.Contains(koIssues, i => i.Message == "지원하지 않는 스키마 버전");
        }
        finally { TrayDeck.Core.I18n.Loc.Lang = before; }
    }

    [Fact] public void ActionCatalogIsTranslatedInEveryLanguage()
    {
        // v1.5.0: action names and category labels moved from ActionTypeInfo.NameEn/CategoryEn into the
        // shared catalogue (i18n/*.json) as action.<type>.name and action.cat.<key>.
        Assert.Equal("프로그램 실행", TrayDeck.Core.I18n.I18nCatalog.Get("ko", "action.app.launch.name"));
        Assert.Equal("Launch app", TrayDeck.Core.I18n.I18nCatalog.Get("en", "action.app.launch.name"));
        Assert.Equal("App", TrayDeck.Core.I18n.I18nCatalog.Get("en", "action.cat.app"));

        // every action type and category has a name in all four languages, so no editor shows a raw key
        foreach (var a in ActionCatalog.All)
        {
            foreach (var key in new[] { "action." + a.Type + ".name", "action.cat." + a.CategoryKey })
            {
                foreach (var lang in TrayDeck.Core.I18n.I18nCatalog.Languages)
                {
                    var v = TrayDeck.Core.I18n.I18nCatalog.Get(lang, key);
                    Assert.False(string.IsNullOrWhiteSpace(v), $"{lang} is missing {key}");
                }
            }
        }
    }
}
