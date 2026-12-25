using System.Text.Json;
using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;

namespace SnapTools.Core.Tests.Document;

public class ColorAndSettingsTests
{
    [Theory]
    [InlineData("#FF0000", 255, 255, 0, 0)]
    [InlineData("80112233", 0x80, 0x11, 0x22, 0x33)]
    [InlineData("#abc", 255, 0xAA, 0xBB, 0xCC)]
    public void Parse_colores(string text, int a, int r, int g, int b)
    {
        ArgbColor.TryParse(text, out var c).ShouldBeTrue();
        c.ShouldBe(new ArgbColor((byte)a, (byte)r, (byte)g, (byte)b));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("zzzzzz")]
    public void Parse_invalido(string? text)
    {
        ArgbColor.TryParse(text, out _).ShouldBeFalse();
        ArgbColor.Parse(text ?? "", ArgbColor.Black).ShouldBe(ArgbColor.Black);
    }

    [Fact]
    public void ToString_y_conversiones()
    {
        ArgbColor.FromRgb(1, 2, 3).ToString().ShouldBe("#010203");
        new ArgbColor(0x10, 1, 2, 3).ToString().ShouldBe("#10010203");
        ArgbColor.FromBgra(0xFF112233).ShouldBe(ArgbColor.FromRgb(0x11, 0x22, 0x33));
        ArgbColor.White.WithAlpha(0).A.ShouldBe((byte)0);
    }

    [Fact]
    public void Colores_recientes_sin_duplicados_y_limitados()
    {
        var s = new EditorSettings();
        for (int i = 0; i < 12; i++) s.AddRecentColor(ArgbColor.FromRgb((byte)i, 0, 0));
        s.AddRecentColor(ArgbColor.FromRgb(5, 0, 0));
        s.RecentColors.Count.ShouldBe(EditorSettings.MaxRecentColors);
        s.RecentColors[0].ShouldBe("#050000");
        s.RecentColors.Count(c => c == "#050000").ShouldBe(1);
    }

    [Fact]
    public void Estilos_por_herramienta_con_valores_por_defecto()
    {
        var s = new EditorSettings();
        s.StyleFor(ToolKind.Highlighter).Opacity.ShouldBe(0.5f);
        s.StyleFor(ToolKind.Highlighter).Width = 30;
        s.StyleFor(ToolKind.Highlighter).Width.ShouldBe(30);
        s.Tools.Count.ShouldBe(1);
    }

    [Fact]
    public void Normalize_corrige_valores_invalidos()
    {
        var s = new AppSettings
        {
            Theme = "rosa",
            Editor = new EditorSettings
            {
                LastTool = ToolKind.Eyedropper,
                RecentColors = ["#FF0000", "no-es-color"],
                Tools = { [ToolKind.Pen] = new ToolStyleSettings { Width = 500, Opacity = 0, Color = "x", FontFamily = " " } },
            },
        }.Normalize();
        s.Theme.ShouldBe("system");
        s.Editor.LastTool.ShouldBe(ToolKind.Arrow);
        s.Editor.RecentColors.ShouldBe(["#FF0000"]);
        var pen = s.Editor.Tools[ToolKind.Pen];
        pen.Width.ShouldBe(100);
        pen.Opacity.ShouldBe(0.05f);
        pen.Color.ShouldBe("#E81123");
        pen.FontFamily.ShouldBe("Segoe UI");
    }

    [Fact]
    public void Los_ajustes_del_editor_sobreviven_al_json()
    {
        var s = new AppSettings { Theme = "dark" };
        s.Editor.StyleFor(ToolKind.Arrow).Arrow = ArrowStyle.Double;
        s.Editor.AddRecentColor(ArgbColor.Yellow);
        var json = JsonSerializer.Serialize(s, SettingsJsonContext.Default.AppSettings);
        json.ShouldContain("\"arrow\": \"Double\"");
        var back = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings)!.Normalize();
        back.Theme.ShouldBe("dark");
        back.Editor.Tools[ToolKind.Arrow].Arrow.ShouldBe(ArrowStyle.Double);
        back.Editor.RecentColors.ShouldBe(["#FFE600"]);

        var clone = back.Editor.Tools[ToolKind.Arrow] with { };
        clone.Width = 99;
        back.Editor.Tools[ToolKind.Arrow].Width.ShouldNotBe(99);
    }
}
