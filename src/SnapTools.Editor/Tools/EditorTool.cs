using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.UI.Input;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;
using Windows.System;

namespace SnapTools.Editor.Tools;

/// <summary>
/// Marco de herramientas (T2.5). Recibe el ratón en coordenadas de imagen, puede pintar una
/// vista previa y confirma su resultado como un paso del historial.
/// </summary>
internal abstract class EditorTool(EditorCanvas canvas, ToolKind kind)
{
    protected EditorCanvas Canvas { get; } = canvas;

    public ToolKind Kind { get; } = kind;

    protected EditorDocument Document => Canvas.Document;

    protected DocumentState State => Canvas.Document.State;

    protected ToolStyleSettings Style => Canvas.StyleFor(Kind);

    public virtual InputSystemCursorShape Cursor => InputSystemCursorShape.Cross;

    /// <summary>Objeto que se está dibujando (aún no está en el documento).</summary>
    public virtual Annotation? Preview => null;

    public virtual bool ShowsSelection => true;

    /// <summary>Si es true, el lienzo muestra la imagen entera y no solo la zona recortada.</summary>
    public virtual bool ShowsFullImage => false;

    public virtual void Activate() => Canvas.SetCursor(Cursor);

    public virtual void Deactivate() { }

    public virtual void OnPressed(Vector2 p, Modifiers mods) { }

    public virtual void OnMoved(Vector2 p, Modifiers mods, bool pressed) { }

    public virtual void OnReleased(Vector2 p, Modifiers mods) { }

    /// <summary>El botón se ha soltado o se ha perdido la captura del ratón.</summary>
    public virtual void OnPointerEnded() { }

    public virtual void OnDoubleClick(Vector2 p) { }

    /// <summary>El cursor ha salido del lienzo (sin botón pulsado).</summary>
    public virtual void OnPointerExited() { }

    public virtual bool OnKeyDown(VirtualKey key, Modifiers mods) => false;

    public virtual void OnViewChanged() { }

    /// <summary>Confirma lo que la herramienta tenga a medias (texto en edición) antes de copiar, guardar o cerrar.</summary>
    public virtual void CommitPending() { }

    /// <summary>El estilo de la herramienta ha cambiado en la barra de propiedades.</summary>
    public virtual void OnStyleChanged(ToolStyleSettings style) { }

    /// <summary>Pinta en coordenadas de imagen, encima de la escena.</summary>
    public virtual void DrawDocument(CanvasDrawingSession ds) { }

    /// <summary>Pinta en coordenadas de pantalla (DIPs): tiradores, rectángulos de selección.</summary>
    public virtual void DrawScreen(CanvasDrawingSession ds) { }
}
