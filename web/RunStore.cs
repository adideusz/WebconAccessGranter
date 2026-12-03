using System.Collections.Concurrent;

namespace WebconAccessGranter.Web;

/// <summary>
/// Stan pojedynczego przebiegu. Log zbieramy w pamieci, przegladarka dociaga
/// go przyrostowo (od indeksu), wiec dziala tak samo jak okno WinForms na zywo.
/// </summary>
public sealed class RunState
{
    private readonly List<string> _lines = new();
    private readonly object _gate = new();

    public required string Id { get; init; }
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.Now;
    public int Total { get; init; }

    public CancellationTokenSource Cancellation { get; } = new();

    // Ustawiane raz, na koncu przebiegu. Zapis Finished (volatile) jest bariera
    // release - poller widzi juz ustalone Ok/Fail/ReportPath.
    public int Ok;
    public int Fail;
    public string? ReportPath;
    public string? Error;
    public volatile bool Finished;

    public void Append(string text)
    {
        // GrantRunner potrafi wyslac "\nGotowe..." - rozbijamy, zeby log nie sklejal linii.
        var parts = text.Replace("\r\n", "\n").Split('\n');
        lock (_gate)
            _lines.AddRange(parts);
    }

    public List<string> LinesFrom(int index)
    {
        lock (_gate)
        {
            if (index < 0) index = 0;
            if (index >= _lines.Count) return new List<string>();
            return _lines.GetRange(index, _lines.Count - index);
        }
    }

    public int LineCount
    {
        get { lock (_gate) return _lines.Count; }
    }
}

/// <summary>Rejestr przebiegow w pamieci procesu (narzedzie jednoosobowe - to wystarcza).</summary>
public sealed class RunStore
{
    private const int KeepFinished = 20;
    private readonly ConcurrentDictionary<string, RunState> _runs = new();

    public RunState Create(int total)
    {
        var state = new RunState { Id = Guid.NewGuid().ToString("N"), Total = total };
        _runs[state.Id] = state;
        Prune();
        return state;
    }

    public RunState? Get(string id) => _runs.TryGetValue(id, out var s) ? s : null;

    private void Prune()
    {
        var stale = _runs.Values
            .Where(r => r.Finished)
            .OrderByDescending(r => r.StartedAt)
            .Skip(KeepFinished)
            .ToList();

        foreach (var r in stale)
            _runs.TryRemove(r.Id, out _);
    }
}
