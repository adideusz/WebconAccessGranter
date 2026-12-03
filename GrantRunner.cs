using System.Collections.Concurrent;
using System.Text;

namespace WebconAccessGranter;

/// <summary>
/// Wspolna logika: autoryzacja + przetworzenie listy ID.
/// Uzywana przez GUI (MainForm). Raportuje postep przez IProgress.
/// </summary>
public static class GrantRunner
{
    public static async Task<(int ok, int fail, string reportPath)> RunAsync(
        AppConfig cfg,
        IReadOnlyList<int> ids,
        IProgress<string> log,
        CancellationToken ct = default)
    {
        using var client = new WebconClient(cfg);

        log.Report("Autoryzacja...");
        await client.AuthenticateAsync(ct);
        log.Report("Autoryzacja OK.");

        var mode = cfg.EffectiveChoiceMode;
        if (cfg.UpdateChoiceField)
            log.Report(mode switch
            {
                ChoiceMode.Overwrite => string.IsNullOrWhiteSpace(cfg.ChoiceValueId)
                    ? "Pole listy: CZYSZCZENIE (nadpisanie pusta wartoscia)."
                    : "Pole listy: NADPISANIE - pole bedzie zawierac tylko wskazana wartosc.",
                ChoiceMode.Remove => $"Pole listy: USUWANIE wartosci {DescribeValue(cfg)} - pozostale wartosci zostaja.",
                _ => "Pole listy: DOPISANIE - istniejace wartosci zostaja."
            });

        var results = new ConcurrentBag<ElementResult>();
        var parallelism = Math.Max(1, cfg.Parallelism);

        await Parallel.ForEachAsync(ids,
            new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = ct },
            async (id, c) =>
            {
                try
                {
                    // (A) Uprawnienia do elementu
                    if (cfg.GrantPrivilege)
                    {
                        var priv = new PrivilegesAddRequest
                        {
                            User = new UserRef
                            {
                                BpsId = cfg.TargetUserBpsId ?? "",
                                Name = cfg.TargetUserName ?? ""
                            },
                            Level = cfg.PrivilegeLevel
                        };
                        await client.AddElementPrivilegesAsync(id, priv, c);
                    }

                    // (B) Dopisanie / usuniecie / nadpisanie wartosci w polu listy
                    var note = "";
                    if (cfg.UpdateChoiceField)
                    {
                        var (values, changed, info) = await BuildNewFieldValueAsync(client, cfg, mode, id, c);
                        note = info;

                        if (changed)
                        {
                            var body = new PatchBody();
                            body.FormFields.Add(new FormFieldDto
                            {
                                Id = cfg.ChoiceFieldId,
                                Guid = string.IsNullOrWhiteSpace(cfg.ChoiceFieldGuid) ? null : cfg.ChoiceFieldGuid,
                                Value = values
                            });

                            await client.PatchElementAsync(id, body, cfg.PatchMode, c);
                        }
                    }

                    var okMsg = string.IsNullOrEmpty(note) ? "OK" : $"OK - {note}";
                    results.Add(new ElementResult(id, true, okMsg));
                    log.Report(string.IsNullOrEmpty(note) ? $"  [OK]   {id}" : $"  [OK]   {id}: {note}");
                }
                catch (Exception ex)
                {
                    var msg = ex.Message.Replace("\n", " ").Replace("\r", " ");
                    results.Add(new ElementResult(id, false, msg));
                    log.Report($"  [BLAD] {id}: {ex.Message.Split('\n')[0]}");
                }
            });

        var ok = results.Count(r => r.Ok);
        var fail = results.Count - ok;

        var reportDir = string.IsNullOrWhiteSpace(cfg.ReportDirectory)
            ? AppContext.BaseDirectory
            : cfg.ReportDirectory!;
        Directory.CreateDirectory(reportDir);

        var reportPath = Path.Combine(reportDir, $"wynik_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
        var sb = new StringBuilder("Id;Status;Komunikat\n");
        foreach (var r in results.OrderBy(r => r.Id))
            sb.AppendLine($"{r.Id};{(r.Ok ? "OK" : "BLAD")};\"{r.Message.Replace("\"", "'")}\"");
        File.WriteAllText(reportPath, sb.ToString(), Encoding.UTF8);

        log.Report($"\nGotowe. Sukces: {ok}, Bledy: {fail}.");
        log.Report($"Raport: {reportPath}");
        return (ok, fail, reportPath);
    }

    /// <summary>
    /// Wylicza nowa zawartosc pola dla danego elementu.
    /// changed = false oznacza, ze PATCH jest zbedny (np. wartosc juz jest / juz jej nie ma).
    /// </summary>
    private static async Task<(List<ChoiceItemDto> values, bool changed, string info)> BuildNewFieldValueAsync(
        WebconClient client, AppConfig cfg, ChoiceMode mode, int id, CancellationToken ct)
    {
        if (mode == ChoiceMode.Overwrite)
        {
            // Nadpisanie - GET niepotrzebny, PATCH i tak zastepuje cala zawartosc pola.
            // Pusta wartosc = wyczyszczenie pola.
            var values = string.IsNullOrWhiteSpace(cfg.ChoiceValueId)
                ? new List<ChoiceItemDto>()
                : new List<ChoiceItemDto> { new() { Id = cfg.ChoiceValueId, Name = cfg.ChoiceValueName ?? "" } };
            return (values, true, values.Count == 0 ? "pole wyczyszczone" : "pole nadpisane");
        }

        // Dopisanie i usuwanie - read-modify-write, zeby nie skasowac pozostalych pozycji.
        using var element = await client.GetElementAsync(id, ct);
        var found = WebconClient.TryReadFieldValues(element, cfg.ChoiceFieldGuid, cfg.ChoiceFieldId,
            out var current, out var unreadable);

        if (mode == ChoiceMode.Remove)
        {
            // Bez tych zabezpieczen PATCH moglby skasowac wartosci, ktorych nie umielismy odczytac.
            if (!found)
                throw new InvalidOperationException(
                    "Nie znaleziono pola w odpowiedzi GET elementu (sprawdz ID/GUID pola) - nic nie zmieniono.");
            if (unreadable > 0)
                throw new InvalidOperationException(
                    $"Pole zawiera {unreadable} pozycji bez \"id\" - nie da sie bezpiecznie usunac jednej wartosci, nic nie zmieniono.");

            var before = current.Count;
            current.RemoveAll(x => Matches(x, cfg));
            var removed = before - current.Count;

            return removed == 0
                ? (current, false, "brak tej wartosci w polu - bez zmian")
                : (current, true, $"usunieto {DescribeValue(cfg)}, pozostalo {current.Count} wartosci");
        }

        // Append
        if (current.Any(x => string.Equals(x.Id, cfg.ChoiceValueId, StringComparison.OrdinalIgnoreCase)))
            return (current, false, "wartosc juz jest w polu - bez zmian");

        if (!string.IsNullOrWhiteSpace(cfg.ChoiceValueId))
            current.Add(new ChoiceItemDto { Id = cfg.ChoiceValueId, Name = cfg.ChoiceValueName ?? "" });
        return (current, true, "");
    }

    /// <summary>
    /// Dopasowanie pozycji do usuniecia: po ID, a gdy ID nie podano - po nazwie.
    /// </summary>
    private static bool Matches(ChoiceItemDto item, AppConfig cfg)
    {
        if (!string.IsNullOrWhiteSpace(cfg.ChoiceValueId))
            return string.Equals(item.Id.Trim(), cfg.ChoiceValueId.Trim(), StringComparison.OrdinalIgnoreCase);

        return !string.IsNullOrWhiteSpace(cfg.ChoiceValueName)
               && string.Equals(item.Name.Trim(), cfg.ChoiceValueName.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string DescribeValue(AppConfig cfg)
    {
        var id = cfg.ChoiceValueId?.Trim() ?? "";
        var name = cfg.ChoiceValueName?.Trim() ?? "";
        if (id.Length > 0 && name.Length > 0) return $"\"{id}#{name}\"";
        return $"\"{(id.Length > 0 ? id : name)}\"";
    }
}
