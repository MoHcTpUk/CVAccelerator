namespace CvAccelerator.Llm.Orca.Tests;

public sealed class OrcaCliTests : IDisposable
{
    private readonly OrcaHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task Status_ParsesReachableAndVersion()
    {
        var status = await _h.Cli().StatusAsync(TestContext.Current.CancellationToken);

        status.Reachable.ShouldBeTrue();
        status.AppVersion.ShouldBe("1.4.221");
        _h.Orca.Calls.Single().Arguments.ShouldBe(["status", "--json"]);
    }

    [Fact]
    public async Task WorkerStart_ParsesReadyResult()
    {
        var result = await _h.Cli().StartWorkerAsync(
            new WorkerStartRequest("spec", "path:/ws", "claude", "claude-haiku-4-5-20251001", Fixtures.RunId, Fixtures.Coordinator),
            TestContext.Current.CancellationToken);

        result.IsReady.ShouldBeTrue();
        result.DispatchId.ShouldBe(Fixtures.DispatchId);
        result.TaskId.ShouldBe(Fixtures.TaskId);
        result.EffectiveModel.ShouldBe("claude-haiku-4-5-20251001");
        result.AgentTerminal.ShouldBe("term_19910a81-a0d5-4b41-bb99-b13787a3cc16");
    }

    [Fact]
    public async Task Check_ParsesWorkerDonePayloadString()
    {
        var result = await _h.Cli().CheckAsync(Fixtures.Coordinator, Fixtures.RunId, null, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        result.DeliveryId.ShouldBe(Fixtures.DeliveryId);
        var message = result.Messages.ShouldHaveSingleItem();
        message.Type.ShouldBe("worker_done");
        message.Subject.ShouldBe("Task completed successfully");
        message.DispatchId.ShouldBe(Fixtures.DispatchId);
        message.TaskId.ShouldBe(Fixtures.TaskId);
        message.Outcome.ShouldBe("succeeded");
    }

    [Fact]
    public async Task Check_EmptyWait()
    {
        _h.Orca.Clear("orchestration check").On("orchestration check", Fixtures.Read("check-timeout-empty.json"));

        var result = await _h.Cli().CheckAsync(Fixtures.Coordinator, Fixtures.RunId, "delivery_x", TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        result.Messages.ShouldBeEmpty();
        result.TimedOut.ShouldBeTrue();
        result.DeliveryId.ShouldBeNull();
        FakeOrca.Arg(_h.Orca.Calls.Single(), "--ack").ShouldBe("delivery_x");
    }

    [Fact]
    public async Task Check_FailureDetails_KeepOnlyLastStderrLines()
    {
        var keepalive = Fixtures.Read("check-consumer-fenced-old-run.json");
        var stderr = string.Join('\n', Enumerable.Range(1, 30).Select(i => $"{{\"_keepalive\":true,\"n\":{i}}}"));
        _h.Orca.Clear("orchestration check").On("orchestration check", keepalive, exitCode: 1, stderr: stderr);

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() =>
            _h.Cli().CheckAsync(Fixtures.Coordinator, Fixtures.RunId, null, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));

        ex.ErrorCode.ShouldBe("consumer_fenced");
        ex.Details!.ShouldContain("\"n\":30");
        ex.Details!.ShouldContain("\"n\":21");
        ex.Details!.ShouldNotContain("\"n\":20}");
    }

    [Fact]
    public async Task WorkerShow_ParsesObservation()
    {
        _h.Orca.Clear("orchestration worker-show").On("orchestration worker-show", Fixtures.Read("worker-show-turn-ended-no-worker-done.json"));

        var observation = await _h.Cli().ShowWorkerAsync(Fixtures.DispatchId, TestContext.Current.CancellationToken);

        observation.Activity.ShouldBe("done");
        observation.Outcome.ShouldBe("in_progress");
        observation.Liveness.ShouldBe("live");
        observation.AgentWait.ShouldBeNull();
        observation.OwnershipState.ShouldBe("owned");
        observation.TurnEndedWithoutReport.ShouldBeTrue();
    }

    [Fact]
    public async Task WorkerShow_UserOwnedTerminal()
    {
        _h.Orca.Clear("orchestration worker-show").On("orchestration worker-show", Fixtures.Read("worker-show-stop-unknown-user-owned.json"));

        var observation = await _h.Cli().ShowWorkerAsync(Fixtures.DispatchId, TestContext.Current.CancellationToken);

        observation.OwnershipState.ShouldBe("user_owned");
    }

    [Fact]
    public async Task WorkerRead_ReturnsLastAssistantTextAndBoundedTail()
    {
        _h.Orca.Clear("orchestration worker-read").On("orchestration worker-read", Fixtures.Read("worker-read.json"));

        var tail = await _h.Cli().ReadWorkerAsync(Fixtures.DispatchId, TestContext.Current.CancellationToken);

        tail.LastAssistantText.ShouldStartWith("Task completed and reported.");
        tail.Tail.Length.ShouldBeLessThanOrEqualTo(2001);
        tail.Tail.Split('\n').Length.ShouldBe(5);
        tail.Tail.ShouldEndWith(tail.LastAssistantText!);
    }

    [Fact]
    public async Task WorkerStop_StopUnknown_IsReturned()
    {
        _h.Orca.Clear("orchestration worker-stop")
            .On("orchestration worker-stop", Fixtures.Read("worker-stop-stop-unknown-user-owned.json"), exitCode: 1);

        var result = await _h.Cli().StopWorkerAsync(Fixtures.DispatchId, TestContext.Current.CancellationToken);

        result.State.ShouldBe("stop_unknown");
        result.LastError.ShouldBe("The worker terminal is user_owned; no terminal was closed.");
    }

    [Fact]
    public async Task OkTrueWithNonZeroExit_IsErrorForOrdinaryCommands()
    {
        _h.Orca.Clear("orchestration run-create").On("orchestration run-create", Fixtures.Read("run-create.json"), exitCode: 2);

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() =>
            _h.Cli().CreateRunAsync("objective", Fixtures.Coordinator, TestContext.Current.CancellationToken));

        ex.Message.ShouldBe("Orca CLI: команда 'orchestration run-create' завершилась ошибкой: код 2");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Error: something went wrong")]
    [InlineData("[1,2]")]
    public async Task NonJsonOutput_IsError(string stdout)
    {
        _h.Orca.Clear("terminal create").On("terminal create", stdout, exitCode: 1, stderr: "boom");

        var ex = await Should.ThrowAsync<OrcaInvocationException>(() =>
            _h.Cli().CreateTerminalAsync("path:/ws", "t", TestContext.Current.CancellationToken));

        ex.Message.ShouldBe("Orca CLI: команда 'terminal create' завершилась ошибкой: код 1, ответ не в формате JSON");
        ex.Details!.ShouldContain("boom");
    }

    [Fact]
    public async Task ListWorkers_And_ListTerminals()
    {
        _h.Orca.On("orchestration worker-list", Fixtures.Read("worker-list-after-stop-release.json"))
            .On("terminal list", Fixtures.Read("terminal-list-closing.json"));
        var cli = _h.Cli();

        var workers = await cli.ListWorkersAsync("run_521ed379391d", TestContext.Current.CancellationToken);
        var terminals = await cli.ListTerminalsAsync("path:/ws", TestContext.Current.CancellationToken);

        workers.ShouldHaveSingleItem().TerminalState.ShouldBe("released");
        terminals.ShouldHaveSingleItem().Handle.ShouldStartWith("term_");
        FakeOrca.Arg(_h.Orca.CallsOf("orchestration worker-list")[0], "--run").ShouldBe("run_521ed379391d");
    }
}
