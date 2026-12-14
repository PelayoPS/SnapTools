using System.Reflection;
using SnapTools.Core.Localization;
using SnapTools.Core.Tests.Diagnostics;
using Shouldly;
using Xunit;

namespace SnapTools.Core.Tests.Localization;

/// <summary>Estado global (idioma): no se ejecuta en paralelo con otros tests que lo toquen.</summary>
[Collection(GlobalStateCollection.Name)]
public sealed class StringsTests
{
    private static IEnumerable<(string Name, string Value)> ReadAll()
    {
        foreach (var p in typeof(Strings).GetProperties(BindingFlags.Public | BindingFlags.Static))
        {
            if (p.PropertyType == typeof(string)) yield return (p.Name, (string)p.GetValue(null)!);
        }
        foreach (var m in typeof(Strings).GetMethods(BindingFlags.Public | BindingFlags.Static))
        {
            if (m.ReturnType != typeof(string) || m.IsSpecialName) continue;
            var args = m.GetParameters().Select(p => p.ParameterType == typeof(string) ? (object)"x" : Activator.CreateInstance(p.ParameterType)!).ToArray();
            yield return (m.Name, (string)m.Invoke(null, args)!);
        }
    }

    [Fact]
    public void Every_string_exists_in_both_languages_and_they_differ_where_expected()
    {
        try
        {
            Strings.SetLanguage("en");
            var en = ReadAll().ToDictionary(x => x.Name, x => x.Value);
            Strings.SetLanguage("es");
            var es = ReadAll().ToDictionary(x => x.Name, x => x.Value);

            en.Count.ShouldBeGreaterThan(50);
            es.Keys.ShouldBe(en.Keys, ignoreOrder: true);
            foreach (var (name, value) in en)
            {
                value.ShouldNotBeNullOrWhiteSpace(name);
                es[name].ShouldNotBeNullOrWhiteSpace(name);
            }
            // La mayoría de los textos deben estar traducidos (algunos, como "Zoom", coinciden).
            en.Count(kv => kv.Value != es[kv.Key]).ShouldBeGreaterThan(en.Count * 3 / 4);
        }
        finally
        {
            Strings.SetLanguage("system");
        }
    }

    [Fact]
    public void Language_switch_changes_text()
    {
        try
        {
            Strings.SetLanguage("es");
            Strings.CaptureRegion.ShouldBe("Capturar región");
            Strings.SetLanguage("en");
            Strings.CaptureRegion.ShouldBe("Capture region");
        }
        finally
        {
            Strings.SetLanguage("system");
        }
    }
}
