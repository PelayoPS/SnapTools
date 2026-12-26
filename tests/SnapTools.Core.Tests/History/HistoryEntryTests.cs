using Shouldly;
using SnapTools.Core.History;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Core.Tests.Diagnostics;

namespace SnapTools.Core.Tests.History;

[Collection(GlobalStateCollection.Name)] // el título de reserva depende del idioma global
public class HistoryEntryTests
{
    private static HistoryEntry Entry(int minute, long bytes, string? app = "notepad", string? title = "Notas") =>
        new($"id{minute:00}", new DateTime(2026, 12, 17, 10, minute, 0), CaptureKind.Window, app, title, 800, 600, bytes);

    [Fact]
    public void Search_matches_app_title_date_and_size_with_all_words()
    {
        var e = Entry(5, 100, "chrome", "Informe trimestral");
        e.Matches(null).ShouldBeTrue();
        e.Matches("CHROME").ShouldBeTrue();
        e.Matches("informe chrome").ShouldBeTrue();
        e.Matches("2026-12-17").ShouldBeTrue();
        e.Matches("800x600").ShouldBeTrue();
        e.Matches("informe excel").ShouldBeFalse();
    }

    [Fact]
    public void Search_matches_the_caption_of_captures_without_a_window()
    {
        try
        {
            Strings.SetLanguage("es");
            var screen = Entry(1, 1, app: null, title: null) with { Kind = CaptureKind.Screen };
            screen.Matches("pantalla completa").ShouldBeTrue();
            screen.Matches("región").ShouldBeFalse();
            (Entry(1, 1, "chrome", "Informe") with { Kind = CaptureKind.Screen }).Matches("pantalla").ShouldBeFalse("en la tarjeta no se ve");
        }
        finally
        {
            Strings.SetLanguage("system");
        }
    }

    [Fact]
    public void Limits_keep_the_newest_by_count_and_size()
    {
        var entries = Enumerable.Range(0, 10).Select(i => Entry(i, 100)).ToList();
        HistoryEntry.SelectForRemoval(entries, maxItems: 4, maxBytes: long.MaxValue).Select(e => e.Id)
            .ShouldBe(["id05", "id04", "id03", "id02", "id01", "id00"], ignoreOrder: true);
        HistoryEntry.SelectForRemoval(entries, maxItems: 100, maxBytes: 350).Count.ShouldBe(7);
        // Una sola captura más grande que el límite se conserva (siempre queda la última).
        HistoryEntry.SelectForRemoval([Entry(1, 5000)], 10, 100).ShouldBeEmpty();
    }

    [Fact]
    public void Ids_sort_by_time_and_caption_falls_back()
    {
        var a = HistoryEntry.NewId(new DateTime(2026, 1, 1, 9, 0, 0));
        var b = HistoryEntry.NewId(new DateTime(2026, 1, 1, 9, 0, 1));
        string.CompareOrdinal(a, b).ShouldBeLessThan(0);
        Entry(1, 1, app: "x", title: "").Caption.ShouldBe("x");
        try
        {
            Strings.SetLanguage("en");
            Entry(1, 1, app: null, title: null).Caption.ShouldBe("Window");
            Strings.SetLanguage("es");
            Entry(1, 1, app: null, title: null).Caption.ShouldBe("Ventana");
        }
        finally
        {
            Strings.SetLanguage("system");
        }
    }
}
