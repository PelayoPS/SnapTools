using Shouldly;
using SnapTools.Core.Input;
using SnapTools.Core.Localization;
using SnapTools.Core.Tests.Diagnostics;

namespace SnapTools.Core.Tests.Input;

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Shift+S", KeyModifiers.Control | KeyModifiers.Shift, 'S')]
    [InlineData("PrintScreen", KeyModifiers.None, 0x2C)]
    [InlineData("alt + prtsc", KeyModifiers.Alt, 0x2C)]
    [InlineData("Win+Shift+F12", KeyModifiers.Win | KeyModifiers.Shift, 0x7B)]
    [InlineData("Ctrl+1", KeyModifiers.Control, '1')]
    [InlineData("Ctrl+Impr Pant", KeyModifiers.Control, 0x2C)]
    public void Parse_reconoce_combinaciones(string text, KeyModifiers mods, int key)
    {
        Hotkey.TryParse(text, out var hk).ShouldBeTrue();
        hk.ShouldBe(new Hotkey(mods, key));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+Nope")]
    public void Parse_rechaza_textos_no_validos(string text) => Hotkey.TryParse(text, out _).ShouldBeFalse();

    [Theory]
    [InlineData("Ctrl+Shift+S")]
    [InlineData("Alt+PrintScreen")]
    [InlineData("Ctrl+Alt+Shift+Win+F5")]
    public void ToString_es_estable_y_reversible(string text)
    {
        var hk = Hotkey.Parse(text);
        hk.ToString().ShouldBe(text);
        Hotkey.Parse(hk.ToString()).ShouldBe(hk);
    }

    [Fact]
    public void ToString_ordena_modificadores_de_forma_canonica() =>
        Hotkey.Parse("shift+ctrl+s").ToString().ShouldBe("Ctrl+Shift+S");
}

/// <summary>Usa el idioma global: no se ejecuta en paralelo con otros tests que lo cambien.</summary>
[Collection(GlobalStateCollection.Name)]
public class HotkeyDisplayTests
{
    [Theory]
    [InlineData("Ctrl+Shift+S", "Ctrl+Mayús+S", "Ctrl+Shift+S")]
    [InlineData("PrintScreen", "Impr Pant", "Print Screen")]
    [InlineData("Alt+PageDown", "Alt+Av Pág", "Alt+Page Down")]
    [InlineData("Ctrl+NumPad3", "Ctrl+Núm 3", "Ctrl+Num 3")]
    [InlineData("Win+F5", "Win+F5", "Win+F5")]
    public void Se_muestra_en_el_idioma_de_la_interfaz(string text, string spanish, string english)
    {
        try
        {
            var hk = Hotkey.Parse(text);
            Strings.SetLanguage("es");
            hk.ToDisplayString().ShouldBe(spanish);
            Strings.SetLanguage("en");
            hk.ToDisplayString().ShouldBe(english);
            hk.ToString().ShouldBe(text); // lo que se guarda no depende del idioma
        }
        finally
        {
            Strings.SetLanguage("system");
        }
    }

    [Theory]
    [InlineData("PrintScreen", true)]
    [InlineData("Shift+PrintScreen", true)]
    [InlineData("F9", true)]
    [InlineData("Ctrl+A", true)]
    [InlineData("Win+Space", true)]
    [InlineData("A", false)]          // no se podría volver a escribir la «a»
    [InlineData("Shift+7", false)]    // ni la «/»
    [InlineData("Enter", false)]
    public void Un_atajo_global_no_puede_robar_teclas_de_escribir(string text, bool usable) =>
        Hotkey.Parse(text).IsUsableAsGlobal.ShouldBe(usable);

    [Fact]
    public void Una_tecla_desconocida_no_se_puede_usar() =>
        new Hotkey(KeyModifiers.Control, 0xFF).IsUsableAsGlobal.ShouldBeFalse(); // no se podría releer de settings.json
}
