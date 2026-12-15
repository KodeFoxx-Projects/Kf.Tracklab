using System.Collections.Generic;

namespace TrackLab;

/// <summary>One snapshot per edit, including an entire pointer drag.</summary>
public sealed class History
{
    private const int Capacity = 128;
    private readonly List<Circuit> _undo = new();
    private readonly List<Circuit> _redo = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Push(Circuit before)
    {
        _redo.Clear();
        if (_undo.Count == Capacity) _undo.RemoveAt(0);
        _undo.Add(before.Copy());
    }

    public Circuit Undo(Circuit current) => Move(current, _undo, _redo);
    public Circuit Redo(Circuit current) => Move(current, _redo, _undo);

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    private static Circuit Move(Circuit current, List<Circuit> from, List<Circuit> to)
    {
        if (from.Count == 0) return current;
        to.Add(current.Copy());
        var next = from[^1];
        from.RemoveAt(from.Count - 1);
        return next;
    }
}
