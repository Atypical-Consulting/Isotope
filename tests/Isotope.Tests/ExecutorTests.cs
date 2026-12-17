namespace Isotope.Tests;

public class ExecutorTests
{
    private static Target T(string name, params Target[] dependsOn) => new(name, _ => Task.FromResult<Step>(new Ok()), dependsOn);

    private static async Task<string> RunShape(params Target[] requested) => Shape(await RunReports(requested));

    [Test]
    public async Task Run_all_actions_ok_gives_only_Succeeded_in_plan_order()
    {
        var restore = T("restore");
        var compile = T("compile", restore);
        var test = T("test", compile);

        var shape = await RunShape(test, T("lint"));

        await Assert.That(shape).IsEqualTo("restore:Succeeded, lint:Succeeded, compile:Succeeded, test:Succeeded");
    }

    private static Task<IReadOnlyList<TargetReport>> RunReports(params Target[] requested) => Executor.Run(PlanOf(requested));

    private static string Shape(IEnumerable<TargetReport> reports) =>
        string.Join(", ", reports.Select(r => $"{r.Target.Name}:{CaseName(r.Outcome)}"));

    private static TargetOutcome OutcomeOf(IReadOnlyList<TargetReport> reports, string name) => reports.Single(r => r.Target.Name == name).Outcome;

    [Test]
    public async Task Run_RunsAfter_target_fails_the_waiting_one_still_runs_after_it()
    {
        var order = new List<string>();
        var clean = new Target("clean", async ct => { await Task.Delay(50, ct); lock (order) { order.Add("clean"); } return new CheckFailed("dirty"); });
        var restore = new Target("restore", _ => { lock (order) { order.Add("restore"); } return new Ok(); }) { RunsAfter = [clean] };

        var reports = await RunReports(restore, clean);

        await Assert.That(Shape(reports)).IsEqualTo("clean:CheckFailed, restore:Succeeded");
        await Assert.That(string.Join(",", order)).IsEqualTo("clean,restore");
    }

    [Test]
    public async Task Run_dependency_fails_dependent_Skipped_and_independent_Succeeded()
    {
        var compile = new Target("compile", _ => Task.FromResult<Step>(new ToolFailed("dotnet", 3, "error CS0001")));

        var reports = await RunReports(T("test", compile), T("lint"));

        await Assert.That(Shape(reports)).IsEqualTo("compile:ToolFailed, lint:Succeeded, test:Skipped");
        await Assert.That((OutcomeOf(reports, "compile").Value as ToolFailed)?.ExitCode).IsEqualTo(3);
        await Assert.That((OutcomeOf(reports, "test").Value as Skipped)?.Reason).IsEqualTo("dependency 'compile' did not succeed");
    }

    [Test]
    public async Task Run_dependency_Skipped_dependent_Skipped_naming_its_direct_dependency()
    {
        var compile = new Target("compile", _ => Task.FromResult<Step>(new ToolFailed("dotnet", 1, "")));

        var reports = await RunReports(T("pack", T("test", compile)));

        await Assert.That(Shape(reports)).IsEqualTo("compile:ToolFailed, test:Skipped, pack:Skipped");
        await Assert.That((OutcomeOf(reports, "pack").Value as Skipped)?.Reason).IsEqualTo("dependency 'test' did not succeed");
    }

    [Test]
    public async Task Run_action_throws_synchronously_gives_Crashed_with_same_exception()
    {
        var error = new InvalidOperationException("boom");

        var reports = await RunReports(new Target("boom", _ => throw error));

        await Assert.That((OutcomeOf(reports, "boom").Value as Crashed)?.Error).IsSameReferenceAs(error);
    }

    [Test]
    public async Task Run_action_throws_StepFailedException_gives_its_step()
    {
        var failed = new ToolFailed("helm", 1, "Error: release not found");

        var reports = await RunReports(new Target("deploy", _ => throw new StepFailedException(failed)));

        await Assert.That(OutcomeOf(reports, "deploy").Value).IsSameReferenceAs(failed);
    }

    [Test]
    public async Task Run_action_task_faults_with_StepFailedException_gives_its_step()
    {
        var reports = await RunReports(new Target("deploy", async ct =>
        {
            await Task.Yield();
            throw new StepFailedException(new CheckFailed("no kubeconfig"));
        }));

        await Assert.That((OutcomeOf(reports, "deploy").Value as CheckFailed)?.Reason).IsEqualTo("no kubeconfig");
    }

    [Test]
    public async Task StepFailedException_refuses_Ok_and_default()
    {
        await Assert.That(() => new StepFailedException(new Ok())).Throws<ArgumentException>();
        await Assert.That(() => new StepFailedException(default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Run_action_returns_faulted_task_gives_Crashed_with_same_exception()
    {
        var error = new InvalidOperationException("boom");

        var reports = await RunReports(new Target("boom", _ => Task.FromException<Step>(error)));

        await Assert.That((OutcomeOf(reports, "boom").Value as Crashed)?.Error).IsSameReferenceAs(error);
    }

    private static ExecutionPlan PlanOf(params Target[] requested) =>
        Planner.Plan(requested).Value as ExecutionPlan ?? throw new InvalidOperationException("test graph did not plan");

    [Test]
    [Timeout(30_000)]
    public async Task Run_two_targets_in_one_level_both_running_at_the_same_time(CancellationToken cancellationToken)
    {
        var aStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Target Meets(string name, TaskCompletionSource mine, TaskCompletionSource other) => new(name, async _ =>
        {
            mine.SetResult();
            await other.Task.WaitAsync(cancellationToken);
            return new Ok();
        });

        var shape = await RunShape(Meets("a", aStarted, bStarted), Meets("b", bStarted, aStarted));

        await Assert.That(shape).IsEqualTo("a:Succeeded, b:Succeeded");
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_cancelled_mid_run_gives_Cancelled_for_targets_not_yet_started(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var compile = new Target("compile", _ =>
        {
            cts.Cancel();
            return Task.FromResult<Step>(new Ok());
        });
        var started = 0;
        Target Counted(string name, Target dependency) => new(name, _ =>
        {
            Interlocked.Increment(ref started);
            return Task.FromResult<Step>(new Ok());
        }, dependency);

        var reports = await Executor.Run(PlanOf(Counted("pack", Counted("test", compile))), cts.Token);

        await Assert.That(Shape(reports)).IsEqualTo("compile:Succeeded, test:Cancelled, pack:Cancelled");
        await Assert.That(started).IsEqualTo(0);
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_running_action_receives_the_callers_token(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationToken observed = default;
        var compile = new Target("compile", ct =>
        {
            observed = ct;
            return Task.FromResult<Step>(new Ok());
        });

        await Executor.Run(PlanOf(compile), cts.Token);

        await Assert.That(observed).IsEqualTo(cts.Token);
    }

    [Test]
    public async Task Run_null_plan_throws_ArgumentNullException()
    {
        await Assert.That(async () => { await Executor.Run(null!); }).ThrowsExactly<ArgumentNullException>();
    }

    private sealed class CountingContext : SynchronizationContext
    {
        public int Posts;

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref Posts);
            base.Post(d, state);
        }
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_started_under_a_synchronization_context_never_posts_back_to_it(CancellationToken cancellationToken)
    {
        var gate = new TaskCompletionSource<Step>();
        var context = new CountingContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        Task<IReadOnlyList<TargetReport>> running;
        try
        {
            running = Executor.Run(PlanOf(new Target("build", _ => gate.Task)), cancellationToken);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        gate.SetResult(new Ok());
        await running;

        await Assert.That(context.Posts).IsEqualTo(0);
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_action_that_installs_a_synchronization_context_is_never_posted_back_to(CancellationToken cancellationToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource<Step>(TaskCreationOptions.RunContinuationsAsynchronously);
        var context = new CountingContext();
        var running = Executor.Run(PlanOf(new Target("build", _ =>
        {
            // Leaked by the action onto the thread the executor awaits it from.
            SynchronizationContext.SetSynchronizationContext(context);
            started.SetResult();
            return gate.Task;
        })), cancellationToken);

        // ponytail: the gate can complete in the few instructions between the action returning and RunOne
        // awaiting it; that run then misses the mutant (never a false failure). No Task-level signal shows
        // the await has suspended without timing.
        await started.Task.WaitAsync(cancellationToken);
        gate.SetResult(new Ok());
        var reports = await running;

        await Assert.That(CaseName(reports[0].Outcome)).IsEqualTo("Succeeded");
        await Assert.That(context.Posts).IsEqualTo(0);
    }

    // No reflection: the test suite also runs as a Native AOT binary.
    internal static string CaseName(TargetOutcome outcome) => outcome switch
    {
        Succeeded => "Succeeded",
        Skipped => "Skipped",
        Cancelled => "Cancelled",
        Crashed => "Crashed",
        ToolFailed => "ToolFailed",
        ToolTimedOut => "ToolTimedOut",
        ToolNotFound => "ToolNotFound",
        MissingParameter => "MissingParameter",
        CheckFailed => "CheckFailed",
        null => "null",
    };

    [Test]
    [Timeout(60_000)]
    public async Task Run_two_targets_blocking_synchronously_in_one_level_both_running_at_the_same_time(CancellationToken cancellationToken)
    {
        var aStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Blocks its thread before returning a Task, like a synchronous File.Copy or WaitForExit.
        Target Blocks(string name, TaskCompletionSource mine, TaskCompletionSource other) => new(name, _ =>
        {
            mine.SetResult();
            var met = other.Task.Wait(TimeSpan.FromSeconds(20), cancellationToken);
            return Task.FromResult<Step>(met ? new Ok() : new ToolTimedOut(name, TimeSpan.FromSeconds(20)));
        });

        var shape = await RunShape(Blocks("a", aStarted, bStarted), Blocks("b", bStarted, aStarted));

        await Assert.That(shape).IsEqualTo("a:Succeeded, b:Succeeded");
    }

    [Test]
    public async Task Run_action_returns_default_Step_gives_Crashed_naming_the_target()
    {
        var reports = await RunReports(new Target("broken", _ => Task.FromResult(default(Step))));

        var error = (OutcomeOf(reports, "broken").Value as Crashed)?.Error;
        await Assert.That(error is InvalidOperationException).IsTrue();
        await Assert.That(error?.Message).IsEqualTo("target 'broken' returned default(Step)");
    }

    [Test]
    public async Task Run_succeeded_target_reports_Duration_covering_its_action()
    {
        var inside = TimeSpan.Zero;
        var build = new Target("build", async _ =>
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            await Task.Yield();
            inside = System.Diagnostics.Stopwatch.GetElapsedTime(start);
            return new Ok();
        });

        var reports = await RunReports(build);

        var duration = (OutcomeOf(reports, "build").Value as Succeeded)?.Duration;
        await Assert.That(inside).IsGreaterThan(TimeSpan.Zero);
        await Assert.That(duration >= inside).IsTrue();
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_cancelled_while_action_awaits_the_token_gives_Cancelled_and_dependents_never_start(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var compile = new Target("compile", async ct =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new Ok();
        });
        var testStarted = false;
        var test = new Target("test", _ =>
        {
            testStarted = true;
            return Task.FromResult<Step>(new Ok());
        }, compile);

        var run = Executor.Run(PlanOf(test), cts.Token);
        await started.Task.WaitAsync(cancellationToken);
        await cts.CancelAsync();
        var reports = await run;

        await Assert.That(Shape(reports)).IsEqualTo("compile:Cancelled, test:Cancelled");
        await Assert.That(testStarted).IsFalse();
    }

    [Test]
    public async Task Run_action_throws_OperationCanceledException_while_run_not_cancelled_gives_Crashed_with_same_exception()
    {
        var error = new OperationCanceledException("own timeout");

        var reports = await RunReports(new Target("fetch", _ => throw error));

        await Assert.That((OutcomeOf(reports, "fetch").Value as Crashed)?.Error).IsSameReferenceAs(error);
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_action_throws_base_OperationCanceledException_after_run_cancelled_gives_Cancelled(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var compile = new Target("compile", ct =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<Step>(new Ok());
        });

        var reports = await Executor.Run(PlanOf(compile), cts.Token);

        await Assert.That(Shape(reports)).IsEqualTo("compile:Cancelled");
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_action_throws_through_a_linked_token_after_run_cancelled_gives_Cancelled(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var compile = new Target("compile", async ct =>
        {
            // The action's own per-step token: the exception carries it, not the run's token.
            using var step = CancellationTokenSource.CreateLinkedTokenSource(ct);
            started.SetResult();
            await Task.Delay(Timeout.Infinite, step.Token);
            return new Ok();
        });

        var run = Executor.Run(PlanOf(compile), cts.Token);
        await started.Task.WaitAsync(cancellationToken);
        await cts.CancelAsync();

        await Assert.That(Shape(await run)).IsEqualTo("compile:Cancelled");
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_cancelled_while_action_blocks_on_the_token_gives_Cancelled(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var compile = new Target("compile", ct =>
        {
            started.SetResult();
            Task.Delay(Timeout.Infinite, ct).Wait(CancellationToken.None);  // blocking: the cancellation surfaces as AggregateException
            return Task.FromResult<Step>(new Ok());
        });

        var run = Executor.Run(PlanOf(compile), cts.Token);
        await started.Task.WaitAsync(cancellationToken);
        await cts.CancelAsync();

        await Assert.That(Shape(await run)).IsEqualTo("compile:Cancelled");
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_mixed_AggregateException_after_run_cancelled_gives_Crashed_with_same_exception(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var error = new AggregateException(new OperationCanceledException(), new InvalidOperationException("boom"));
        var compile = new Target("compile", _ =>
        {
            cts.Cancel();
            throw error;
        });

        var reports = await Executor.Run(PlanOf(compile), cts.Token);

        await Assert.That((OutcomeOf(reports, "compile").Value as Crashed)?.Error).IsSameReferenceAs(error);
    }

    [Test]
    public async Task Run_cancellation_AggregateException_while_run_not_cancelled_gives_Crashed_with_same_exception()
    {
        var error = new AggregateException(new OperationCanceledException("own timeout"));

        var reports = await RunReports(new Target("fetch", _ => throw error));

        await Assert.That((OutcomeOf(reports, "fetch").Value as Crashed)?.Error).IsSameReferenceAs(error);
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_empty_AggregateException_after_run_cancelled_gives_Crashed(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var compile = new Target("compile", _ =>
        {
            cts.Cancel();
            throw new AggregateException();
        });

        await Assert.That(Shape(await Executor.Run(PlanOf(compile), cts.Token))).IsEqualTo("compile:Crashed");
    }

    [Test]
    [Timeout(30_000)]
    public async Task Run_nested_AggregateException_of_cancellations_after_run_cancelled_gives_Cancelled(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var compile = new Target("compile", _ =>
        {
            cts.Cancel();
            // What Task.Run(() => inner.Wait()).Wait() throws.
            throw new AggregateException(new AggregateException(new OperationCanceledException()));
        });

        await Assert.That(Shape(await Executor.Run(PlanOf(compile), cts.Token))).IsEqualTo("compile:Cancelled");
    }

    [Test]
    public async Task Run_action_returns_CheckFailed_gives_CheckFailed_with_same_reason_and_dependent_Skipped()
    {
        var coverage = new Target("coverage", _ => Task.FromResult<Step>(new CheckFailed("Coverage 92.85% is below the 95% threshold")));

        var reports = await RunReports(T("pack", coverage));

        await Assert.That(Shape(reports)).IsEqualTo("coverage:CheckFailed, pack:Skipped");
        await Assert.That((OutcomeOf(reports, "coverage").Value as CheckFailed)?.Reason).IsEqualTo("Coverage 92.85% is below the 95% threshold");
    }

    [Test]
    public async Task Run_synchronous_work_is_reported_like_a_Task_and_runs_only_with_the_target()
    {
        var error = new InvalidOperationException("boom");
        var ran = 0;
        var ok = new Target("ok", _ => new Ok());
        var check = new Target(Name: "check", Run: _ => new CheckFailed("x"), DependsOn: [ok]);
        var boom = new Target("boom", _ => { ran++; return ran > 0 ? throw error : new Ok(); });
        var group = new Target("group", Work);
        var choice = new Target("choice", _ => { if (ran < 0) { return new CheckFailed("x"); } return new Ok(); });

        await Assert.That(ran).IsEqualTo(0);

        var reports = await RunReports(check, boom, group, choice);

        await Assert.That(Shape(reports)).IsEqualTo("ok:Succeeded, boom:Crashed, group:Succeeded, choice:Succeeded, check:CheckFailed");
        await Assert.That((OutcomeOf(reports, "check").Value as CheckFailed)?.Reason).IsEqualTo("x");
        await Assert.That((OutcomeOf(reports, "boom").Value as Crashed)?.Error).IsSameReferenceAs(error);
        await Assert.That(ran).IsEqualTo(1);

        static Step Work(CancellationToken ct) => new Ok();
    }

    [Test]
    public async Task Target_with_synchronous_work_keeps_with_and_equality()
    {
        var ok = T("ok");
        var target = new Target("a", _ => new Ok(), ok);

        var renamed = target with { Name = "b" };
        var asynchronous = target with { Run = _ => Task.FromResult<Step>(new CheckFailed("x")) };

        await Assert.That(target with { }).IsEqualTo(target);
        await Assert.That(renamed).IsNotEqualTo(target);
        await Assert.That(renamed.DependsOn.Single()).IsSameReferenceAs(ok);
        await Assert.That((await renamed.Run(CancellationToken.None)).Value).IsEqualTo(new Ok());
        await Assert.That((await asynchronous.Run(CancellationToken.None)).Value).IsEqualTo(new CheckFailed("x"));
    }

    [Test]
    public async Task Run_synchronous_work_that_throws_for_a_cancelled_run_is_Cancelled()
    {
        using var cts = new CancellationTokenSource();
        var stamp = new Target("stamp", ct =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return new Ok();
        });

        var reports = await Executor.Run(PlanOf(stamp), cts.Token);

        await Assert.That(Shape(reports)).IsEqualTo("stamp:Cancelled");
    }
}
