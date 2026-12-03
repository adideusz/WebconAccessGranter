using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace WebconAccessGranter;

public sealed class MainForm : Form
{
    private AppConfig _cfg = new();

    // Polaczenie
    private readonly Label _lblConn = new();

    // Uprawnienia
    private readonly CheckBox _chkPriv = new() { Text = "Nadaj uprawnienie do elementu", Checked = true, AutoSize = true };
    private readonly TextBox _txtBps = new();
    private readonly TextBox _txtName = new();
    private readonly ComboBox _cmbLevel = new() { DropDownStyle = ComboBoxStyle.DropDown };

    // Pole listy
    private readonly CheckBox _chkField = new() { Text = "Aktualizuj pole listy wyboru", AutoSize = true };
    // Tryb pracy na polu - wzajemnie wykluczajace sie (wspolny Panel = jedna grupa radio).
    private readonly Panel _pnlMode = new();
    private readonly RadioButton _rbAppend = new() { Text = "Dopisz", AutoSize = true, Checked = true };
    private readonly RadioButton _rbRemove = new() { Text = "Usun", AutoSize = true };
    private readonly RadioButton _rbOverwrite = new() { Text = "Nadpisz", AutoSize = true };
    private readonly TextBox _txtField = new();
    private readonly TextBox _txtValId = new();
    private readonly TextBox _txtValName = new();
    private readonly ComboBox _cmbMode = new() { DropDownStyle = ComboBoxStyle.DropDown };

    // Elementy
    private readonly TextBox _txtIds = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly Button _btnLoad = new() { Text = "Wczytaj z pliku..." };

    // Uruchomienie
    private readonly Button _btnRun = new() { Text = "Uruchom" };
    private readonly ProgressBar _progress = new() { Style = ProgressBarStyle.Continuous };
    private readonly TextBox _txtLog = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Button _btnOpenReport = new() { Text = "Otworz raport", Enabled = false };

    private string? _lastReport;

    public MainForm()
    {
        // SuspendLayout jest tu istotny: setter AutoScaleMode wywoluje PerformAutoScale
        // od razu. Bez zawieszenia layoutu przeskalowalby pusty formularz, a kontrolki
        // dodane pozniej w BuildUi() zostalyby w rozmiarze 1x. Skalowanie ma sie wykonac
        // dopiero w ResumeLayout, gdy kontrolki juz istnieja.
        SuspendLayout();

        Text = "WEBCON - nadawanie uprawnien / aktualizacja pola";
        Font = new Font("Segoe UI", 9F);

        // Layout jest liczony w pikselach dla 96 DPI (Segoe UI 9pt = 7x15).
        // Bez tego kontrolki zostaja 1x, a tekst renderuje sie wg DPI ekranu
        // - na 150%/200% napisy sa ucinane i nachodza na siebie.
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;

        ClientSize = new Size(620, 760);
        StartPosition = FormStartPosition.CenterScreen;

        BuildUi();
        LoadConfig();
        WireEvents();
        ToggleGroups();

        ResumeLayout(performLayout: true);
    }

    /// <summary>
    /// Layout jest absolutny, wiec zmniejszenie okna ponizej rozmiaru startowego
    /// obcieloby log i przycisk raportu. Blokujemy dopiero tutaj - po przeskalowaniu DPI.
    /// </summary>
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        MinimumSize = Size;
    }

    private void BuildUi()
    {
        // ----- Polaczenie -----
        _lblConn.SetBounds(12, 10, 596, 20);
        _lblConn.ForeColor = Color.DimGray;
        Controls.Add(_lblConn);

        // ----- GroupBox: uprawnienia -----
        var grpPriv = new GroupBox { Text = "Uprawnienia", Bounds = new Rectangle(12, 36, 596, 130) };
        _chkPriv.SetBounds(12, 22, 250, 22);
        grpPriv.Controls.Add(_chkPriv);

        grpPriv.Controls.Add(MakeLabel("bpsId:", 12, 52));
        _txtBps.SetBounds(120, 49, 460, 23);
        grpPriv.Controls.Add(_txtBps);

        grpPriv.Controls.Add(MakeLabel("Nazwa (opc.):", 12, 80));
        _txtName.SetBounds(120, 77, 280, 23);
        grpPriv.Controls.Add(_txtName);

        grpPriv.Controls.Add(MakeLabel("Poziom:", 410, 80));
        _cmbLevel.SetBounds(470, 77, 110, 23);
        _cmbLevel.Items.AddRange(new object[] { "ReadOnly", "Modify", "Admin" });
        grpPriv.Controls.Add(_cmbLevel);
        Controls.Add(grpPriv);

        // ----- GroupBox: pole listy -----
        var grpField = new GroupBox { Text = "Pole listy wyboru (opcjonalnie)", Bounds = new Rectangle(12, 174, 596, 162) };
        _chkField.SetBounds(12, 22, 250, 22);
        grpField.Controls.Add(_chkField);

        _pnlMode.SetBounds(272, 20, 308, 26);
        _rbAppend.SetBounds(0, 2, 80, 22);
        _rbRemove.SetBounds(90, 2, 80, 22);
        _rbRemove.ForeColor = Color.DarkOrange;
        _rbOverwrite.SetBounds(180, 2, 100, 22);
        _rbOverwrite.ForeColor = Color.Firebrick;
        _pnlMode.Controls.AddRange(new Control[] { _rbAppend, _rbRemove, _rbOverwrite });
        grpField.Controls.Add(_pnlMode);

        grpField.Controls.Add(MakeLabel("ID lub GUID pola:", 12, 52));
        _txtField.SetBounds(140, 49, 440, 23);
        grpField.Controls.Add(_txtField);

        grpField.Controls.Add(MakeLabel("Wartosc - ID:", 12, 80));
        _txtValId.SetBounds(140, 77, 150, 23);
        grpField.Controls.Add(_txtValId);

        grpField.Controls.Add(MakeLabel("Wartosc - nazwa:", 300, 80));
        _txtValName.SetBounds(420, 77, 160, 23);
        grpField.Controls.Add(_txtValName);

        grpField.Controls.Add(MakeLabel("Tryb (mode):", 12, 110));
        _cmbMode.SetBounds(140, 107, 160, 23);
        _cmbMode.Items.AddRange(new object[] { "", "standard", "ignoreReadonly", "admin" });
        grpField.Controls.Add(_cmbMode);
        grpField.Controls.Add(MakeLabel("(\"admin\" = edycja pol read-only)", 310, 110, 270, Color.DimGray));
        Controls.Add(grpField);

        // ----- GroupBox: elementy -----
        var grpIds = new GroupBox { Text = "ID elementow (jeden numer w linii)", Bounds = new Rectangle(12, 344, 596, 200) };
        _txtIds.SetBounds(12, 24, 568, 130);
        _txtIds.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        grpIds.Controls.Add(_txtIds);
        _btnLoad.SetBounds(12, 162, 140, 28);
        grpIds.Controls.Add(_btnLoad);
        Controls.Add(grpIds);

        // ----- Uruchomienie -----
        _btnRun.SetBounds(12, 552, 596, 36);
        _btnRun.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
        Controls.Add(_btnRun);

        _progress.SetBounds(12, 594, 596, 12);
        Controls.Add(_progress);

        _txtLog.SetBounds(12, 614, 596, 100);
        _txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _txtLog.Font = new Font("Consolas", 9F);
        Controls.Add(_txtLog);

        _btnOpenReport.SetBounds(12, 722, 140, 28);
        _btnOpenReport.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        Controls.Add(_btnOpenReport);
    }

    // AutoSize - przy skalach ulamkowych (125%, 150%) metryki czcionki nie rosna liniowo,
    // wiec staly `w` potrafi uciac koncowke napisu. Sluzy juz tylko jako wartosc wyjsciowa.
    private static Label MakeLabel(string text, int x, int y, int w = 110, Color? color = null)
        => new()
        {
            Text = text,
            Bounds = new Rectangle(x, y, w, 20),
            AutoSize = true,
            ForeColor = color ?? SystemColors.ControlText
        };

    private void LoadConfig()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (File.Exists(path))
        {
            try
            {
                var opts = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                };
                _cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), opts) ?? new AppConfig();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Nie udalo sie wczytac appsettings.json:\n{ex.Message}",
                    "Uwaga", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        _lblConn.Text = string.IsNullOrWhiteSpace(_cfg.PortalUrl)
            ? "Polaczenie: BRAK - uzupelnij appsettings.json (PortalUrl, ClientId, ClientSecret)"
            : $"Polaczenie: {_cfg.PortalUrl}  |  DB {_cfg.DbId}  |  {_cfg.ApiVersion}";

        // Prefill z configu (wartosci domyslne)
        _chkPriv.Checked = _cfg.GrantPrivilege;
        _txtBps.Text = _cfg.TargetUserBpsId ?? "";
        _txtName.Text = _cfg.TargetUserName ?? "";
        _cmbLevel.Text = string.IsNullOrWhiteSpace(_cfg.PrivilegeLevel) ? "ReadOnly" : _cfg.PrivilegeLevel;

        _chkField.Checked = _cfg.UpdateChoiceField;
        switch (_cfg.EffectiveChoiceMode)
        {
            case ChoiceMode.Remove: _rbRemove.Checked = true; break;
            case ChoiceMode.Overwrite: _rbOverwrite.Checked = true; break;
            default: _rbAppend.Checked = true; break;
        }
        _txtField.Text = _cfg.ChoiceFieldId?.ToString() ?? _cfg.ChoiceFieldGuid ?? "";
        _txtValId.Text = _cfg.ChoiceValueId ?? "";
        _txtValName.Text = _cfg.ChoiceValueName ?? "";
        _cmbMode.Text = _cfg.PatchMode ?? "";
    }

    private void WireEvents()
    {
        _chkPriv.CheckedChanged += (_, _) => ToggleGroups();
        _chkField.CheckedChanged += (_, _) => ToggleGroups();
        _btnLoad.Click += OnLoadFile;
        _btnRun.Click += OnRun;
        _btnOpenReport.Click += (_, _) =>
        {
            if (_lastReport != null && File.Exists(_lastReport))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_lastReport) { UseShellExecute = true });
        };
    }

    private void ToggleGroups()
    {
        _txtBps.Enabled = _txtName.Enabled = _cmbLevel.Enabled = _chkPriv.Checked;
        _txtField.Enabled = _txtValId.Enabled = _txtValName.Enabled = _cmbMode.Enabled =
            _pnlMode.Enabled = _chkField.Checked;
    }

    private void OnLoadFile(object? sender, EventArgs e)
    {
        using var dlg = new OpenFileDialog { Filter = "Pliki tekstowe (*.txt)|*.txt|Wszystkie pliki (*.*)|*.*" };
        if (dlg.ShowDialog(this) == DialogResult.OK)
            _txtIds.Text = File.ReadAllText(dlg.FileName);
    }

    private async void OnRun(object? sender, EventArgs e)
    {
        // Walidacja polaczenia
        if (string.IsNullOrWhiteSpace(_cfg.PortalUrl) || string.IsNullOrWhiteSpace(_cfg.ClientId) ||
            string.IsNullOrWhiteSpace(_cfg.ClientSecret))
        {
            MessageBox.Show("Uzupelnij PortalUrl, ClientId i ClientSecret w appsettings.json (obok .exe).",
                "Brak konfiguracji", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!_chkPriv.Checked && !_chkField.Checked)
        {
            MessageBox.Show("Zaznacz przynajmniej jedna operacje.", "Nic do zrobienia",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // Parsowanie ID
        var ids = new List<int>();
        foreach (var raw in _txtIds.Lines)
        {
            var t = raw.Trim();
            if (t.Length == 0 || t.StartsWith('#')) continue;
            if (int.TryParse(t, out var id)) ids.Add(id);
        }
        if (ids.Count == 0)
        {
            MessageBox.Show("Wklej lub wczytaj poprawne ID (jeden numer w linii).", "Brak ID",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // Budowa configu z UI (polaczenie z appsettings, operacje z okna)
        var cfg = BuildRuntimeConfig();
        if (cfg.GrantPrivilege && string.IsNullOrWhiteSpace(cfg.TargetUserBpsId))
        {
            MessageBox.Show("Podaj bpsId uzytkownika.", "Brak danych", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (cfg.UpdateChoiceField && cfg.ChoiceFieldId is null && string.IsNullOrWhiteSpace(cfg.ChoiceFieldGuid))
        {
            MessageBox.Show("Podaj ID lub GUID pola.", "Brak danych", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var mode = cfg.EffectiveChoiceMode;
        if (cfg.UpdateChoiceField && mode == ChoiceMode.Append && string.IsNullOrWhiteSpace(cfg.ChoiceValueId))
        {
            MessageBox.Show("Podaj ID wartosci do dopisania (albo zaznacz \"Nadpisz\", zeby wyczyscic pole).",
                "Brak danych", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (cfg.UpdateChoiceField && mode == ChoiceMode.Remove
            && string.IsNullOrWhiteSpace(cfg.ChoiceValueId) && string.IsNullOrWhiteSpace(cfg.ChoiceValueName))
        {
            MessageBox.Show("Podaj ID (albo sama nazwe) wartosci do usuniecia z pola.",
                "Brak danych", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (cfg.UpdateChoiceField && mode == ChoiceMode.Overwrite && !ConfirmOverwrite(cfg, ids.Count))
            return;
        if (cfg.UpdateChoiceField && mode == ChoiceMode.Remove && !ConfirmRemove(cfg, ids.Count))
            return;

        SetBusy(true);
        _txtLog.Clear();
        _btnOpenReport.Enabled = false;

        var progress = new Progress<string>(s =>
        {
            _txtLog.AppendText(s + Environment.NewLine);
        });

        try
        {
            var (ok, fail, report) = await GrantRunner.RunAsync(cfg, ids, progress);
            _lastReport = report;
            _btnOpenReport.Enabled = true;
            MessageBox.Show($"Sukces: {ok}\nBledy: {fail}\n\nRaport: {report}",
                "Zakonczono", MessageBoxButtons.OK,
                fail == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            _txtLog.AppendText("BLAD: " + ex.Message + Environment.NewLine);
            MessageBox.Show(ex.Message, "Blad", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>
    /// Nadpisanie jest nieodwracalne i leci po calej liscie ID - pytamy raz, przed startem.
    /// Pusta wartosc = wyczyszczenie pola, wiec komunikat jest wtedy ostrzejszy.
    /// </summary>
    private bool ConfirmOverwrite(AppConfig cfg, int count)
    {
        var clearing = string.IsNullOrWhiteSpace(cfg.ChoiceValueId);

        var label = string.IsNullOrWhiteSpace(cfg.ChoiceValueName)
            ? cfg.ChoiceValueId
            : $"{cfg.ChoiceValueId} - {cfg.ChoiceValueName}";

        var msg = clearing
            ? $"NADPISANIE z pusta wartoscia = WYCZYSZCZENIE pola\n"
              + $"w {count} elementach.\n\n"
              + "Dotychczasowa zawartosc pola zostanie skasowana bezpowrotnie.\n\n"
              + "Kontynuowac?"
            : $"NADPISANIE: pole zostanie ustawione wylacznie na\n"
              + $"    {label}\n"
              + $"w {count} elementach.\n\n"
              + "Wszystkie inne wartosci w tym polu zostana usuniete.\n\n"
              + "Kontynuowac?";

        var answer = MessageBox.Show(this, msg,
            clearing ? "Uwaga - czyszczenie pola" : "Uwaga - nadpisanie pola",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);

        return answer == DialogResult.Yes;
    }

    /// <summary>
    /// Usuwanie dotyka tylko jednej wartosci, ale leci po calej liscie ID - pytamy raz, przed startem.
    /// </summary>
    private bool ConfirmRemove(AppConfig cfg, int count)
    {
        var what = !string.IsNullOrWhiteSpace(cfg.ChoiceValueId)
            ? (string.IsNullOrWhiteSpace(cfg.ChoiceValueName)
                ? $"ID = {cfg.ChoiceValueId}"
                : $"ID = {cfg.ChoiceValueId}  ({cfg.ChoiceValueName})")
            : $"nazwa = {cfg.ChoiceValueName}  (dopasowanie po nazwie, bo ID puste)";

        var msg = "USUWANIE z pola wartosci:\n"
                  + $"    {what}\n"
                  + $"w {count} elementach.\n\n"
                  + "Pozostale wartosci w polu zostana bez zmian.\n"
                  + "Elementy, w ktorych tej wartosci nie ma, zostana pominiete.\n\n"
                  + "Kontynuowac?";

        return MessageBox.Show(this, msg, "Uwaga - usuwanie wartosci z pola",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private AppConfig BuildRuntimeConfig()
    {
        var cfg = new AppConfig
        {
            // polaczenie - z appsettings.json
            PortalUrl = _cfg.PortalUrl,
            ClientId = _cfg.ClientId,
            ClientSecret = _cfg.ClientSecret,
            Scope = _cfg.Scope,
            DbId = _cfg.DbId,
            ApiVersion = _cfg.ApiVersion,
            IgnoreSslErrors = _cfg.IgnoreSslErrors,
            Parallelism = _cfg.Parallelism,

            // operacje - z okna
            GrantPrivilege = _chkPriv.Checked,
            TargetUserBpsId = _txtBps.Text.Trim(),
            TargetUserName = _txtName.Text.Trim(),
            PrivilegeLevel = string.IsNullOrWhiteSpace(_cmbLevel.Text) ? "ReadOnly" : _cmbLevel.Text.Trim(),

            UpdateChoiceField = _chkField.Checked,
            ChoiceFieldMode = (_rbRemove.Checked ? ChoiceMode.Remove
                : _rbOverwrite.Checked ? ChoiceMode.Overwrite
                : ChoiceMode.Append).ToString(),
            OverwriteChoiceField = _rbOverwrite.Checked,
            ChoiceValueId = _txtValId.Text.Trim(),
            ChoiceValueName = _txtValName.Text.Trim(),
            PatchMode = _cmbMode.Text.Trim()
        };

        // Wygoda: mozna wkleic wartosc wprost z bazy w formacie "id#nazwa".
        var hash = cfg.ChoiceValueId.IndexOf('#');
        if (hash >= 0)
        {
            var namePart = cfg.ChoiceValueId[(hash + 1)..].Trim();
            cfg.ChoiceValueId = cfg.ChoiceValueId[..hash].Trim();
            if (string.IsNullOrWhiteSpace(cfg.ChoiceValueName)) cfg.ChoiceValueName = namePart;
        }

        var fld = _txtField.Text.Trim();
        if (int.TryParse(fld, out var fid)) cfg.ChoiceFieldId = fid;
        else if (!string.IsNullOrWhiteSpace(fld)) cfg.ChoiceFieldGuid = fld;

        return cfg;
    }

    private void SetBusy(bool busy)
    {
        _btnRun.Enabled = !busy;
        _progress.Style = busy ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
        _progress.Value = 0;
        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
    }
}
