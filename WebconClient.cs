using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace WebconAccessGranter;

/// <summary>
/// Cienka warstwa nad REST API WEBCON BPS 2026 (API 7.0).
/// Token (client_credentials), nadanie uprawnien do elementu oraz PATCH pola.
/// </summary>
public sealed class WebconClient : IDisposable
{
    private readonly AppConfig _cfg;
    private readonly HttpClient _http;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public WebconClient(AppConfig cfg)
    {
        _cfg = cfg;

        var handler = new HttpClientHandler();
        if (cfg.IgnoreSslErrors)
            handler.ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;

        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(120) };
    }

    public async Task AuthenticateAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, _cfg.TokenUrl);
        req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = _cfg.ClientId,
            ["client_secret"] = _cfg.ClientSecret,
            ["scope"] = _cfg.Scope
        });

        using var resp = await _http.SendAsync(req, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Blad autoryzacji ({(int)resp.StatusCode}): {raw}");

        var token = JsonSerializer.Deserialize<TokenResponse>(raw, JsonOpts)?.Resolve();
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException($"Nie udalo sie odczytac tokenu: {raw}");

        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    /// <summary>
    /// POST /api/data/{ver}/db/{dbId}/elements/{id}/admin/privileges
    /// Body: { "user": { "bpsId", "name" }, "level": "ReadOnly" }
    /// Nadaje uprawnienia bezposrednio do wskazanego elementu (bez sciezki/obiegu).
    /// </summary>
    public async Task AddElementPrivilegesAsync(int id, PrivilegesAddRequest body, CancellationToken ct = default)
    {
        var url = $"{_cfg.ElementsUrl}/{id}/admin/privileges";
        var json = JsonSerializer.Serialize(body, JsonOpts);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var resp = await _http.PostAsync(url, content, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"POST privileges {id} -> {(int)resp.StatusCode}: {raw}");
    }

    /// <summary>GET elementu (do odczytu biezacych wartosci pola).</summary>
    public async Task<JsonDocument> GetElementAsync(int id, CancellationToken ct = default)
    {
        var url = $"{_cfg.ElementsUrl}/{id}";
        using var resp = await _http.GetAsync(url, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"GET elementu {id} -> {(int)resp.StatusCode}: {raw}");

        return JsonDocument.Parse(raw);
    }

    /// <summary>
    /// PATCH elementu - zapis pol bez przejscia sciezka.
    /// mode: "" / "standard" / "ignoreReadonly" / "admin".
    /// </summary>
    public async Task PatchElementAsync(int id, PatchBody body, string? mode, CancellationToken ct = default)
    {
        var url = $"{_cfg.ElementsUrl}/{id}";
        if (!string.IsNullOrWhiteSpace(mode))
            url += $"?mode={Uri.EscapeDataString(mode)}";

        var json = JsonSerializer.Serialize(body, JsonOpts);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var req = new HttpRequestMessage(HttpMethod.Patch, url) { Content = content };
        using var resp = await _http.SendAsync(req, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"PATCH elementu {id} -> {(int)resp.StatusCode}: {raw}");
    }

    /// <summary>
    /// Odczytuje aktualne wartosci {id,name} pola dopasowanego po GUID lub ID.
    /// </summary>
    public static List<ChoiceItemDto> ReadCurrentFieldValues(JsonDocument element, string? fieldGuid, int? fieldId)
    {
        TryReadFieldValues(element, fieldGuid, fieldId, out var values, out _);
        return values;
    }

    /// <summary>
    /// Jak ReadCurrentFieldValues, ale mowi tez, czy pole w ogole znaleziono w odpowiedzi
    /// oraz ile pozycji nie dalo sie odczytac (brak "id"). Przy usuwaniu to wazne:
    /// pozycja pominieta przy odczycie zniknelaby z pola po PATCH-u.
    /// </summary>
    public static bool TryReadFieldValues(JsonDocument element, string? fieldGuid, int? fieldId,
        out List<ChoiceItemDto> values, out int unreadable)
    {
        values = new List<ChoiceItemDto>();
        unreadable = 0;

        if (!element.RootElement.TryGetProperty("formFields", out var fields)
            || fields.ValueKind != JsonValueKind.Array)
            return false;

        foreach (var f in fields.EnumerateArray())
        {
            var match =
                (!string.IsNullOrWhiteSpace(fieldGuid)
                    && f.TryGetProperty("guid", out var g)
                    && string.Equals(g.GetString(), fieldGuid, StringComparison.OrdinalIgnoreCase))
                || (fieldId.HasValue
                    && f.TryGetProperty("id", out var idEl)
                    && idEl.TryGetInt32(out var iv) && iv == fieldId.Value);

            if (!match) continue;

            if (f.TryGetProperty("value", out var val) && val.ValueKind == JsonValueKind.Array)
                foreach (var item in val.EnumerateArray())
                {
                    var iid = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var idp)
                        ? idp.ToString() : "";
                    var nm = item.ValueKind == JsonValueKind.Object
                             && item.TryGetProperty("name", out var np) && np.ValueKind == JsonValueKind.String
                        ? np.GetString() ?? "" : "";
                    if (!string.IsNullOrEmpty(iid))
                        values.Add(new ChoiceItemDto { Id = iid, Name = nm });
                    else
                        unreadable++;
                }
            return true;
        }
        return false;
    }

    public void Dispose() => _http.Dispose();
}
