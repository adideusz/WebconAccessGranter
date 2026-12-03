# WebconAccessGranter

Aplikacja okienkowa (.NET 8 / WinForms) dla WEBCON BPS 2026 (REST API 7.0).
Dla listy ID elementow:

1. **nadaje wskazanemu uzytkownikowi uprawnienie do elementu** (domyslnie `ReadOnly`)
   przez `POST .../elements/{id}/admin/privileges` - bez sciezki i bez modyfikacji obiegu,
2. *(opcjonalnie)* **dopisuje, usuwa albo nadpisuje wartosc w polu listy wyboru** (wielokrotny wybor)
   - `PATCH .../elements/{id}`. Domyslnie dopisuje, bez kasowania istniejacych wartosci;
   **Usun** wyrzuca z pola tylko jedna wskazana wartosc (np. jedna osobe), reszte zostawia;
   **Nadpisz** zastepuje cala zawartosc pola.

Obie operacje dzialaja niezaleznie od kroku, na ktorym stoi element.

## Jak sie tego uzywa

Ustawienia **polaczenia** (URL, ClientID, Secret) wpisujesz raz w `appsettings.json`
obok pliku `.exe`. Reszte robisz w oknie:

- wklejasz ID elementow (jeden numer w linii) albo **Wczytaj z pliku...**,
- wpisujesz `bpsId` uzytkownika i poziom (`ReadOnly`),
- opcjonalnie wlaczasz aktualizacje pola listy (ID/GUID pola + wartosc)
  i wybierasz tryb: **Dopisz** (domyslnie), **Usun** albo **Nadpisz**,
- klikasz **Uruchom** i widzisz log na zywo; na koncu powstaje raport CSV
  (przycisk **Otworz raport**).

## Tryby pola listy: Dopisz / Usun / Nadpisz

Przelacznik w sekcji „Pole listy wyboru":

| Tryb | Co sie dzieje z polem |
|---|---|
| **Dopisz** (domyslnie) | do istniejacych wartosci dochodzi wskazana; jesli juz tam jest, element jest pomijany |
| **Usun** | z pola znika **tylko** wskazana wartosc, pozostale zostaja; jesli jej nie ma, element jest pomijany |
| **Nadpisz**, wartosc podana | pole zawiera **wylacznie** wskazana wartosc, reszta znika |
| **Nadpisz**, wartosc pusta | pole zostaje **wyczyszczone** |

### Usuwanie jednej osoby / wartosci

Przyklad: pole ma `11#Anna Nowak;22#Jan Kowalski;33#Ola Wisniewska`, chcesz wyrzucic tylko Jana.

1. Odznacz „Nadaj uprawnienie do elementu" (jesli nie chcesz przy okazji nadawac uprawnien).
2. Zaznacz „Aktualizuj pole listy wyboru", wpisz ID/GUID pola, wybierz **Usun**.
3. W **Wartosc - ID** wpisz `22` (mozna tez wkleic wprost `22#Jan Kowalski` - aplikacja sama
   rozdzieli ID i nazwe). Dopasowanie po ID nie rozroznia wielkosci liter.
   Jesli zostawisz ID puste, a wpiszesz sama **nazwe**, dopasowanie bedzie po nazwie.
4. Wklej ID elementow i **Uruchom**. Wynik: `11#Anna Nowak;33#Ola Wisniewska`.

Jak to dziala: dla kazdego elementu GET -> usuniecie pozycji z listy -> PATCH z reszta.
W logu / raporcie CSV widac przy kazdym elemencie np. `usunieto "22#Jan Kowalski", pozostalo 2 wartosci`
albo `brak tej wartosci w polu - bez zmian` (wtedy PATCH w ogole nie jest wysylany).

Zabezpieczenia - element dostaje `BLAD` i **nic nie jest zmieniane**, gdy:
- pola o podanym ID/GUID nie ma w odpowiedzi GET (zle ID pola),
- ktoras pozycja w polu nie ma `id` (nie dalo by sie jej odeslac, wiec PATCH by ja skasowal).

### Potwierdzenia

Usuwanie, nadpisanie i czyszczenie leca po calej liscie ID, dlatego przed startem pojawia
sie pytanie z liczba elementow (domyslna odpowiedz: *Nie*). Wybrany tryb trafia tez do logu
na gorze przebiegu.

W `appsettings.json` odpowiada za to `"ChoiceFieldMode"`: `"Append"` / `"Remove"` / `"Overwrite"`
- jak reszta pol sekcji operacji sluzy wylacznie jako wartosc domyslna podpowiadana w oknie.
Stare `"OverwriteChoiceField": true` nadal dziala (gdy `ChoiceFieldMode` jest puste).

## Konfiguracja `appsettings.json` (tylko polaczenie - ustawiasz raz)

```jsonc
"PortalUrl": "https://twoj-serwer/webconbps",
"ClientId": "...",
"ClientSecret": "...",
"Scope": "App.Elements.Admin.All",
"DbId": 1,
"ApiVersion": "v7.0"
```

Pozostale pola (`TargetUserBpsId`, `PrivilegeLevel`, sekcja pola listy itd.) sluza tylko
jako **wartosci domyslne** podpowiadane w oknie - mozesz je zostawic puste.

Scope: nadawanie uprawnien wymaga `App.Elements.Admin.All`. Jesli aktualizujesz pole,
dodaj tez `App.Elements.ReadWrite.All` (oba wlaczone na aplikacji REST, w `Scope`
oddzielone spacja).

## Budowanie pojedynczego EXE

W katalogu projektu, w PowerShell / cmd:

**A) Self-contained (zero zaleznosci na maszynie docelowej, exe ~70 MB):**

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

**B) Framework-dependent (maly exe, ale wymaga .NET 8 Desktop Runtime):**

```bash
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

Wynik znajdziesz w `bin\Release\net8.0-windows\win-x64\publish\`:
`WebconAccessGranter.exe` + `appsettings.json` (edytuj obok exeka).

Mozesz tez po prostu otworzyc `WebconAccessGranter.csproj` w Riderze / Visual Studio
i uruchomic (F5) - okno startuje od razu.

## Schematy z API 7.0 (na podstawie swaggera)

**Uprawnienia** - `POST /api/data/v7.0/db/{dbId}/elements/{id}/admin/privileges`:

```json
{ "user": { "bpsId": "jan.kowalski@firma.pl", "name": "Jan Kowalski" }, "level": "ReadOnly" }
```

Odpowiedzi: `200 Privileges added`, `400 { type, description, errorGuid }`.

**Edycja pola** - `PATCH /api/data/v7.0/db/{dbId}/elements/{id}` (bez `?path` = sam zapis).
Body wysylane przez aplikacje:

```json
{ "formFields": [ { "guid": "<lub id>", "value": [ { "id": "123", "name": "..." } ] } ] }
```

Parametr `mode` (query): `standard` / `ignoreReadonly` / `admin`. `admin` pozwala zapisac
pole nawet gdy jest read-only na danym kroku (wymaga uprawnien admin / scope Admin).

## Pliki projektu

- `Program.cs` - start aplikacji (WinForms).
- `MainForm.cs` - okno / interfejs.
- `GrantRunner.cs` - logika: autoryzacja + przetwarzanie listy ID.
- `WebconClient.cs` - warstwa nad REST API (token, privileges, GET, PATCH).
- `Models.cs` - konfiguracja i DTO.
- `appsettings.json` - ustawienia polaczenia (i domyslne).
- `app.manifest` - swiadomosc DPI.

## Uwagi

- `ClientSecret` lezy w `appsettings.json` jawnie - to typowe dla narzedzia
  wewnetrznego, ale trzymaj plik w bezpiecznym miejscu (mozna pozniej dodac szyfrowanie DPAPI).
- `Parallelism` w `appsettings.json` zostaw na `1` przy pierwszym uruchomieniu; `3-5` przyspiesza.
- `IgnoreSslErrors: true` tylko na DEV z self-signed certem.
- PATCH **nadpisuje** wartosc pola. Dlatego w trybach **Dopisz** i **Usun** aplikacja robi
  najpierw GET elementu, modyfikuje liste istniejacych wartosci i dopiero wysyla PATCH
  (inaczej skasowaloby pozostale pozycje listy). W trybie **Nadpisz** GET jest
  pomijany - jest wiec o jedno zapytanie HTTP mniej na element.
