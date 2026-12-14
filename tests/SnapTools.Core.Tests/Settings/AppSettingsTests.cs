using System.Text.Json;
using Shouldly;
using SnapTools.Core.Settings;

namespace SnapTools.Core.Tests.Settings;

public class AppSettingsTests
{
    [Fact]
    public void Ida_y_vuelta_por_JSON_conserva_los_valores()
    {
        var s = new AppSettings { AfterCapture = AfterCaptureAction.CopyAndSave, TimerSeconds = 5, SaveFolder = @"D:\Capturas" };
        var json = JsonSerializer.Serialize(s, SettingsJsonContext.Default.AppSettings);
        var back = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings)!.Normalize();

        back.AfterCapture.ShouldBe(AfterCaptureAction.CopyAndSave);
        back.TimerSeconds.ShouldBe(5);
        back.SaveFolder.ShouldBe(@"D:\Capturas");
        back.Hotkeys[HotkeyAction.CaptureRegion].ShouldBe(["PrintScreen", "Ctrl+Shift+S"]);
    }

    [Fact]
    public void Los_enums_se_guardan_como_texto_legible()
    {
        var json = JsonSerializer.Serialize(new AppSettings(), SettingsJsonContext.Default.AppSettings);
        json.ShouldContain("\"afterCapture\": \"OpenEditor\"");
        json.ShouldContain("\"CaptureRegion\"");
    }

    [Fact]
    public void Un_archivo_antiguo_e_incompleto_se_completa_con_valores_por_defecto()
    {
        const string old = """
            {
              // comentario permitido
              "timerSeconds": 500,
              "hotkeys": { "CaptureRegion": ["Ctrl+Alt+R"] },
            }
            """;
        var s = JsonSerializer.Deserialize(old, SettingsJsonContext.Default.AppSettings)!.Normalize();

        s.TimerSeconds.ShouldBe(60); // limitado al rango válido
        s.Hotkeys[HotkeyAction.CaptureRegion].ShouldBe(["Ctrl+Alt+R"]); // se respeta lo del usuario
        s.Hotkeys[HotkeyAction.CaptureWindow].ShouldBe(["Alt+PrintScreen"]); // se añade lo que falta
        s.SchemaVersion.ShouldBe(AppSettings.CurrentSchemaVersion);
    }
}
