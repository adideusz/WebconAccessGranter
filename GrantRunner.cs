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

        if (cfg.UpdateChoiceField)
            log.Report(cfg.OverwriteChoiceField
                ? (string.IsNullOrWhiteSpace(cfg.ChoiceValueId)
                    ? "Pole listy: CZYSZCZENIE (nadpisanie pusta wartoscia)."
                    : "Pole listy: NADPISANIE - pole bedzie zawierac tylko wskazana wartosc.")
                : "Pole listy: DOPISANIE - istniejace wartosci zostaja.");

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

                    // (B) Dopisanie lub nadpisanie wartosci w polu listy
                    if (cfg.UpdateChoiceField)
                    {
                        List<ChoiceItemDto> current;

                        if (cfg.OverwriteChoiceField)
                        {
                            // Nadpisanie - GET niepotrzebny, PATCH i tak zastepuje cala zawartosc pola.
                            // Pusta wartosc = wyczyszczenie pola.
                            current = string.IsNullOrWhiteSpace(cfg.ChoiceValueId)
                                ? new List<ChoiceItemDto>()
                                : new List<ChoiceItemDto>
                                {
                                    new() { Id = cfg.ChoiceValueId, Name = cfg.ChoiceValueName ?? "" }
                                };
                        }
                        else
                        {
                            // Dopisanie - read-modify-write, zeby nie skasowac istniejacych pozycji.
                            using var element = await client.GetElementAsync(id, c);
                            current = WebconClient.ReadCurrentFieldValues(element, cfg.ChoiceFieldGuid, cfg.ChoiceFieldId);

                            var already = current.Any(x =>
                                string.Equals(x.Id, cfg.ChoiceValueId, StringComparison.OrdinalIgnoreCase));

                            if (!already && !string.IsNullOrWhiteSpace(cfg.ChoiceValueId))
                                current.Add(new ChoiceItemDto { Id = cfg.ChoiceValueId, Name = cfg.ChoiceValueName ?? "" });
                        }

                        var body = new PatchBody();
                        body.FormFields.Add(new FormFieldDto
                        {
                            Id = cfg.ChoiceFieldId,
                            Guid = string.IsNullOrWhiteSpace(cfg.ChoiceFieldGuid) ? null : cfg.ChoiceFieldGuid,
                            Value = current
                        });

                        await client.PatchElementAsync(id, body, cfg.PatchMode, c);
                    }

                    results.Add(new ElementResult(id, true, "OK"));
                    log.Report($"  [OK]   {id}");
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
}
