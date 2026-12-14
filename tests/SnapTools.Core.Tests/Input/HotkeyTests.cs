using Shouldly;
using SnapTools.Core.Input;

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
