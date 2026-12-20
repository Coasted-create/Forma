namespace Forma;

internal sealed record EditStep(string Label, DateTime Utc, string Data);

/// <summary>One checkpoint per gesture, including mode-spanning edits. Snapshots contain no actor pointers or IPC IDs.</summary>
internal sealed class UndoRedoService
{
    private readonly List<EditStep> _past = [], _future = [];
    public IReadOnlyList<EditStep> Past => _past;
    public bool CanRedo => _future.Count > 0;
    public bool CanUndo => _past.Count > 0;
    private EditStep? _gesture;

    public void Clear()
    {
        _past.Clear();
        _future.Clear();
        _gesture = null;
    }
    public void Push(string data, string label)
    {
        Commit(data);
        if (_past.Count > 0 && _past[^1].Data == data) _past.RemoveAt(_past.Count - 1);
        _past.Add(new(label, DateTime.UtcNow, data));
        Trim();
        _future.Clear();
    }
    public void Begin(string data, string label)
    {
        if (_gesture == null) _gesture = new(label, DateTime.UtcNow, data);
    }
    public bool InGesture => _gesture != null;
    public string? Cancel()
    {
        var saved = _gesture;
        _gesture = null;
        return saved?.Data;
    }
    public void Commit(string data)
    {
        var saved = _gesture;
        _gesture = null;
        if (saved == null || saved.Data == data) return;
        _past.Add(saved);
        _future.Clear();
        Trim();
    }
    private void Trim()
    {
        var budget = 0L;
        for (var i = _past.Count - 1; i >= 0; i--)
        {
            budget += _past[i].Data.Length;
            if (_past.Count - i > 100 || budget > 8 * 1024 * 1024 && i < _past.Count - 1)
            {
                _past.RemoveRange(0, i + 1);
                break;
            }
        }
    }
    public string Undo(string current, int count = 1)
    {
        Commit(current);
        while (count-- > 0 && _past.Count > 0) current = Swap(_past, _future, current);
        return current;
    }
    public string Redo(string current)
    {
        Commit(current);
        return Swap(_future, _past, current);
    }
    private static string Swap(List<EditStep> from, List<EditStep> to, string current)
    {
        if (from.Count == 0) return current;
        var entry = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(entry with { Data = current });
        return entry.Data;
    }
}
