using System.Text.Json.Serialization;

namespace WebconAccessGranter;

/// <summary>
/// Odwzorowanie appsettings.json.
/// </summary>
public sealed class AppConfig
{
    public string PortalUrl { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string Scope { get; set; } = "App.Elements.Admin.All";
    public int DbId { get; set; } = 1;
    public string ApiVersion { get; set; } = "v7.0";
    public bool IgnoreSslErrors { get; set; }

    public string IdsFilePath { get; set; } = "ids.txt";
    public int Parallelism { get; set; } = 1;

    /// <summary>
    /// Katalog, w ktorym ma powstac raport CSV.
    /// Puste = katalog aplikacji (dotychczasowe zachowanie wersji WinForms).
    /// Wersja webowa/dockerowa ustawia tu katalog zamontowany na zewnatrz kontenera.
    /// </summary>
    public string? ReportDirectory { get; set; }

    // ----- Zadanie 1: uprawnienia bezposrednio do elementu -----
    public bool GrantPrivilege { get; set; }
    public string? TargetUserBpsId { get; set; }   // np. "jan.kowalski@firma.pl" lub "DOMENA\\jkowalski"
    public string? TargetUserName { get; set; }    // nazwa wyswietlana (opcjonalna)
    public string PrivilegeLevel { get; set; } = "ReadOnly"; // wg swaggera: ReadOnly (i ew. inne wartosci z zakladki Schema)

    // ----- Zadanie 2: dopisanie / usuniecie / nadpisanie wartosci w polu listy wyboru -----
    public bool UpdateChoiceField { get; set; }
    // Tryb pracy na polu: "Append" (dopisz), "Remove" (usun jedna wartosc), "Overwrite" (nadpisz).
    // Puste = zgodnosc wstecz: decyduje OverwriteChoiceField.
    public string? ChoiceFieldMode { get; set; }
    // Stare ustawienie (sprzed ChoiceFieldMode): true = Overwrite, false = Append.
    public bool OverwriteChoiceField { get; set; }
    public int? ChoiceFieldId { get; set; }        // ID atrybutu (jesli znasz) ...
    public string? ChoiceFieldGuid { get; set; }   // ... LUB GUID atrybutu (jedno z dwoch)
    public string? ChoiceValueId { get; set; }     // klucz wartosci w slowniku/zrodle
    public string? ChoiceValueName { get; set; }   // etykieta wartosci
    // Tryb walidacji PATCH: "" / "standard" / "ignoreReadonly" / "admin".
    // "admin" pozwala zapisac pole nawet gdy jest read-only na danym kroku (wymaga scope Admin).
    public string PatchMode { get; set; } = "";

    /// <summary>Efektywny tryb pola: ChoiceFieldMode, a gdy pusty/nieznany - OverwriteChoiceField.</summary>
    [JsonIgnore]
    public ChoiceMode EffectiveChoiceMode =>
        Enum.TryParse<ChoiceMode>(ChoiceFieldMode, ignoreCase: true, out var m) && Enum.IsDefined(m)
            ? m
            : (OverwriteChoiceField ? ChoiceMode.Overwrite : ChoiceMode.Append);

    public string ElementsUrl => $"{PortalUrl.TrimEnd('/')}/api/data/{ApiVersion}/db/{DbId}/elements";
    public string TokenUrl => $"{PortalUrl.TrimEnd('/')}/api/oauth2/token";
}

/// <summary>Co zrobic z polem listy wyboru.</summary>
public enum ChoiceMode
{
    /// <summary>Dopisz wartosc do istniejacych (GET + PATCH).</summary>
    Append,
    /// <summary>Usun tylko wskazana wartosc, reszte zostaw (GET + PATCH).</summary>
    Remove,
    /// <summary>Zastap cala zawartosc pola wskazana wartoscia (sam PATCH).</summary>
    Overwrite
}

// ---------- DTO: nadanie uprawnien do elementu ----------
// Zgodne ze swaggerem 7.0:
// { "user": { "bpsId": "...", "name": "..." }, "level": "ReadOnly" }

public sealed class PrivilegesAddRequest
{
    [JsonPropertyName("user")]
    public UserRef User { get; set; } = new();

    [JsonPropertyName("level")]
    public string Level { get; set; } = "ReadOnly";
}

public sealed class UserRef
{
    [JsonPropertyName("bpsId")]
    public string BpsId { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";
}

// ---------- DTO: edycja pola (PATCH) ----------

public sealed class PatchBody
{
    [JsonPropertyName("formFields")]
    public List<FormFieldDto> FormFields { get; set; } = new();
}

public sealed class FormFieldDto
{
    // Wysylamy tylko jedno z dwoch (drugie zostaje null i nie trafia do JSON).
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("guid")]
    public string? Guid { get; set; }

    // Pole listy wyboru / osoby: tablica obiektow {id, name}
    [JsonPropertyName("value")]
    public List<ChoiceItemDto> Value { get; set; } = new();
}

public sealed class ChoiceItemDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";
}

// ---------- DTO odpowiedzi tokenu (obsluga obu formatow) ----------

public sealed class TokenResponse
{
    [JsonPropertyName("access_token")]
    public string? AccessToken { get; set; }

    [JsonPropertyName("token")]
    public string? Token { get; set; }

    public string? Resolve() => !string.IsNullOrWhiteSpace(AccessToken) ? AccessToken : Token;
}

public sealed record ElementResult(int Id, bool Ok, string Message);
