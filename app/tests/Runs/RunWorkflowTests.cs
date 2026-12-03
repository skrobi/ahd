using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Services;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Dictionaries;
using Xunit;

namespace PzlEv.Tests.Runs;

/// <summary>Przebieg etapowy: wybór definicji, bramki, kolejny etap, potwierdzenie, ponowne wykonanie, reguły etapu.</summary>
public sealed class RunWorkflowTests
{
    private static RunStepRow Step(int no, string status, int errors = 0, int warnings = 0) =>
        new(1, no, $"Etap {no}", RunActions.Checks, status, null, null, null, errors, warnings, null);

    private static RunStepDefinition Def(string gate = RunGates.Confirm, bool approval = false, string action = RunActions.Checks, params RunElementSetting[] elements) =>
        new(1, "Etap", action, gate, approval, elements);

    [Fact]
    public void Gate_stops_on_error_waits_for_confirmation_of_warnings_and_approval_otherwise_done()
    {
        Assert.Equal(RunStepStatuses.Failed, RunWorkflowEngine.Gate(Def(), errors: 1, warnings: 0));
        Assert.Equal(RunStepStatuses.NeedsAction, RunWorkflowEngine.Gate(Def(), 0, 2));
        Assert.Equal(RunStepStatuses.Done, RunWorkflowEngine.Gate(Def(RunGates.Info), 0, 2));
        Assert.Equal(RunStepStatuses.NeedsAction, RunWorkflowEngine.Gate(Def(RunGates.Info, approval: true), 0, 0));
        Assert.Equal(RunStepStatuses.NeedsAction, RunWorkflowEngine.Gate(Def(RunGates.Info, action: RunActions.Approval), 0, 0));
        Assert.Equal(RunStepStatuses.Done, RunWorkflowEngine.Gate(Def(), 0, 0));
        Assert.Equal(RunStepStatuses.NeedsAction, RunWorkflowEngine.Gate(RunDefinitions.ActualsApproval(3), 0, 0));   // zatwierdzenie danych ACTUALS
    }

    [Fact]
    public void Next_step_runs_only_after_all_earlier_steps_are_done_and_pin_status_follows_steps()
    {
        RunStepRow[] waiting = [Step(1, RunStepStatuses.Done), Step(2, RunStepStatuses.Ready), Step(3, RunStepStatuses.Waiting)];
        RunStepRow[] stopped = [Step(1, RunStepStatuses.Done), Step(2, RunStepStatuses.NeedsAction, warnings: 1), Step(3, RunStepStatuses.Waiting)];
        RunStepRow[] failed = [Step(1, RunStepStatuses.Failed, errors: 2), Step(2, RunStepStatuses.Waiting)];
        RunStepRow[] done = [Step(1, RunStepStatuses.Done), Step(2, RunStepStatuses.Done, warnings: 1)];

        Assert.Equal(2, RunWorkflowEngine.Next(waiting)!.StepNo);
        Assert.Null(RunWorkflowEngine.Next(stopped));
        Assert.Null(RunWorkflowEngine.Next(failed));
        Assert.Null(RunWorkflowEngine.Next(done));
        Assert.Equal(RunStatuses.NeedsAction, RunWorkflowEngine.PinStatus(stopped));
        Assert.Equal(RunStatuses.Blocked, RunWorkflowEngine.PinStatus(failed));
        Assert.Equal(RunStatuses.Warnings, RunWorkflowEngine.PinStatus(done));
        Assert.Equal(RunStatuses.Ok, RunWorkflowEngine.PinStatus([Step(1, RunStepStatuses.Done)]));
        Assert.Equal(RunStatuses.Errors, RunWorkflowEngine.PinStatus([Step(1, RunStepStatuses.Done, errors: 1), Step(2, RunStepStatuses.Done, warnings: 1)]));   // błędy zaakceptowane
        Assert.StartsWith("wymaga akcji: etap 2 „Etap 2” – wymaga akcji; błędy 0, ostrzeżenia 1", RunWorkflowEngine.Summary(stopped));
        Assert.StartsWith("zakończony z ostrzeżeniami: wszystkie etapy (2) zakończone", RunWorkflowEngine.Summary(done));
    }

    [Fact]
    public void Confirm_step_needing_action_or_failed_and_rerun_marks_later_steps_stale()
    {
        RunStepRow[] steps = [Step(1, RunStepStatuses.Done), Step(2, RunStepStatuses.Done), Step(3, RunStepStatuses.NeedsAction), Step(4, RunStepStatuses.Waiting)];

        Assert.True(RunWorkflowEngine.CanConfirm(steps, 3));
        Assert.False(RunWorkflowEngine.CanConfirm(steps, 2));
        Assert.False(RunWorkflowEngine.CanConfirm(steps, 4));
        Assert.True(RunWorkflowEngine.CanConfirm([Step(1, RunStepStatuses.Failed, errors: 1), Step(2, RunStepStatuses.Waiting)], 1));   // akceptacja błędów
        Assert.False(RunWorkflowEngine.CanConfirm([Step(1, RunStepStatuses.Running)], 1));
        Assert.True(RunWorkflowEngine.CanRerun(steps, 2));
        Assert.False(RunWorkflowEngine.CanRerun(steps, 4));                              // jeszcze nie wykonany
        Assert.False(RunWorkflowEngine.CanRerun([Step(1, RunStepStatuses.Failed), Step(2, RunStepStatuses.Done)], 2));   // wcześniejszy z błędem
        Assert.Equal([(2, RunStepStatuses.Ready), (3, RunStepStatuses.Stale), (4, RunStepStatuses.Waiting)], RunWorkflowEngine.Rerun(steps, 2));
        RunStepRow[] rerun = [Step(1, RunStepStatuses.Done), Step(2, RunStepStatuses.Done), Step(3, RunStepStatuses.Stale)];
        Assert.Equal(3, RunWorkflowEngine.Next(rerun)!.StepNo);                         // nieaktualny – wykonywany dalej
    }

    [Fact]
    public void Step_rules_are_active_elements_with_active_rules_and_missing_names_are_reported()
    {
        RunRule[] library =
        [
            new("Netowanie", CheckLevel.Error, true, "SELECT 1"), new("Wyłączona", CheckLevel.Warning, false, "SELECT 1"), new("Odznaczona", CheckLevel.Warning, true, "SELECT 1"),
        ];
        var step = Def(RunGates.Confirm, false, RunActions.Checks,
            new RunElementSetting("netowanie "), new RunElementSetting("Wyłączona"), new RunElementSetting("Odznaczona", Active: false), new RunElementSetting("Usunięta"));

        var (rules, missing) = RunWorkflowEngine.Rules(step, library);

        Assert.Equal(["Netowanie"], rules.Select(r => r.Name));
        Assert.Equal(["Usunięta"], missing);
    }

    private static RunDefinitionHeaderRow Header(string code, string type, bool active = true) => new(code, type, active, null);

    [Fact]
    public void Program_gets_assigned_template_else_default_for_type_else_built_in()
    {
        RunDefinitionHeaderRow[] headers =
        [
            Header(RunDefinitions.InternalCode, RunRules.AllTypes), Header("CAS", "CAS"), Header("Specjalny", "SAC"), Header("Bez etapów", "SAC"),
            Header("Wyłączony", "WEWNETRZNY", active: false),
        ];
        RunStepRowData[] steps =
        [
            .. new[] { RunDefinitions.InternalCode, "CAS", "Specjalny", "Wyłączony" }.Select(d => new RunStepRowData(d, 2, "Kontrole", RunActions.Checks, RunGates.Confirm, false, null)),
            new("CAS", 1, "Przypięcie", RunActions.Pin, RunGates.Info, false, null),
        ];
        RunStepElementRow[] elements = [new("CAS", "Kontrole", "Skok przyrostu kosztu", true), new("CAS", "Inny etap", "x", true)];

        var cas = RunDefinitions.For(headers, steps, elements, null, "CAS");

        Assert.Equal("CAS", cas.Code);
        // Szablon zapisany przed etapem Weryfikacja programu – dostaje go jako etap 1, dalsze etapy o jeden dalej.
        Assert.Equal([(1, "Weryfikacja programu", RunActions.Verify), (2, "Przypięcie", RunActions.Pin), (3, "Kontrole", RunActions.Checks)],
            cas.Steps.Select(s => (s.No, s.Name, s.Action)));
        Assert.Equal(new RunElementSetting("Skok przyrostu kosztu"), Assert.Single(cas.Steps[2].Elements));
        Assert.Equal("Specjalny", RunDefinitions.For(headers, steps, elements, "specjalny", "CAS").Code);              // wybrany w programie
        Assert.Equal("Specjalny", RunDefinitions.For(headers, steps, elements, null, "SAC").Code);                     // typ przed „Wszystkie”
        Assert.Equal(RunDefinitions.InternalCode, RunDefinitions.For(headers, steps, elements, null, "WEWNETRZNY").Code);
        Assert.Equal(RunDefinitions.InternalCode, RunDefinitions.For(headers, steps, elements, "Wyłączony", "WEWNETRZNY").Code);   // nieaktywny – domyślny
        Assert.Equal("CAS", RunDefinitions.For(headers, steps, elements, "Bez etapów", "CAS").Code);                   // bez etapów – domyślny
        Assert.Equal(["CAS", "Specjalny", RunDefinitions.InternalCode], RunDefinitions.Available(headers, steps).Select(h => h.Code));
        Assert.True(RunDefinitions.For([], [], [], "X", "SAC").BuiltIn);
        var restored = RunWorkflowEngine.Deserialize(RunWorkflowEngine.Serialize(cas))!;
        Assert.Equal(cas.Steps.Count, restored.Steps.Count);
        Assert.Equal(cas.Steps[2].Elements, restored.Steps[2].Elements);
    }

    [Fact]
    public void Template_structure_requires_fixed_steps_first_and_checks_in_validation_steps()
    {
        Assert.Empty(RunDefinitions.Validate(RunDefinitions.Starters[0]));
        var rule = RunRules.EvStarters[0].Name;
        var broken = new RunDefinition(" ", RunRules.AllTypes,
        [
            RunDefinitions.FixedSteps[0],
            RunDefinitions.FixedSteps[2] with { No = 2 },
            RunDefinitions.FixedSteps[1] with { No = 3 },
            new(3, "Walidacja", RunActions.Checks, RunGates.Confirm, false, [new(rule, Active: false)]),
            new(4, "walidacja", RunActions.Checks, RunGates.Confirm, false, [new("Nieznana"), new(rule), new(rule.ToUpperInvariant())]),
            new(5, "Zatwierdzenie", RunActions.Approval, RunGates.Confirm, true, [new(rule)]),
            RunDefinitions.ActualsApproval(6),
            RunDefinitions.ActualsApproval(7) with { Name = "Zatwierdzenie ACTUALS 2" },
            RunDefinitions.EtcApproval(8),
            RunDefinitions.EtcApproval(9) with { Name = "Estymacje CAM 2" },
        ]);

        var issues = RunDefinitions.Validate(broken).Select(i => i.Message).ToList();

        Assert.Contains("Szablon bez nazwy", issues);
        Assert.Contains($"Etap stały „{RunActions.Import}” – dokładnie jeden, jako etap 2", issues);
        Assert.Contains($"Etap stały „{RunActions.Pin}” – dokładnie jeden, jako etap 3", issues);
        Assert.DoesNotContain($"Etap stały „{RunActions.Verify}” – dokładnie jeden, jako etap 1", issues);
        Assert.Contains($"Etap stały „{RunActions.Verify}” – dokładnie jeden, jako etap 1",
            RunDefinitions.Validate(RunDefinitions.Starters[0] with { Steps = RunDefinitions.Starters[0].Steps.Skip(1).ToList() }).Select(i => i.Message));
        Assert.Contains("Etap „Walidacja” bez reguł – zaznacz reguły albo usuń etap", issues);
        Assert.Contains("Nazwa etapu „walidacja” powtórzona", issues);
        Assert.Contains("Nieznana reguła „Nieznana” – nie ma jej w regułach walidacji", issues);
        Assert.Contains($"Reguła „{rule}” dwa razy w etapie „walidacja”", issues);
        Assert.Contains("Etap „Zatwierdzenie” (Zatwierdzenie) nie ma reguł – reguły tylko w etapach walidacji", issues);
        Assert.Contains($"Klocek „{RunActions.ApproveActuals}” – najwyżej jeden w szablonie", issues);
        Assert.Contains($"Klocek „{RunActions.ApproveEtc}” – najwyżej jeden w szablonie", issues);
        Assert.Empty(RunDefinitions.Validate(RunDefinitions.Starters[0] with
            { Steps = [.. RunDefinitions.StandardSteps.Take(4), RunDefinitions.ActualsApproval(5), RunDefinitions.EtcApproval(6)] }));
        Assert.Equal(RunStepStatuses.NeedsAction, RunWorkflowEngine.Gate(RunDefinitions.EtcApproval(6), 0, 0));   // czeka na finansistę
        var misplaced = RunDefinitions.Validate(RunDefinitions.Starters[0] with
            { Steps = [.. RunDefinitions.StandardSteps.Take(5), RunDefinitions.StandardSteps[5] with { Condition = RunConditions.Closing, Notify = true }] }).Select(i => i.Message).ToList();
        Assert.Contains("Etap „Zatwierdzenie analityka” (Zatwierdzenie) – warunek „Przebieg zamykający” tylko w klockach Uruchomienie ETC i Zatwierdzenie ETC", misplaced);
        Assert.Contains("Etap „Zatwierdzenie analityka” (Zatwierdzenie) – powiadomienie CAM tylko w klockach Uruchomienie ETC i Zatwierdzenie ETC", misplaced);
        Assert.Empty(RunDefinitions.Validate(RunDefinitions.Starters[0] with { Steps = [.. RunDefinitions.StandardSteps.Take(4), RunDefinitions.ActualsApproval(5)] }));
        Assert.Empty(RunDefinitions.Validate(broken with { Code = "X", Steps = [.. RunDefinitions.FixedSteps, new(4, "W", RunActions.Checks, RunGates.Confirm, false, [new("Własna")])] },
            ["Własna"]));   // reguła ze słownika „Reguły walidacji”
    }

    [Fact]
    public void Template_rows_round_trip_and_replace_keeps_row_ids_of_same_keys()
    {
        var starter = RunDefinitions.Starters[1] with
        {
            Steps = [.. RunDefinitions.Starters[1].Steps.Select(s => s.No == 4 ? s with { Elements = [new("Skok przyrostu kosztu"), new("Odznaczona", Active: false)] } : s)],
        };
        var header = RunDefinitionRows.Headers([new DictRow(1, 1, RunDefinitionRows.Header(starter, isActive: true))]).Single();
        var steps = RunDefinitionRows.Steps(RunDefinitionRows.StepValues(starter).Select(v => new DictRow(null, null, v)));
        var elements = RunDefinitionRows.Elements(RunDefinitionRows.ElementValues(starter).Select(v => new DictRow(null, null, v)));

        var built = RunDefinitions.Build(header, steps, elements);

        Assert.Equal((starter.Code, "CAS", true), (header.Code, header.ProjectType, header.IsActive));
        Assert.Equal(starter.Steps.Select(s => (s.No, s.Name, s.Action, s.WarningGate, s.Approval)), built.Steps.Select(s => (s.No, s.Name, s.Action, s.WarningGate, s.Approval)));
        Assert.Equal(starter.Steps.SelectMany(s => s.Elements), built.Steps.SelectMany(s => s.Elements));

        var spec = GlobalDictionaries.Get(GlobalDictionaries.RunSteps);
        DictRow Step(long id, string definition, int no, string name) => new(id, 1, new Dictionary<string, string?>
            { ["Definicja"] = definition, ["Kolejność"] = no.ToString(), ["Etap"] = name, ["Akcja"] = RunActions.Checks, ["Bramka WARNING"] = RunGates.Confirm, ["Zatwierdzenie"] = "nie", ["Opis"] = null });
        DictRow[] current = [Step(1, "CAS", 1, "A"), Step(2, "CAS", 2, "B"), Step(3, "CAS", 3, "C"), Step(4, "Inny", 1, "A")];
        var (working, removed) = RunDefinitionRows.Replace(spec, current, "cas", [Step(0, "CAS", 1, "X").Values, Step(0, "CAS", 2, "B").Values]);

        Assert.Equal([4L, 1L, 2L], working.Select(r => r.RowId ?? 0));
        Assert.Equal("X", working[1]["Etap"]);
        Assert.Equal([3L], removed.Select(r => r.RowId ?? 0));
    }

    /// <summary>Klocek „Zatwierdzenie ETC” w słowniku „Etapy przebiegów” (kolumny Warunek, Powiadomienie CAM) i cykl estymacji programu z jego warunku.</summary>
    [Fact]
    public void Etc_approval_condition_and_notification_round_trip_and_set_weekly_or_monthly_cycle()
    {
        var weekly = new RunDefinition("Tygodniowy", RunRules.AllTypes,
            [.. RunDefinitions.FixedSteps, RunDefinitions.ActualsApproval(4), RunDefinitions.EtcApproval(5, RunConditions.Always, notify: true)]);
        var header = new RunDefinitionHeaderRow(weekly.Code, weekly.ProjectType, true, null);
        var values = RunDefinitionRows.StepValues(weekly);
        var rows = values.Select(v => new DictRow(null, null, v)).ToList();

        var read = RunDefinitions.Build(header, RunDefinitionRows.Steps(rows), []);

        Assert.Equal([null, null, null, null, null], values.Select(v => v["Warunek"]));                    // „Każdy przebieg” – puste
        Assert.Equal([null, null, null, null, "tak"], values.Select(v => v["Powiadomienie CAM"]));          // tylko w Zatwierdzeniu ETC
        Assert.Equal((RunConditions.Always, true), (read.Steps[4].Condition, read.Steps[4].Notify));
        Assert.True(RunDefinitions.CamWeekly(read));
        var monthly = weekly with { Steps = [.. RunDefinitions.FixedSteps, RunDefinitions.EtcApproval(4)] };
        Assert.Equal((RunConditions.Closing, true, false), (monthly.Steps[3].Condition, monthly.Steps[3].Notify, RunDefinitions.CamWeekly(monthly)));   // domyślnie – miesięczny, z powiadomieniem
        Assert.False(RunDefinitions.CamWeekly(RunDefinitions.BuiltIn));                                                                                // bez klocka – miesięczny
        Assert.Equal((true, false, true), (monthly.Steps[3].RunsIn(closingWeek: true), monthly.Steps[3].RunsIn(closingWeek: false), read.Steps[4].RunsIn(false)));
        Assert.Empty(RunDefinitions.Validate(weekly));
        Assert.False(RunDefinitions.Build(header, RunDefinitionRows.Steps([.. rows.Select(r => new DictRow(null, null,
            r.Values.ToDictionary(v => v.Key, v => v.Key == "Powiadomienie CAM" && v.Value is not null ? "nie" : v.Value)))]), []).Steps[4].Notify);
    }

    [Fact]
    public void Period_close_is_last_runs_only_in_closing_week_and_waits_for_approval()
    {
        var definition = new RunDefinition("Zamykający", RunRules.AllTypes, [.. RunDefinitions.FixedSteps, RunDefinitions.ActualsApproval(4), RunDefinitions.PeriodClose(5)]);
        var header = new RunDefinitionHeaderRow(definition.Code, definition.ProjectType, true, null);
        var values = RunDefinitionRows.StepValues(definition);

        var read = RunDefinitions.Build(header, RunDefinitionRows.Steps([.. values.Select(v => new DictRow(null, null, v))]), []);
        // Wiersz bez warunku (np. wpisany ręcznie w słowniku) – klocek i tak tylko w przebiegu zamykającym.
        var bare = RunDefinitions.Build(header, RunDefinitionRows.Steps([.. values.Select(v => new DictRow(null, null,
            v.ToDictionary(c => c.Key, c => c.Key == "Warunek" ? null : c.Value)))]), []);

        Assert.Empty(RunDefinitions.Validate(definition));
        Assert.Equal((RunActions.ClosePeriod, RunConditions.Closing, true), (read.Steps[4].Action, read.Steps[4].Condition, read.Steps[4].NeedsApproval));
        Assert.Equal((true, false), (bare.Steps[4].RunsIn(closingWeek: true), bare.Steps[4].RunsIn(closingWeek: false)));
        Assert.True(RunActions.IsSystem(RunActions.ClosePeriod));
        var reconcile = RunDefinitions.Reconciliation(3);
        Assert.Equal((RunActions.Reconcile, RunGates.Confirm, false, true), (reconcile.Action, reconcile.WarningGate, reconcile.NeedsApproval, RunActions.IsSystem(reconcile.Action)));
        Assert.Equal((RunStepStatuses.NeedsAction, RunStepStatuses.Failed, RunStepStatuses.Done),
            (RunWorkflowEngine.Gate(reconcile, 0, 1), RunWorkflowEngine.Gate(reconcile, 1, 0), RunWorkflowEngine.Gate(reconcile, 0, 0)));   // WARNING – potwierdzenie
        Assert.Empty(RunDefinitions.Validate(definition with { Steps = [.. RunDefinitions.FixedSteps, RunDefinitions.Reconciliation(4), RunDefinitions.PeriodClose(5)] }));
        Assert.Contains(RunDefinitions.Validate(definition with { Steps = [.. RunDefinitions.FixedSteps, RunDefinitions.PeriodClose(4), RunDefinitions.ActualsApproval(5)] }),
            i => i.Message.StartsWith("Klocek „Zamknięcie okresu” – tylko jako ostatni etap"));
        Assert.Contains(RunDefinitions.Validate(definition with { Steps = [.. RunDefinitions.FixedSteps, RunDefinitions.PeriodClose(4), RunDefinitions.PeriodClose(5) with { Name = "Drugie" }] }),
            i => i.Message == "Klocek „Zamknięcie okresu” – najwyżej jeden w szablonie");
    }

    [Fact]
    public void Built_in_definition_checks_actuals_then_ev_starter_rules_and_ends_with_approval()
    {
        var builtIn = RunDefinitions.BuiltIn;

        Assert.Equal(RunRules.ActualsStarters.Select(r => r.Name), builtIn.Steps[3].Elements.Select(e => e.Element));
        Assert.Equal(RunRules.EvStarters.Select(r => r.Name), builtIn.Steps[4].Elements.Select(e => e.Element));
        Assert.DoesNotContain(builtIn.Steps.SelectMany(s => s.Elements), e => e.Element == RunRules.ReconciliationExample.Name);   // przykład – poza szablonami
        Assert.Empty(RunDefinitions.Validate(builtIn));
        Assert.Equal([RunActions.Verify, RunActions.Import, RunActions.Pin], builtIn.Steps.Take(3).Select(s => s.Action));
        Assert.True(builtIn.Steps[^1].NeedsApproval);
    }

    [Fact]
    public void Definition_dictionaries_validate_default_type_step_names_and_elements()
    {
        DictRow Row(params (string Column, string? Value)[] values) => new(null, null, values.ToDictionary(v => v.Column, v => v.Value));
        var definitions = DictionaryValidator.Validate(GlobalDictionaries.Get(GlobalDictionaries.RunDefinitionHeaders),
        [
            Row(("Definicja", "A"), ("Typ programu", "CAS"), ("Program", null), ("Przebieg", "Każdy"), ("Aktywna", "tak"), ("Opis", null)),
            Row(("Definicja", "B"), ("Typ programu", "CAS"), ("Program", null), ("Przebieg", "Każdy"), ("Aktywna", "tak"), ("Opis", null)),
            Row(("Definicja", "C"), ("Typ programu", "CAS"), ("Program", null), ("Przebieg", "Każdy"), ("Aktywna", "nie"), ("Opis", null)),
        ]);
        var steps = DictionaryValidator.Validate(GlobalDictionaries.Get(GlobalDictionaries.RunSteps),
        [
            Row(("Definicja", "A"), ("Kolejność", "1"), ("Etap", "Kontrole"), ("Akcja", RunActions.Checks), ("Bramka WARNING", RunGates.Confirm), ("Zatwierdzenie", "nie"), ("Opis", null)),
            Row(("Definicja", "A"), ("Kolejność", "2"), ("Etap", "kontrole"), ("Akcja", RunActions.Checks), ("Bramka WARNING", RunGates.Confirm), ("Zatwierdzenie", "nie"), ("Opis", null)),
        ]);
        var elements = DictionaryValidator.Validate(GlobalDictionaries.Get(GlobalDictionaries.RunStepElements),
        [
            Row(("Definicja", "A"), ("Etap", "Kontrole"), ("Element", "Nieznana"), ("Aktywny", "tak"), ("Opis", null)),
            Row(("Definicja", "A"), ("Etap", "Kontrole"), ("Element", " "), ("Aktywny", "tak"), ("Opis", null)),
        ]);

        Assert.Single(definitions, i => i.Level == CheckLevel.Error && i.Message.StartsWith("Aktywny szablon „A” jest już domyślny dla typu programu CAS"));
        Assert.Single(steps, i => i.Level == CheckLevel.Error && i.Message.StartsWith("Etap „kontrole” już jest"));
        Assert.Equal(1, elements.Count(i => i.Level == CheckLevel.Error));   // pusty element; nieznana reguła – zapis szablonu (RunDefinitions.Validate)
    }

    [Fact]
    public void Program_points_to_template_by_id_so_template_can_be_renamed()
    {
        var headers = new List<RunDefinitionHeaderRow> { new("Nowa nazwa", RunRules.AllTypes, true, null, 42), new("Inny", RunRules.AllTypes, true, null, 7) };
        var steps = RunDefinitions.StandardSteps.SelectMany(s => new[] { "Nowa nazwa", "Inny" }.Select(d => new RunStepRowData(d, s.No, s.Name, s.Action, s.WarningGate, s.Approval, null))).ToList();
        var chosen = RunDefinitions.For(headers, steps, [], "42", "CAS");
        Assert.Equal(("Nowa nazwa", (long?)42), (chosen.Code, chosen.Id));
        Assert.Equal("Inny", RunDefinitions.For(headers, steps, [], "inny", "CAS").Code);      // wybór sprzed identyfikatorów – nazwa
        Assert.True(headers[0].IsAssigned(" 42 "));
        Assert.False(headers[0].IsAssigned("4"));
        Assert.Equal("42", RunDefinitions.AssignmentValue(headers[0]));
        Assert.Equal("Nowa nazwa", RunDefinitions.AssignedName(headers, "42"));
        Assert.Equal("Usunięty", RunDefinitions.AssignedName(headers, "Usunięty"));
    }

    [Fact]
    public void Renaming_template_keeps_row_ids_of_header_and_steps()
    {
        var spec = GlobalDictionaries.Get(GlobalDictionaries.RunSteps);
        var definition = new RunDefinition("Stara", RunRules.AllTypes, RunDefinitions.StandardSteps);
        var current = RunDefinitionRows.StepValues(definition).Select((v, i) => new DictRow(100 + i, 1, v))
            .Append(new DictRow(999, 1, RunDefinitionRows.StepValues(definition with { Code = "Obcy" })[0])).ToList();
        var (working, removed) = RunDefinitionRows.Replace(spec, current, "Nowa", RunDefinitionRows.StepValues(definition with { Code = "Nowa" }), previous: "Stara");
        Assert.Empty(removed);
        Assert.Equal(current.Select(r => r.RowId).Order(), working.Select(r => r.RowId).Order());
        Assert.All(working.Where(r => r.RowId != 999), r => Assert.Equal("Nowa", r["Definicja"]));
        Assert.Equal("Obcy", working.Single(r => r.RowId == 999)["Definicja"]);

        var headerSpec = GlobalDictionaries.Get(GlobalDictionaries.RunDefinitionHeaders);
        var header = new DictRow(5, 3, RunDefinitionRows.Header(definition, true));
        var renamed = RunDefinitionRows.Replace(headerSpec, [header], "Nowa", [RunDefinitionRows.Header(definition with { Code = "Nowa" }, true)], "Stara");
        Assert.Equal((5L, "Nowa"), (Assert.Single(renamed.Working).RowId!.Value, renamed.Working[0]["Definicja"]));
    }

    [Fact]
    public void Start_etc_comes_before_etc_approval_with_the_same_cycle()
    {
        RunDefinition Of(params RunStepDefinition[] extra) => new("E", RunRules.AllTypes, [.. RunDefinitions.FixedSteps, .. extra]);
        Assert.Empty(RunDefinitions.Validate(Of(RunDefinitions.EtcStart(4), RunDefinitions.EtcApproval(5))).Where(i => i.Level == CheckLevel.Error));
        Assert.Contains(RunDefinitions.Validate(Of(RunDefinitions.EtcApproval(4), RunDefinitions.EtcStart(5))), i => i.Message.StartsWith("Klocek „Uruchomienie ETC” – przed"));
        Assert.Contains(RunDefinitions.Validate(Of(RunDefinitions.EtcStart(4, RunConditions.Always), RunDefinitions.EtcApproval(5))), i => i.Message.Contains("ten sam warunek"));
        Assert.Contains(RunDefinitions.Validate(Of(RunDefinitions.EtcStart(4), RunDefinitions.EtcStart(5) with { Name = "Drugi" })), i => i.Message.StartsWith("Klocek „Uruchomienie ETC” – najwyżej jeden"));
        Assert.True(RunDefinitions.CamWeekly(Of(RunDefinitions.EtcStart(4, RunConditions.Always))));
        Assert.False(RunDefinitions.CamWeekly(Of(RunDefinitions.EtcStart(4))));
    }

    /// <summary>Błędu Weryfikacji programu i Importu źródeł nie można zaakceptować – przebieg odrzucony; błąd etapu walidacji – można.</summary>
    [Fact]
    public void Verify_and_import_errors_reject_the_run_and_cannot_be_accepted()
    {
        RunStepRow Step(int no, string action, string status) => new(1, no, action, action, status, null, null, null, status == RunStepStatuses.Failed ? 1 : 0, 0, null);
        IReadOnlyList<RunStepRow> verify = [Step(1, RunActions.Verify, RunStepStatuses.Failed), Step(2, RunActions.Import, RunStepStatuses.Waiting)];
        IReadOnlyList<RunStepRow> import = [Step(1, RunActions.Verify, RunStepStatuses.Done), Step(2, RunActions.Import, RunStepStatuses.Failed)];
        IReadOnlyList<RunStepRow> checks = [.. import.Take(1), Step(2, RunActions.Import, RunStepStatuses.Done), Step(3, RunActions.Checks, RunStepStatuses.Failed)];

        Assert.False(RunWorkflowEngine.CanConfirm(verify, 1));
        Assert.False(RunWorkflowEngine.CanConfirm(import, 2));
        Assert.True(RunWorkflowEngine.CanConfirm(checks, 3));
        Assert.True(RunWorkflowEngine.CanRerun(verify, 1));                                  // po poprawie – „Wykonaj ponownie”
        Assert.True(RunWorkflowEngine.CanRerun(import, 2));
        Assert.Equal(RunStatuses.Blocked, RunWorkflowEngine.PinStatus(import));
        Assert.True(RunActions.Rejects(RunActions.Verify) && RunActions.Rejects(RunActions.Import) && !RunActions.Rejects(RunActions.Checks));
        Assert.True(RunDefinitions.IsFixed(RunActions.Verify));
    }
}
