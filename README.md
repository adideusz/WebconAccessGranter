# WebconAccessGranter

Narzedzie dla WEBCON BPS 2026 (REST API 7.0), w dwoch wersjach na tym samym kodzie:
okienkowej (.NET 8 / WinForms, Windows) i webowej w Dockerze (macOS / Linux).
Dla listy ID elementow:

1. **nadaje wskazanemu uzytkownikowi uprawnienie do elementu** (domyslnie `ReadOnly`)
   przez `POST .../elements/{id}/admin/privileges` - bez sciezki i bez modyfikacji obiegu,
2. *(opcjonalnie)* **dopisuje albo nadpisuje wartosc w polu listy wyboru** (wielokrotny wybor)
   - `PATCH .../elements/{id}`. Domyslnie dopisuje, bez kasowania istniejacych wartosci;
   checkbox **Nadpisz** zastepuje cala zawartosc pola.

Obie operacje dzialaja niezaleznie od kroku, na ktorym stoi element.

## Jak sie tego uzywa

Ustawienia **polaczenia** (URL, ClientID, Secret) wpisujesz raz w `appsettings.json`
obok pliku `.exe`. Reszte robisz w oknie:

- wklejasz ID elementow (jeden numer w linii) albo **Wczytaj z pliku...**,
- wpisujesz `bpsId` uzytkownika i poziom (`ReadOnly`),
- opcjonalnie wlaczasz aktualizacje pola listy (ID/GUID pola + wartosc)
  i wybierasz tryb: dopisanie (domyslnie) albo **Nadpisz**,
- klikasz **Uruchom** i widzisz log na zywo; na koncu powstaje raport CSV
  (przycisk **Otworz raport**).

## Uruchomienie na macOS / Linux (Docker)

Wersja WinForms dziala tylko na Windows. Ta sama logika jest wystawiona jako maly serwis
webowy (`web/`) - ten sam formularz, tylko w przegladarce zamiast w oknie. Nie trzeba
instalowac .NET; wystarczy Docker Desktop.

```bash
mkdir -p config
cp appsettings.json.template config/appsettings.json
# uzupelnij PortalUrl / ClientId / ClientSecret w config/appsettings.json
docker compose up --build
```

Potem otwierasz **http://localhost:8080**. Zatrzymanie: `Ctrl+C`, albo `docker compose down`.

Okno w przegladarce ma to samo co wersja Windows (uprawnienia, pole listy wyboru z trybem
`mode` i checkboxem **Nadpisz**, lista ID, log na zywo, raport CSV) plus przycisk
**Przerwij** do zatrzymania przebiegu w polowie.

Raporty CSV lecą do `./out/` na dysku hosta, a niezaleznie od tego mozna je pobrac
przyciskiem w oknie.

### Bez Dockera (wymaga .NET 8 SDK)

```bash
dotnet run --project web/WebconAccessGranter.Web.csproj
```

Konfiguracje czyta wtedy z `web/config/appsettings.json` albo `web/appsettings.json`.
Na macOS **nie** buduj calej solucji (`WebconAccessGranter.sln`) - jest w niej projekt
WinForms, ktory kompiluje sie wylacznie na Windows. Buduj wskazany `.csproj`.

### O czym warto wiedziec

- Aplikacja slucha **tylko na 127.0.0.1** (w compose port jest zmapowany na localhost),
  bo w konfiguracji siedzi `ClientSecret`. Sekret nigdy nie jest wysylany do przegladarki.
- Ustawienia mozna podac zamiast pliku przez zmienne srodowiskowe o tych samych nazwach
  (`PortalUrl`, `ClientId`, `ClientSecret`, ...) - patrz zakomentowana sekcja
  `environment:` w `docker-compose.yml`. Zmienne maja pierwszenstwo przed plikiem.
- Montujemy **katalog** `./config`, a nie pojedynczy plik. Bind-mount nieistniejacego
  pliku tworzy na hoscie katalog o tej nazwie i aplikacja startuje bez ustawien.
- Jesli WEBCON stoi w sieci firmowej za VPN, kontener korzysta z sieci hosta Docker
  Desktop - zwykle dziala. Jesli nie rozwiazuje sie nazwa serwera, odpal wariant
  bez Dockera (`dotnet run`), ktory idzie prosto przez stos sieciowy Maca.
- Serwer z certyfikatem z wewnetrznego CA: `"IgnoreSslErrors": true` w konfiguracji.
- Kod jest **wspoldzielony**, nie skopiowany - `web/WebconAccessGranter.Web.csproj`
  linkuje `Models.cs`, `WebconClient.cs` i `GrantRunner.cs` z katalogu glownego.
  Poprawka w logice dziala od razu w obu wersjach.

## Dopisanie vs. nadpisanie pola listy

Checkbox **Nadpisz (zamiast dopisac)** w sekcji „Pole listy wyboru":

| Tryb | Co sie dzieje z polem |
|---|---|
| odznaczony (domyslnie) | do istniejacych wartosci dochodzi wskazana; jesli juz tam jest, nic sie nie zmienia |
| zaznaczony, wartosc podana | pole zawiera **wylacznie** wskazana wartosc, reszta znika |
| zaznaczony, wartosc pusta | pole zostaje **wyczyszczone** |

Nadpisanie i czyszczenie sa nieodwracalne i wykonuja sie na calej liscie ID, dlatego
przed startem pojawia sie pytanie z liczba elementow (domyslna odpowiedz: *Nie*).
Wybrany tryb trafia tez do logu na gorze przebiegu.

W `appsettings.json` odpowiada za to `"OverwriteChoiceField"` - jak reszta pol sekcji
operacji sluzy wylacznie jako wartosc domyslna podpowiadana w oknie.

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

Wspolne dla obu wersji:

- `GrantRunner.cs` - logika: autoryzacja + przetwarzanie listy ID.
- `WebconClient.cs` - warstwa nad REST API (token, privileges, GET, PATCH).
- `Models.cs` - konfiguracja i DTO.

Wersja Windows (WinForms):

- `Program.cs` - start aplikacji.
- `MainForm.cs` - okno / interfejs.
- `app.manifest` - swiadomosc DPI.
- `appsettings.json` - ustawienia polaczenia (i domyslne).

Wersja macOS / Linux (przegladarka + Docker):

- `web/Program.cs` - serwis webowy i API dla strony.
- `web/RunStore.cs` - stan przebiegow i log na zywo.
- `web/wwwroot/index.html` - formularz w przegladarce.
- `web/Dockerfile`, `docker-compose.yml` - uruchomienie w kontenerze.
- `config/appsettings.json` - ustawienia polaczenia (montowane do kontenera).

## Uwagi

- `ClientSecret` lezy w `appsettings.json` jawnie - to typowe dla narzedzia
  wewnetrznego, ale trzymaj plik w bezpiecznym miejscu (mozna pozniej dodac szyfrowanie DPAPI).
- `Parallelism` w `appsettings.json` zostaw na `1` przy pierwszym uruchomieniu; `3-5` przyspiesza.
- `IgnoreSslErrors: true` tylko na DEV z self-signed certem.
- PATCH **nadpisuje** wartosc pola. Dlatego w trybie **dopisania** aplikacja robi
  najpierw GET elementu, dokleja wartosc do istniejacych i dopiero wysyla PATCH
  (inaczej skasowaloby istniejace pozycje listy). W trybie **Nadpisz** GET jest
  pomijany - jest wiec o jedno zapytanie HTTP mniej na element.
