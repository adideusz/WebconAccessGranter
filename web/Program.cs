using WebconAccessGranter;
using WebconAccessGranter.Web;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<RunStore>();

// Dodatkowe zrodlo konfiguracji: podkatalog config/.
// Montujemy do kontenera KATALOG, nie pojedynczy plik - bind-mount nieistniejacego
// pliku tworzy na hoscie katalog o tej nazwie i aplikacja startuje bez ustawien.
// AddEnvironmentVariables na koncu, zeby zmienne z docker-compose nadal wygrywaly.
builder.Configuration
    .AddJsonFile(Path.Combine(builder.Environment.ContentRootPath, "config", "appsettings.json"),
                 optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

// Domyslnie tylko localhost - w appsettings.json siedzi ClientSecret, wiec
// nie wystawiamy tego na siec bez swiadomej decyzji. W kontenerze Dockerfile
// ustawia ASPNETCORE_URLS=http://0.0.0.0:8080 (port publikujemy na 127.0.0.1).
if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
    builder.WebHost.UseUrls("http://127.0.0.1:8080");

// Raporty CSV lecą poza kontener (montowany katalog), a lokalnie obok aplikacji.
var reportDirectory = builder.Configuration["ReportDirectory"];
if (string.IsNullOrWhiteSpace(reportDirectory))
    reportDirectory = Path.Combine(builder.Environment.ContentRootPath, "out");
Directory.CreateDirectory(reportDirectory);

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

// Konfiguracja polaczenia czytana przy kazdym zadaniu - dzieki temu poprawka
// w zamontowanym appsettings.json dziala po odswiezeniu strony, bez restartu.
AppConfig ReadConnectionConfig() =>
    app.Configuration.Get<AppConfig>() ?? new AppConfig();

app.MapGet("/api/config", () =>
{
    var c = ReadConnectionConfig();
    return Results.Ok(new
    {
        portalUrl = c.PortalUrl,
        dbId = c.DbId,
        apiVersion = c.ApiVersion,
        parallelism = c.Parallelism,
        ignoreSslErrors = c.IgnoreSslErrors,
        hasClientId = !string.IsNullOrWhiteSpace(c.ClientId),
        // Sekret nigdy nie opuszcza serwera - przegladarka dostaje tylko fakt, ze jest.
        hasClientSecret = !string.IsNullOrWhiteSpace(c.ClientSecret),
        reportDirectory,
        defaults = new
        {
            grantPrivilege = c.GrantPrivilege,
            targetUserBpsId = c.TargetUserBpsId ?? "",
            targetUserName = c.TargetUserName ?? "",
            privilegeLevel = string.IsNullOrWhiteSpace(c.PrivilegeLevel) ? "ReadOnly" : c.PrivilegeLevel,
            updateChoiceField = c.UpdateChoiceField,
            overwriteChoiceField = c.OverwriteChoiceField,
            choiceFieldMode = c.EffectiveChoiceMode.ToString(),
            field = c.ChoiceFieldId?.ToString() ?? c.ChoiceFieldGuid ?? "",
            choiceValueId = c.ChoiceValueId ?? "",
            choiceValueName = c.ChoiceValueName ?? "",
            patchMode = c.PatchMode ?? ""
        }
    });
});

app.MapPost("/api/run", (RunRequest req, RunStore store) =>
{
    var conn = ReadConnectionConfig();

    // --- te same kontrole co w oknie WinForms (MainForm.OnRun) ---
    if (string.IsNullOrWhiteSpace(conn.PortalUrl) || string.IsNullOrWhiteSpace(conn.ClientId) ||
        string.IsNullOrWhiteSpace(conn.ClientSecret))
        return Results.BadRequest(new { error = "Uzupelnij PortalUrl, ClientId i ClientSecret w appsettings.json." });

    if (!req.GrantPrivilege && !req.UpdateChoiceField)
        return Results.BadRequest(new { error = "Zaznacz przynajmniej jedna operacje." });

    var ids = ParseIds(req.Ids);
    if (ids.Count == 0)
        return Results.BadRequest(new { error = "Wklej lub wczytaj poprawne ID (jeden numer w linii)." });

    if (req.GrantPrivilege && string.IsNullOrWhiteSpace(req.TargetUserBpsId))
        return Results.BadRequest(new { error = "Podaj bpsId uzytkownika." });

    var fieldText = (req.Field ?? "").Trim();
    int? fieldId = null;
    string? fieldGuid = null;
    if (int.TryParse(fieldText, out var parsedFieldId)) fieldId = parsedFieldId;
    else if (!string.IsNullOrWhiteSpace(fieldText)) fieldGuid = fieldText;

    if (req.UpdateChoiceField && fieldId is null && string.IsNullOrWhiteSpace(fieldGuid))
        return Results.BadRequest(new { error = "Podaj ID lub GUID pola." });

    // Tryb pola: ChoiceFieldMode z formularza, a gdy brak (stary klient) - OverwriteChoiceField.
    var mode = new AppConfig { ChoiceFieldMode = req.ChoiceFieldMode, OverwriteChoiceField = req.OverwriteChoiceField }
        .EffectiveChoiceMode;

    // Wygoda (jak w oknie WinForms): mozna wkleic wartosc wprost z bazy w formacie "id#nazwa".
    var valueId = (req.ChoiceValueId ?? "").Trim();
    var valueName = (req.ChoiceValueName ?? "").Trim();
    var hash = valueId.IndexOf('#');
    if (hash >= 0)
    {
        var namePart = valueId[(hash + 1)..].Trim();
        valueId = valueId[..hash].Trim();
        if (valueName.Length == 0) valueName = namePart;
    }

    if (req.UpdateChoiceField && mode == ChoiceMode.Append && valueId.Length == 0)
        return Results.BadRequest(new { error = "Podaj ID wartosci do dopisania (albo zaznacz \"Nadpisz\", zeby wyczyscic pole)." });

    if (req.UpdateChoiceField && mode == ChoiceMode.Remove && valueId.Length == 0 && valueName.Length == 0)
        return Results.BadRequest(new { error = "Podaj ID (albo sama nazwe) wartosci do usuniecia z pola." });

    // Nadpisanie i usuwanie leca po calej liscie - przegladarka musi jawnie potwierdzic,
    // tak jak okno WinForms pyta MessageBoxem z domyslna odpowiedzia "Nie".
    if (req.UpdateChoiceField && mode == ChoiceMode.Overwrite && !req.ConfirmOverwrite)
        return Results.BadRequest(new { error = "Nadpisanie wymaga potwierdzenia." });

    if (req.UpdateChoiceField && mode == ChoiceMode.Remove && !req.ConfirmRemove)
        return Results.BadRequest(new { error = "Usuwanie wymaga potwierdzenia." });

    var cfg = new AppConfig
    {
        // polaczenie - z appsettings.json / zmiennych srodowiskowych
        PortalUrl = conn.PortalUrl,
        ClientId = conn.ClientId,
        ClientSecret = conn.ClientSecret,
        Scope = conn.Scope,
        DbId = conn.DbId,
        ApiVersion = conn.ApiVersion,
        IgnoreSslErrors = conn.IgnoreSslErrors,
        Parallelism = conn.Parallelism,
        ReportDirectory = reportDirectory,

        // operacje - z formularza
        GrantPrivilege = req.GrantPrivilege,
        TargetUserBpsId = (req.TargetUserBpsId ?? "").Trim(),
        TargetUserName = (req.TargetUserName ?? "").Trim(),
        PrivilegeLevel = string.IsNullOrWhiteSpace(req.PrivilegeLevel) ? "ReadOnly" : req.PrivilegeLevel.Trim(),

        UpdateChoiceField = req.UpdateChoiceField,
        ChoiceFieldMode = mode.ToString(),
        OverwriteChoiceField = mode == ChoiceMode.Overwrite,
        ChoiceFieldId = fieldId,
        ChoiceFieldGuid = fieldGuid,
        ChoiceValueId = valueId,
        ChoiceValueName = valueName,
        PatchMode = (req.PatchMode ?? "").Trim()
    };

    var run = store.Create(ids.Count);
    var log = new Progress<string>(run.Append);

    _ = Task.Run(async () =>
    {
        try
        {
            var (ok, fail, report) = await GrantRunner.RunAsync(cfg, ids, log, run.Cancellation.Token);
            run.Ok = ok;
            run.Fail = fail;
            run.ReportPath = report;
        }
        catch (OperationCanceledException)
        {
            run.Error = "Przerwane przez uzytkownika (raport CSV nie powstal).";
            run.Append("PRZERWANE przez uzytkownika.");
        }
        catch (Exception ex)
        {
            run.Error = ex.Message;
            run.Append("BLAD: " + ex.Message);
        }
        finally
        {
            run.Finished = true;
        }
    });

    return Results.Ok(new { runId = run.Id, count = ids.Count });
});

app.MapGet("/api/run/{id}", (string id, int? from, RunStore store) =>
{
    var run = store.Get(id);
    if (run is null) return Results.NotFound(new { error = "Nieznany przebieg." });

    var start = from ?? 0;
    var lines = run.LinesFrom(start);

    return Results.Ok(new
    {
        lines,
        nextFrom = start + lines.Count,
        finished = run.Finished,
        total = run.Total,
        ok = run.Ok,
        fail = run.Fail,
        error = run.Error,
        hasReport = !string.IsNullOrWhiteSpace(run.ReportPath) && File.Exists(run.ReportPath),
        reportName = string.IsNullOrWhiteSpace(run.ReportPath) ? null : Path.GetFileName(run.ReportPath)
    });
});

app.MapPost("/api/run/{id}/cancel", (string id, RunStore store) =>
{
    var run = store.Get(id);
    if (run is null) return Results.NotFound(new { error = "Nieznany przebieg." });

    run.Cancellation.Cancel();
    return Results.Ok(new { cancelled = true });
});

app.MapGet("/api/run/{id}/report", (string id, RunStore store) =>
{
    var run = store.Get(id);
    if (run?.ReportPath is null || !File.Exists(run.ReportPath))
        return Results.NotFound(new { error = "Raport nie istnieje." });

    return Results.File(run.ReportPath, "text/csv", Path.GetFileName(run.ReportPath));
});

app.Lifetime.ApplicationStarted.Register(() =>
{
    var url = app.Urls.FirstOrDefault() ?? "http://127.0.0.1:8080";
    Console.WriteLine();
    Console.WriteLine("  WEBCON Access Granter - otworz w przegladarce:");
    Console.WriteLine("  " + url.Replace("0.0.0.0", "localhost"));
    Console.WriteLine("  Raporty CSV: " + reportDirectory);
    Console.WriteLine();
});

app.Run();

static List<int> ParseIds(string? text)
{
    var ids = new List<int>();
    if (string.IsNullOrWhiteSpace(text)) return ids;

    // Te same zasady co w oknie WinForms: jeden numer w linii, '#' to komentarz.
    foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
    {
        var t = raw.Trim();
        if (t.Length == 0 || t.StartsWith('#')) continue;
        if (int.TryParse(t, out var id)) ids.Add(id);
    }
    return ids;
}

/// <summary>Formularz z przegladarki - odpowiednik kontrolek okna WinForms.</summary>
public sealed class RunRequest
{
    public string? Ids { get; set; }

    public bool GrantPrivilege { get; set; }
    public string? TargetUserBpsId { get; set; }
    public string? TargetUserName { get; set; }
    public string? PrivilegeLevel { get; set; }

    public bool UpdateChoiceField { get; set; }
    public string? ChoiceFieldMode { get; set; }       // "Append" / "Remove" / "Overwrite"
    public bool OverwriteChoiceField { get; set; }     // stary klient, gdy brak ChoiceFieldMode
    public string? Field { get; set; }
    public string? ChoiceValueId { get; set; }
    public string? ChoiceValueName { get; set; }
    public string? PatchMode { get; set; }

    public bool ConfirmOverwrite { get; set; }
    public bool ConfirmRemove { get; set; }
}
