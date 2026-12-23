namespace ExploreMac.App.Models;

/// <summary>一覧の選択状態。番号は表示順。</summary>
internal sealed class Selection
{
    private bool[] _flags = [];
    public int Count { get; private set; }
    /// <summary>キー操作の起点になる項目。無ければ -1。</summary>
    public int Focus { get; private set; } = -1;
    private int _anchor = -1;

    public event Action? Changed;

    public bool this[int index] => (uint)index < (uint)_flags.Length && _flags[index];

    public IEnumerable<int> Indices
    {
        get { for (var i = 0; i < _flags.Length; i++) if (_flags[i]) yield return i; }
    }

    /// <summary>選ばれた項目に順に行う。件数が多いときに <see cref="Indices"/> より速い。</summary>
    public void Each(Action<int> visit)
    {
        var flags = _flags;
        if (Count > 0) for (var i = 0; i < flags.Length; i++) if (flags[i]) visit(i);
    }

    public void Reset(int length, IEnumerable<int>? selected = null, int focus = -1)
    {
        _flags = new bool[length];
        Count = 0;
        if (selected is not null)
            foreach (var i in selected)
                if ((uint)i < (uint)length && !_flags[i]) { _flags[i] = true; Count++; }
        Focus = _anchor = focus < length ? focus : -1;
        Changed?.Invoke();
    }

    public void Only(int index) => Reset(_flags.Length, [index], index);
    public void Clear() => Reset(_flags.Length, null, Focus);

    public void All()
    {
        Array.Fill(_flags, true);
        Count = _flags.Length;
        Changed?.Invoke();
    }

    public void Invert()
    {
        for (var i = 0; i < _flags.Length; i++) _flags[i] = !_flags[i];
        Count = _flags.Length - Count;
        Changed?.Invoke();
    }

    public void Toggle(int index)
    {
        _flags[index] = !_flags[index];
        Count += _flags[index] ? 1 : -1;
        Focus = _anchor = index;
        Changed?.Invoke();
    }

    /// <summary>起点から指定の項目までを選ぶ。</summary>
    public void Extend(int index)
    {
        var anchor = _anchor < 0 ? index : _anchor;
        Array.Clear(_flags);
        Count = 0;
        for (var i = Math.Min(anchor, index); i <= Math.Max(anchor, index); i++) { _flags[i] = true; Count++; }
        Focus = index;
        _anchor = anchor;
        Changed?.Invoke();
    }

    /// <summary>囲み選択の結果を反映する。</summary>
    public void Set(IEnumerable<int> selected)
    {
        Array.Clear(_flags);
        Count = 0;
        foreach (var i in selected)
            if (!_flags[i]) { _flags[i] = true; Count++; }
        Changed?.Invoke();
    }
}
