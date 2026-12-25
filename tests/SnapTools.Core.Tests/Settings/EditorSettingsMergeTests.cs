using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;

namespace SnapTools.Core.Tests.Settings;

/// <summary>Al cerrarse, un editor guarda lo que ha cambiado él y no lo que leyó al abrirse.</summary>
public class EditorSettingsMergeTests
{
    [Fact]
    public void Only_what_this_editor_changed_is_written()
    {
        var opened = new EditorSettings { RecentColors = ["#111111", "#222222", "#333333"] };
        opened.StyleFor(ToolKind.Pen).Width = 7;
        var mine = opened.Clone();
        mine.StyleFor(ToolKind.Arrow).Width = 12;
        mine.StyleFor(ToolKind.Text); // solo consultarlo no es cambiarlo
        mine.AddRecentColor(ArgbColor.Parse("#333333", default));
        mine.AddRecentColor(ArgbColor.Parse("#AAAAAA", default));

        // Mientras tanto, otra ventana.
        var saved = opened.Clone();
        saved.StyleFor(ToolKind.Pen).Width = 20;
        saved.LastTool = ToolKind.Counter;
        saved.AddRecentColor(ArgbColor.Parse("#BBBBBB", default));
        saved.Presentation.ApplyByDefault = true;

        saved.MergeChanges(opened, mine);

        saved.Tools[ToolKind.Arrow].Width.ShouldBe(12);
        saved.Tools[ToolKind.Pen].Width.ShouldBe(20);
        saved.Tools.ShouldNotContainKey(ToolKind.Text);
        saved.LastTool.ShouldBe(ToolKind.Counter);
        saved.Presentation.ApplyByDefault.ShouldBeTrue();
        saved.RecentColors.ShouldBe(["#AAAAAA", "#333333", "#BBBBBB", "#111111", "#222222"]);
    }

    [Fact]
    public void Frame_values_and_apply_by_default_are_merged_separately()
    {
        var opened = new EditorSettings();
        var mine = opened.Clone();
        mine.Presentation.BorderWidth = 9;
        var saved = opened.Clone();
        saved.Presentation.ApplyByDefault = true;
        saved.MergeChanges(opened, mine);
        saved.Presentation.ShouldBe(new PresentationSettings { BorderWidth = 9, ApplyByDefault = true });
    }

    [Fact]
    public void A_copy_is_independent()
    {
        var original = new EditorSettings();
        original.StyleFor(ToolKind.Pen);
        var copy = original.Clone();
        copy.StyleFor(ToolKind.Pen).Width = 50;
        copy.Presentation.BorderWidth = 50;
        copy.AddRecentColor(ArgbColor.Red);
        original.Tools[ToolKind.Pen].Width.ShouldBe(4);
        original.Presentation.BorderWidth.ShouldBe(4);
        original.RecentColors.ShouldBeEmpty();
    }

    /// <summary>El panel de borde y sombra parte de una copia: abrirlo no cambia lo recordado.</summary>
    [Fact]
    public void The_frame_panel_shows_the_document_without_touching_what_is_remembered()
    {
        var remembered = new PresentationSettings { BorderWidth = 6, ApplyByDefault = true };
        var none = remembered.With(Presentation.None);
        (none.Border, none.Corners, none.Shadow).ShouldBe((false, false, false));
        none.BorderWidth.ShouldBe(6);
        remembered.ShouldBe(new PresentationSettings { BorderWidth = 6, ApplyByDefault = true });

        var shown = remembered.With(Presentation.None with { BorderWidth = 3, BorderColor = ArgbColor.Red });
        shown.ToPresentation().ShouldBe(Presentation.None with { BorderWidth = 3, BorderColor = ArgbColor.Red, ShadowColor = shown.ToPresentation().ShadowColor });
    }
}
