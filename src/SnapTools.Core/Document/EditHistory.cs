namespace SnapTools.Core.Document;

/// <summary>
/// Deshacer/rehacer ilimitado (UI-01) guardando estados inmutables. Como los estados comparten
/// los objetos que no cambian, cada paso cuesta solo lo que se ha modificado.
/// Las ediciones continuas (arrastrar, mover con flechas) pasan una <c>mergeKey</c> y se fusionan
/// en un único paso. Si el historial supera <see cref="MemoryLimitBytes"/> se descartan los pasos más antiguos.
/// </summary>
public sealed class EditHistory(DocumentState initial)
{
    private sealed record Entry(DocumentState State, string Label, string? MergeKey, long Cost);

    private readonly LinkedList<Entry> _undo = new();
    private readonly Stack<Entry> _redo = new();
    private long _undoBytes;

    public long MemoryLimitBytes { get; init; } = 256L * 1024 * 1024;

    public DocumentState Current { get; private set; } = initial;

    /// <summary>Se incrementa con cada cambio; sirve para saber si hay cambios sin guardar.</summary>
    public int Version { get; private set; }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string? UndoLabel => _undo.Last?.Value.Label;
    public string? RedoLabel => _redo.TryPeek(out var e) ? e.Label : null;
    public int UndoCount => _undo.Count;
    public long UndoBytes => _undoBytes;

    public event Action? Changed;

    /// <summary>Aplica un nuevo estado como paso deshacible.</summary>
    public void Apply(DocumentState next, string label, string? mergeKey = null)
    {
        if (ReferenceEquals(next, Current)) return;

        bool merge = mergeKey is not null && _redo.Count == 0 && _undo.Last?.Value.MergeKey == mergeKey;
        if (!merge)
        {
            long cost = EstimateCost(Current, next);
            _undo.AddLast(new Entry(Current, label, mergeKey, cost));
            _undoBytes += cost;
            Trim();
        }
        _redo.Clear();
        Current = next;
        Version++;
        Changed?.Invoke();
    }

    /// <summary>Corta la fusión: el siguiente <see cref="Apply"/> con la misma clave será un paso nuevo.</summary>
    public void EndMerge()
    {
        if (_undo.Last is { } last && last.Value.MergeKey is not null)
        {
            last.Value = last.Value with { MergeKey = null };
        }
    }

    public bool Undo()
    {
        if (_undo.Last is not { } node) return false;
        _undo.RemoveLast();
        _undoBytes -= node.Value.Cost;
        _redo.Push(node.Value with { State = Current, MergeKey = null });
        Current = node.Value.State;
        Version++;
        Changed?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (!_redo.TryPop(out var entry)) return false;
        _undo.AddLast(new Entry(Current, entry.Label, null, entry.Cost));
        _undoBytes += entry.Cost;
        Current = entry.State;
        Version++;
        Changed?.Invoke();
        return true;
    }

    private void Trim()
    {
        while (_undoBytes > MemoryLimitBytes && _undo.Count > 1)
        {
            _undoBytes -= _undo.First!.Value.Cost;
            _undo.RemoveFirst();
        }
    }

    /// <summary>Coste de un paso: los objetos que cambian entre los dos estados (por referencia).</summary>
    internal static long EstimateCost(DocumentState before, DocumentState after)
    {
        long cost = 64;
        if (!ReferenceEquals(before.Image, after.Image)) cost += after.Image?.Data.Length ?? 0;
        var previous = new Dictionary<int, Annotation>(before.Objects.Count);
        foreach (var o in before.Objects) previous[o.Id] = o;
        foreach (var o in after.Objects)
        {
            if (!previous.TryGetValue(o.Id, out var old) || !ReferenceEquals(old, o)) cost += o.EstimatedBytes;
        }
        return cost;
    }
}
