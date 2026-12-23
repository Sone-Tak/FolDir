namespace FolDir.Core;

public sealed class NavigationHistory
{
    private readonly List<string> _paths = [];
    private int _index = -1;

    public bool CanGoBack => _index > 0;
    public bool CanGoForward => _index < _paths.Count - 1;

    public void Push(string path)
    {
        if (_index >= 0 && string.Equals(_paths[_index], path, StringComparison.OrdinalIgnoreCase)) return;
        _paths.RemoveRange(_index + 1, _paths.Count - _index - 1);
        _paths.Add(path);
        _index++;
    }

    public string GoBack() => _paths[--_index];
    public string GoForward() => _paths[++_index];
}
