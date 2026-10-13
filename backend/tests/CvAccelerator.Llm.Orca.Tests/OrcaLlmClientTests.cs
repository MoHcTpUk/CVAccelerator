using System.Text.Json.Nodes;
using CvAccelerator.Core.Processes;
using Microsoft.Extensions.Logging;

namespace CvAccelerator.Llm.Orca.Tests;

public sealed class OrcaLlmClientTests : IDisposable
{
    private readonly OrcaHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task Success_RunsFullSequence_ReturnsFileContent_AndCleansUp()
    {
        var result = await _h.RunAsync();

        result.Content.ShouldBe(OrcaHarness.AdaptedJson);
        _h.Orca.Commands.ShouldBe(
        [
            "status",
            "terminal create",
            "orchestration run-create",
            "orchestration worker-start",
            "orchestration check --wait",
            "orchestration check --ack",
            "orchestration worker-release",
            "terminal close",
        ]);
        FakeOrca.Arg(_h.Orca.CallsOf("orchestration check")[1], "--ack").ShouldBe(Fixtures.DeliveryId);
        FakeOrca.Arg(_h.Orca.CallsOf("orchestration worker-release")[0], "--dispatch").ShouldBe(Fixtures.DispatchId);
        FakeOrca.Arg(_h.Orca.CallsOf("terminal close")[0], "--terminal").ShouldBe(Fixtures.Coordinator);
        _h.Orca.CallsOf("terminal close")[0].Arguments.ShouldContain("--tab");
        Directory.EnumerateFileSystemEntries(_h.JobsDirectory).ShouldBeEmpty();
        _h.Logger.Warnings.ShouldBeEmpty();
        _h.Progress.Values.ShouldBe(["Агент запущен"]);
    }

    [Fact]
    public async Task Success_ReturnsSummaryFile()
    {
        _h.WorkerSummary = "1. **Summary rewritten** — .NET focus\n";

        var result = await _h.RunAsync();

        result.Summary.ShouldBe("1. **Summary rewritten** — .NET focus");
    }

    [Fact]
    public async Task Success_WithoutSummaryFile_FallsBackToWorkerDoneBody()
    {
        var result = await _h.RunAsync();

        result.Summary.ShouldNotBeNull().ShouldStartWith("Read input.json");
    }

    [Fact]
    public async Task Spec_AllowsOnlyOutputAndSummaryFiles()
    {
        await _h.RunAsync();

        var spec = FakeOrca.Arg(_h.Orca.CallsOf("orchestration worker-start")[0], "--spec").ShouldNotBeNull();
        spec.ShouldContain("The only files you may write are ");
        spec.ShouldContain($"adapted-cv.json and the report ");
        spec.ShouldContain($"summary.md; do not create or modify any other files.");
    }

    [Fact]
    public async Task Success_KeepExchangeDirectories_LeavesFolder()
    {
        _h.Options.KeepExchangeDirectories = true;

        await _h.RunAsync();

        var job = Directory.EnumerateDirectories(_h.JobsDirectory).ShouldHaveSingleItem();
        Path.GetFileName(job).ShouldMatch("^job-1-[0-9a-f]{8}$");
        File.ReadAllText(Path.Combine(job, "instructions.md")).ShouldBe(_h.Request().Prompt);
        File.ReadAllText(Path.Combine(job, "vacancy.txt")).ShouldBe(OrcaHarness.VacancyText);
        File.ReadAllText(Path.Combine(job, "base-cv.json")).ShouldBe("{\"basics\":{}}");
        File.ReadAllText(Path.Combine(job, "adapted-cv.json")).ShouldBe(OrcaHarness.AdaptedJson);
    }

    [Fact]
    public async Task Arguments_FollowProtocol()
    {
        await _h.RunAsync();

        foreach (var call in _h.Orca.Calls)
        {
            call.FileName.ShouldBe("orca");
            call.Arguments[^1].ShouldBe("--json");
        }

        var selector = $"path:{_h.Workspace}";
        var terminal = _h.Orca.CallsOf("terminal create").Single();
        FakeOrca.Arg(terminal, "--worktree").ShouldBe(selector);
        FakeOrca.Arg(terminal, "--title").ShouldBe("CV Accelerator job-1");

        var run = _h.Orca.CallsOf("orchestration run-create").Single();
        FakeOrca.Arg(run, "--objective").ShouldBe("cv-accelerator job-1");
        FakeOrca.Arg(run, "--from").ShouldBe(Fixtures.Coordinator);

        var start = _h.Orca.CallsOf("orchestration worker-start").Single();
        FakeOrca.Arg(start, "--agent").ShouldBe("claude");
        FakeOrca.Arg(start, "--model").ShouldBe("claude-sonnet-5-5");
        FakeOrca.Arg(start, "--worktree").ShouldBe(selector);
        FakeOrca.Arg(start, "--run").ShouldBe(Fixtures.RunId);
        FakeOrca.Arg(start, "--from").ShouldBe(Fixtures.Coordinator);
        FakeOrca.Arg(start, "--timeout-ms").ShouldBe("180000");
        start.Timeout.ShouldBe(TimeSpan.FromMinutes(3.5));

        var check = _h.Orca.CallsOf("orchestration check")[0];
        FakeOrca.Arg(check, "--terminal").ShouldBe(Fixtures.Coordinator);
        FakeOrca.Arg(check, "--run").ShouldBe(Fixtures.RunId);
        FakeOrca.Arg(check, "--types").ShouldBe("worker_done,escalation,question");
        FakeOrca.Arg(check, "--timeout-ms").ShouldBe("1000");
        check.Timeout.ShouldBe(TimeSpan.FromSeconds(6));
    }

    [Fact]
    public async Task Spec_ContainsExchangeFolderAndOutputFile_ButNoData()
    {
        await _h.RunAsync();

        var spec = FakeOrca.Arg(_h.Orca.CallsOf("orchestration worker-start").Single(), "--spec")!;
        spec.ShouldContain(_h.JobsDirectory + Path.DirectorySeparatorChar + "job-1-");
        spec.ShouldContain("instructions.md");
        spec.ShouldContain("adapted-cv.json");
        spec.ShouldContain("worker_done");

        foreach (var call in _h.Orca.Calls)
            string.Join('\n', call.Arguments).ShouldNotContain("SECRET-VACANCY-MARKER");
    }

    [Fact]
    public async Task Environment_RemovesOrcaVariables()
    {
        var name = $"ORCA_TEST_{Guid.NewGuid():N}";
        Environment.SetEnvironmentVariable(name, "inherited");
        Environment.SetEnvironmentVariable("CVACC_KEEP_" + name, "kept");
        try
        {
            await _h.RunAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
            Environment.SetEnvironmentVariable("CVACC_KEEP_" + name, null);
        }

        foreach (var call in _h.Orca.Calls)
        {
            call.Environment.ShouldNotBeNull();
            call.Environment.ShouldContainKeyAndValue(name, null);
            call.Environment.ShouldNotContainKey("CVACC_KEEP_" + name);
            call.Environment.Keys.ShouldAllBe(k => k.StartsWith("ORCA_", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task OutcomeFailed_ThrowsWithSubject_AndReleases()
    {
        _h.WorkerOutput = null;
        _h.Orca.Clear("orchestration check").On("orchestration check", (spec, _) => Task.FromResult(OrcaHarness.Ok(
            spec.Arguments.Contains("--wait")
                ? _h.WorkerDone("check-worker-done-failed.json")
                : Fixtures.Read("check-ack-empty.json"))));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Агент сообщил о неудаче: spike: requested failure");
        ex.Step.ShouldBe("adapt");
        ex.Details.ShouldNotBeNull().ShouldContain("failure path");
        _h.Orca.Commands.ShouldContain("orchestration worker-release");
        _h.Orca.Commands.ShouldNotContain("orchestration worker-stop");
        _h.Orca.Commands[^1].ShouldBe("terminal close");
        Directory.EnumerateFileSystemEntries(_h.JobsDirectory).ShouldBeEmpty();
    }

    [Fact]
    public async Task SucceededWithoutFile_Throws_AndReleases()
    {
        _h.WorkerOutput = null;

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Агент завершил работу, но не создал файл adapted-cv.json");
        _h.Orca.Commands.ShouldContain("orchestration worker-release");
        _h.Orca.Commands.ShouldNotContain("orchestration worker-stop");
    }

    [Fact]
    public async Task Deadline_ReadsTranscript_StopsAndReleases()
    {
        _h.Options.WorkerTimeout = TimeSpan.FromMilliseconds(300);
        _h.Orca.Clear("orchestration check").On("orchestration check", async (_, ct) =>
        {
            await Task.Delay(20, ct);
            return OrcaHarness.Ok(Fixtures.Read("check-timeout-empty.json"));
        });
        _h.Orca.Clear("orchestration worker-read").On("orchestration worker-read", Fixtures.ForOurDispatch("worker-read-before-stop.json"));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Агент не завершил работу за 1 с; задача остановлена");
        ex.Details.ShouldNotBeNullOrWhiteSpace();
        var tail = _h.Orca.Commands.SkipWhile(c => c != "orchestration worker-read").ToList();
        tail.ShouldBe(["orchestration worker-read", "orchestration worker-stop", "orchestration worker-release", "terminal close"]);
        FakeOrca.Arg(_h.Orca.CallsOf("orchestration worker-stop")[0], "--dispatch").ShouldBe(Fixtures.DispatchId);
        _h.Orca.Commands.ShouldContain("orchestration worker-show");
        Directory.EnumerateFileSystemEntries(_h.JobsDirectory).ShouldBeEmpty();
    }

    [Fact]
    public async Task Deadline_FromRequestTimeout_OverridesOptions()
    {
        _h.Orca.Clear("orchestration check").On("orchestration check", async (_, ct) =>
        {
            await Task.Delay(20, ct);
            return OrcaHarness.Ok(Fixtures.Read("check-timeout-empty.json"));
        });

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() =>
            _h.Client().CompleteAsync(_h.Request() with { Timeout = TimeSpan.FromMilliseconds(100) }, TestContext.Current.CancellationToken));

        ex.Message.ShouldStartWith("Агент не завершил работу за 1 с");
    }

    [Fact]
    public async Task WaitSlice_IsCappedByRemainingTime_AndReportsProgress()
    {
        _h.Options.WaitSlice = TimeSpan.FromMinutes(1);
        var checks = 0;
        _h.Orca.Clear("orchestration check").On("orchestration check", (spec, _) =>
        {
            if (!spec.Arguments.Contains("--wait"))
                return Task.FromResult(OrcaHarness.Ok(Fixtures.Read("check-ack-empty.json")));
            return Task.FromResult(OrcaHarness.Ok(++checks < 3 ? Fixtures.Read("check-timeout-empty.json") : _h.WorkerDone()));
        });

        await _h.Client().CompleteAsync(_h.Request() with { Timeout = TimeSpan.FromSeconds(30) }, TestContext.Current.CancellationToken);

        var slice = long.Parse(FakeOrca.Arg(_h.Orca.CallsOf("orchestration check")[0], "--timeout-ms")!, System.Globalization.CultureInfo.InvariantCulture);
        slice.ShouldBeInRange(29_000, 30_000);
        _h.Progress.Values.ShouldBe(["Агент запущен", "Агент работает: 0 мин", "Агент работает: 0 мин"]);
        _h.Orca.CallsOf("orchestration worker-show").Count.ShouldBe(2);
    }

    [Fact]
    public async Task TurnEndedWithoutWorkerDone_TwoObservations_FailsWithoutDeadline()
    {
        _h.Orca.Clear("orchestration check").On("orchestration check", (_, _) =>
            Task.FromResult(OrcaHarness.Ok(Fixtures.Read("check-timeout-empty.json"))));
        _h.Orca.Clear("orchestration worker-show").On("orchestration worker-show", Fixtures.ForOurDispatch("worker-show-turn-ended-no-worker-done.json"));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldStartWith(
            "Агент завершил работу, не сообщив результат. Последний ответ агента: There's an issue with the selected model");
        ex.Details!.ShouldContain("assistant: There's an issue");
        _h.Orca.Commands.Skip(4).ShouldBe(
        [
            "orchestration check --wait",
            "orchestration worker-show",
            "orchestration check --wait",
            "orchestration worker-show",
            "orchestration worker-read",
            "orchestration worker-stop",
            "orchestration worker-release",
            "terminal close",
        ]);
        var checks = _h.Orca.CallsOf("orchestration check");
        FakeOrca.Arg(checks[0], "--timeout-ms").ShouldBe("1000");
        FakeOrca.Arg(checks[1], "--timeout-ms").ShouldBe("200");
    }

    [Fact]
    public async Task TurnEnded_OnceThenWorking_KeepsWaiting()
    {
        var waits = 0;
        _h.Orca.Clear("orchestration check").On("orchestration check", (spec, _) =>
        {
            if (!spec.Arguments.Contains("--wait"))
                return Task.FromResult(OrcaHarness.Ok(Fixtures.Read("check-ack-empty.json")));
            return Task.FromResult(OrcaHarness.Ok(++waits < 4 ? Fixtures.Read("check-timeout-empty.json") : _h.WorkerDone()));
        });
        _h.Orca.Clear("orchestration worker-show")
            .On("orchestration worker-show", Fixtures.ForOurDispatch("worker-show-turn-ended-no-worker-done.json"))
            .On("orchestration worker-show", Fixtures.ForOurDispatch("worker-show-working.json"))
            .On("orchestration worker-show", Fixtures.ForOurDispatch("worker-show-turn-ended-no-worker-done.json"));

        (await _h.RunAsync()).Content.ShouldBe(OrcaHarness.AdaptedJson);
    }

    [Fact]
    public async Task ExitedLiveness_FailsAfterOneObservation()
    {
        _h.Orca.Clear("orchestration check").On("orchestration check", (_, _) =>
            Task.FromResult(OrcaHarness.Ok(Fixtures.Read("check-timeout-empty.json"))));
        _h.Orca.Clear("orchestration worker-show").On("orchestration worker-show",
            Fixtures.Edit("worker-show-working.json", root => root["result"]!["projection"]!["liveness"]!["verdict"] = "exited"));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldStartWith("Агент завершил работу, не сообщив результат.");
        _h.Orca.CallsOf("orchestration worker-show").Count.ShouldBe(1);
        _h.Orca.Commands.ShouldContain("orchestration worker-stop");
    }

    [Fact]
    public async Task AgentWaitsForHuman_FailsImmediately_AndStops()
    {
        _h.Orca.Clear("orchestration check").On("orchestration check", (_, _) =>
            Task.FromResult(OrcaHarness.Ok(Fixtures.Read("check-timeout-empty.json"))));
        _h.Orca.Clear("orchestration worker-show").On("orchestration worker-show",
            Fixtures.Edit("worker-show-working.json", root =>
                root["result"]!["observation"]!["agentWait"] = new JsonObject { ["kind"] = "permission" }));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Агент ожидает действия пользователя в Orca; задача остановлена");
        ex.Details.ShouldBe("{\"kind\":\"permission\"}");
        _h.Orca.Commands.Skip(6).ShouldBe(["orchestration worker-stop", "orchestration worker-release", "terminal close"]);
    }

    [Fact]
    public async Task Escalation_FailsImmediately_AcksAndStops()
    {
        _h.Orca.Clear("orchestration check").On("orchestration check", (spec, _) => Task.FromResult(OrcaHarness.Ok(
            spec.Arguments.Contains("--wait")
                ? Fixtures.Delivery("delivery_esc", ("escalation", "Blocked: cannot read vacancy", Fixtures.DispatchId))
                : Fixtures.Read("check-ack-empty.json"))));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Агент запросил помощь, а задача неинтерактивна: Blocked: cannot read vacancy");
        _h.Orca.Commands.Skip(4).ShouldBe(
        [
            "orchestration check --wait",
            "orchestration check --ack",
            "orchestration worker-stop",
            "orchestration worker-release",
            "terminal close",
        ]);
        FakeOrca.Arg(_h.Orca.CallsOf("orchestration check")[1], "--ack").ShouldBe("delivery_esc");
    }

    [Fact]
    public async Task Question_FailsImmediately()
    {
        _h.Orca.Clear("orchestration check").On("orchestration check", (spec, _) => Task.FromResult(OrcaHarness.Ok(
            spec.Arguments.Contains("--wait")
                ? Fixtures.Delivery("delivery_q", ("question", "Which language?", null))
                : Fixtures.Read("check-ack-empty.json"))));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Агент запросил помощь, а задача неинтерактивна: Which language?");
    }

    [Fact]
    public async Task HeartbeatsAndForeignMessages_AreSkipped_AndAcknowledgedWithNextWait()
    {
        var waits = 0;
        _h.Orca.Clear("orchestration check").On("orchestration check", (spec, _) =>
        {
            if (!spec.Arguments.Contains("--wait"))
                return Task.FromResult(OrcaHarness.Ok(Fixtures.Read("check-ack-empty.json")));
            return Task.FromResult(OrcaHarness.Ok(++waits == 1
                ? Fixtures.Delivery(
                    "delivery_first",
                    ("heartbeat", "alive", Fixtures.DispatchId),
                    ("worker_done", "someone else", "ctx_000000000000"),
                    ("escalation", "someone else", "ctx_000000000000"))
                : _h.WorkerDone()));
        });

        (await _h.RunAsync()).Content.ShouldBe(OrcaHarness.AdaptedJson);

        var checks = _h.Orca.CallsOf("orchestration check");
        checks.Count.ShouldBe(3);
        FakeOrca.Arg(checks[0], "--ack").ShouldBeNull();
        FakeOrca.Arg(checks[1], "--ack").ShouldBe("delivery_first");
        checks[1].Arguments.ShouldContain("--wait");
        FakeOrca.Arg(checks[2], "--ack").ShouldBe(Fixtures.DeliveryId);
        _h.Orca.Commands.ShouldNotContain("orchestration worker-show");
    }

    [Fact]
    public async Task WorkerStartFailed_ReleasesDispatch_WithoutStop()
    {
        _h.Orca.Clear("orchestration worker-start")
            .On("orchestration worker-start", Fixtures.Read("worker-start-failed-agent-readiness-timeout.json"), exitCode: 1);

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Не удалось запустить агента 'Claude Code' (модель 'claude-sonnet-5-5'): agent_readiness/timeout");
        _h.Orca.Commands.Skip(4).ShouldBe(["orchestration worker-release", "terminal close"]);
        FakeOrca.Arg(_h.Orca.CallsOf("orchestration worker-release")[0], "--dispatch").ShouldBe("ctx_d39a87cdc6a7");
    }

    [Fact]
    public async Task WorkerStartReadyWithNonZeroExit_IsFailure()
    {
        _h.Orca.Clear("orchestration worker-start").On("orchestration worker-start", Fixtures.Read("worker-start-ready.json"), exitCode: 1);

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldStartWith("Не удалось запустить агента 'Claude Code'");
        _h.Orca.Commands.ShouldContain("orchestration worker-release");
    }

    [Fact]
    public async Task UnknownOrcaAgent_ThrowsAgentNotConfigured_AndClosesCoordinator()
    {
        _h.Orca.Clear("orchestration worker-start")
            .On("orchestration worker-start", Fixtures.Read("worker-start-failed-unknown-agent.json"), exitCode: 1);

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Агент 'claude' не настроен в Orca");
        ex.ErrorCode.ShouldBe("agent_unconfigured");
        _h.Orca.Commands.Skip(4).ShouldBe(["terminal close"]);
    }

    [Fact]
    public async Task SelectorNotFound_ThrowsWorkspaceNotRegistered()
    {
        _h.Orca.Clear("terminal create").On("terminal create", Fixtures.Read("worker-start-failed-selector-not-found.json"), exitCode: 1);

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Рабочая папка воркеров не зарегистрирована в Orca: запустите scripts/orca-setup-workspace.sh");
        _h.Orca.Commands.ShouldBe(["status", "terminal create"]);
        Directory.EnumerateFileSystemEntries(_h.JobsDirectory).ShouldBeEmpty();
    }

    [Fact]
    public async Task RunCreateNotOk_ThrowsCommandError_AndClosesCoordinator()
    {
        _h.Orca.Clear("orchestration run-create")
            .On("orchestration run-create", Fixtures.Read("error-consumer-fenced-inherited-env.json"), exitCode: 1);

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldStartWith("Orca CLI: команда 'orchestration run-create' завершилась ошибкой: This terminal is attested as term_");
        ex.ErrorCode.ShouldBe("consumer_fenced");
        ex.Details!.ShouldContain("\"consumer_fenced\"");
        _h.Orca.Commands.ShouldBe(["status", "terminal create", "orchestration run-create", "terminal close"]);
        Directory.EnumerateFileSystemEntries(_h.JobsDirectory).ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecutableNotFound_ThrowsWithPath()
    {
        _h.Orca.Clear("status").On("status", (spec, _) => throw new ProcessStartException(spec, new System.ComponentModel.Win32Exception(2)));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Не найден исполняемый файл Orca CLI: 'orca'. Проверьте Orca:ExecutablePath.");
        ex.InnerException.ShouldBeOfType<ProcessStartException>();
        _h.Orca.Commands.ShouldBe(["status"]);
    }

    [Fact]
    public async Task RuntimeNotReachable_Throws()
    {
        _h.Orca.Clear("status").On("status", Fixtures.Edit("status.json", root =>
        {
            root["result"]!["runtime"]!["reachable"] = false;
            root["result"]!["app"]!["running"] = false;
        }));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Orca не запущена или недоступна. Запустите приложение Orca и повторите.");
        _h.Orca.Commands.ShouldBe(["status"]);
    }

    [Fact]
    public async Task StatusWithoutJson_IsNotReachable()
    {
        _h.Orca.Clear("status").On("status", "", exitCode: 1, stderr: "connect ECONNREFUSED");

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldStartWith("Orca не запущена или недоступна.");
        ex.Details!.ShouldContain("ECONNREFUSED");
    }

    [Fact]
    public async Task CommandTimeout_ThrowsWithSecondsAndCommand()
    {
        _h.Orca.Clear("terminal create").On("terminal create", (spec, _) =>
            throw new ProcessTimeoutException(spec, spec.Timeout!.Value, "", "partial"));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Orca CLI не ответил за 5 с (команда 'terminal create')");
        ex.Details!.ShouldContain("partial");
    }

    [Fact]
    public async Task Cancellation_DuringWait_CleansUpWithOwnToken_AndRethrows()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _h.Orca.Clear("orchestration check").On("orchestration check", async (_, ct) =>
        {
            await cts.CancelAsync();
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("unreachable");
        });

        await Should.ThrowAsync<OperationCanceledException>(() => _h.RunAsync(cts.Token));

        _h.Orca.Commands.Skip(4).ShouldBe(
        [
            "orchestration check --wait",
            "orchestration worker-stop",
            "orchestration worker-release",
            "terminal close",
        ]);
        Directory.EnumerateFileSystemEntries(_h.JobsDirectory).ShouldBeEmpty();
    }

    [Fact]
    public async Task StopUnknown_UserOwnedTerminal_IsAbandoned_NotReleased()
    {
        _h.Options.WorkerTimeout = TimeSpan.FromMilliseconds(100);
        _h.Orca.Clear("orchestration check").On("orchestration check", (_, _) =>
            Task.FromResult(OrcaHarness.Ok(Fixtures.Read("check-timeout-empty.json"))));
        _h.Orca.Clear("orchestration worker-stop")
            .On("orchestration worker-stop", Fixtures.ForOurDispatch("worker-stop-stop-unknown-user-owned.json"), exitCode: 1);

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldStartWith("Агент не завершил работу");
        var tail = _h.Orca.Commands.SkipWhile(c => c != "orchestration worker-stop").ToList();
        tail.ShouldBe(["orchestration worker-stop", "orchestration worker-abandon", "terminal close"]);
        _h.Logger.Warnings.ShouldContain(w => w.Contains("owned by the user") && w.Contains("user_owned"));
    }

    [Fact]
    public async Task CleanupErrors_AreLogged_AndDoNotReplaceResult()
    {
        _h.Orca.Clear("orchestration worker-release")
            .On("orchestration worker-release", Fixtures.ForOurDispatch("worker-release-error-stop-unknown.json"), exitCode: 1);
        _h.Orca.Clear("terminal close").On("terminal close", "", exitCode: 1);

        (await _h.RunAsync()).Content.ShouldBe(OrcaHarness.AdaptedJson);

        _h.Logger.Warnings.Count(w => w.StartsWith("Orca cleanup step", StringComparison.Ordinal)).ShouldBe(2);
        Directory.EnumerateFileSystemEntries(_h.JobsDirectory).ShouldBeEmpty();
    }

    [Fact]
    public async Task CleanupErrors_DoNotReplaceOriginalError()
    {
        _h.WorkerOutput = null;
        _h.Orca.Clear("orchestration worker-release").On("orchestration worker-release", (spec, _) =>
            throw new ProcessTimeoutException(spec, TimeSpan.FromSeconds(5), "", ""));

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldBe("Агент завершил работу, но не создал файл adapted-cv.json");
        _h.Logger.Entries.ShouldContain(e => e.Level == LogLevel.Warning && e.Message.Contains("worker-release"));
        _h.Orca.Commands[^1].ShouldBe("terminal close");
    }

    [Fact]
    public async Task UnknownAgentOrModel_ThrowsBeforeAnyCommand()
    {
        var ex = await Should.ThrowAsync<OrcaInvocationException>(() =>
            _h.Client().CompleteAsync(_h.Request(modelId: "claude-unknown"), TestContext.Current.CancellationToken));

        ex.Message.ShouldBe("Неизвестный агент 'claude-code' или модель 'claude-unknown': их нет в каталоге агентов (Agents).");
        _h.Orca.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task MissingWorkspace_ThrowsSetupHint_BeforeCreatingTerminals()
    {
        _h.Options.WorkspacePath = Path.Combine(_h.Workspace, "missing");

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() => _h.RunAsync());

        ex.Message.ShouldStartWith("Рабочая папка воркеров не настроена: ");
        ex.Message.ShouldEndWith("Запустите scripts/orca-setup-workspace.sh");
        _h.Orca.Commands.ShouldBe(["status"]);
    }

    [Fact]
    public async Task ExplicitWorktreeSelector_IsUsed()
    {
        _h.Options.WorktreeSelector = "name:cv-workers";

        await _h.RunAsync();

        FakeOrca.Arg(_h.Orca.CallsOf("terminal create")[0], "--worktree").ShouldBe("name:cv-workers");
        FakeOrca.Arg(_h.Orca.CallsOf("orchestration worker-start")[0], "--worktree").ShouldBe("name:cv-workers");
    }

    [Theory]
    [InlineData(null, "job")]
    [InlineData("  ", "job")]
    [InlineData("0f8fad5bd9cb469fa16570867728950e", "0f8fad5bd9cb469fa16570867728950e")]
    [InlineData("../evil job", "---evil-job")]
    public void SanitizeCorrelationId_KeepsSafeCharacters(string? input, string expected)
    {
        OrcaLlmClient.SanitizeCorrelationId(input).ShouldBe(expected);
    }

    [Theory]
    [InlineData(900, "15 мин")]
    [InlineData(60, "1 мин")]
    [InlineData(30, "30 с")]
    [InlineData(0.3, "1 с")]
    public void FormatDuration(double seconds, string expected)
    {
        OrcaLlmClient.FormatDuration(TimeSpan.FromSeconds(seconds)).ShouldBe(expected);
    }
}
