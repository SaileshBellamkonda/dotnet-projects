// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="ApprovalOperationFilter"/>: an allowance lets the operation run and a denial refuses it with a fixed message, and the filter fails closed (a hook that throws, answers nothing, or does not answer in time
/// denies) on a fake clock, while the cancellation of the caller is never turned into a denial. Several hooks are asked in registration order and the first denial stops the chain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalOperationFilterTests
{
	private const string LATE_HOOK_FAULT = "approval-filter-test: the abandoned hook failed too late";

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 10, 31, 12, 0, 0, TimeSpan.Zero));

	private int _continued;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets one row for each kind of operation.</summary>
	/// <value>The kinds.</value>
	public static TheoryData<DeviceOperationKind> Kinds => [.. Enum.GetValues<DeviceOperationKind>()];

	private static DeviceOperationContext ContextOf(DeviceOperationKind kind = DeviceOperationKind.SendCommand, string host = "device.example.com") =>
		new(kind, host, 2200, "linux", "cmdb-9", deviceKey: "cmdb-9", credentialDomain: "lab", transportName: "ssh", commandCount: 3);

	private static TaskCompletionSource<ApprovalDecision> NewPending() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	private static Func<DeviceOperationContext, CancellationToken, ValueTask<ApprovalDecision>> Ignoring(TaskCompletionSource<ApprovalDecision> pending) =>
		(_, _) => new ValueTask<ApprovalDecision>(pending.Task);

	private static Func<DeviceOperationContext, CancellationToken, ValueTask<ApprovalDecision>> Honouring(TaskCompletionSource<ApprovalDecision> pending) =>
		(context, token) =>
		{
			_ = context;
			_ = token.Register(static state => ((TaskCompletionSource<ApprovalDecision>)state!).TrySetCanceled(), pending);
			return new ValueTask<ApprovalDecision>(pending.Task);
		};

	private ApprovalOperationFilter Filter(params IReadOnlyList<IApprovalHook> hooks) => new(hooks, _time, _timeout);

	private ValueTask<string> InvokeAsync(ApprovalOperationFilter filter, DeviceOperationContext? context = null) => InvokeWithTokenAsync(filter, context, Ct);

	private ValueTask<string> InvokeWithTokenAsync(ApprovalOperationFilter filter, DeviceOperationContext? context, CancellationToken cancellationToken) =>
		filter.InvokeAsync(
			context ?? ContextOf(),
			_ =>
			{
				_continued++;
				return ValueTask.FromResult("result");
			},
			cancellationToken);

	private static string RefusalText(string code) => $"The operation was refused by the approval hook (reason code: {code}). Nothing was sent to the device.";

	#region Construction and arguments

	/// <summary>
	/// Verifies that the arguments of the constructor and of a call are checked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Arguments_AreChecked()
	{
		// Arrange
		RecordingApprovalHook hook = new();
		ApprovalOperationFilter filter = Filter(hook);

		// Act and Assert
		Assert.Equal("hooks", Assert.Throws<ArgumentNullException>(() => new ApprovalOperationFilter(null!, _time, _timeout)).ParamName);
		Assert.Equal("hook", Assert.Throws<ArgumentNullException>(() => new ApprovalOperationFilter([hook, null!], _time, _timeout)).ParamName);
		Assert.Equal("timeProvider", Assert.Throws<ArgumentNullException>(() => new ApprovalOperationFilter([hook], null!, _timeout)).ParamName);
		Assert.Equal("context", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await filter.InvokeAsync<string>(null!, static _ => ValueTask.FromResult("x"), Ct))).ParamName);
		Assert.Equal("continuation", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await filter.InvokeAsync<string>(ContextOf(), null!, Ct))).ParamName);
	}

	#endregion

	#region Allow and deny

	/// <summary>
	/// Verifies, for every kind of operation, that the hook is asked once with the very context of the call, and that an allowance runs the rest of the pipeline and returns its result unchanged, leaving no timer behind.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task InvokeAsync_WhenTheHookAllows_RunsTheOperation_ForEveryKind(DeviceOperationKind kind)
	{
		// Arrange
		RecordingApprovalHook hook = new();
		DeviceOperationContext context = ContextOf(kind);

		// Act
		string result = await InvokeAsync(Filter(hook), context);

		// Assert
		Assert.Equal("result", result);
		Assert.Equal(1, _continued);
		Assert.Same(context, Assert.Single(hook.Contexts));
		Assert.Equal(kind, hook.Contexts[0].Kind);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies, for every kind of operation, that a denial throws <see cref="DeviceUnsupportedException"/> with the fixed message and the reason code of the hook, that the rest of the pipeline never runs, and that no timer is left.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task InvokeAsync_WhenTheHookDenies_Refuses_ForEveryKind(DeviceOperationKind kind)
	{
		// Arrange
		RecordingApprovalHook hook = new() { Decision = ApprovalDecision.Deny("change-window.closed") };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook), ContextOf(kind)));

		// Assert
		Assert.Equal(RefusalText("change-window.closed"), refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.Equal(0, _continued);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the message of a denial names neither the host nor any other value of the call: the same code gives the same text for two different devices.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookDenies_TheMessageNamesNeitherTheHostNorTheDevice()
	{
		// Arrange
		RecordingApprovalHook hook = new() { Decision = ApprovalDecision.Deny("ticket.missing") };
		ApprovalOperationFilter filter = Filter(hook);

		// Act
		DeviceUnsupportedException first = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(filter, ContextOf(host: "core-sw-1.example.com")));
		DeviceUnsupportedException second = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(filter, ContextOf(host: "edge-rtr-9.example.com")));

		// Assert
		Assert.Equal(first.Message, second.Message);
		Assert.DoesNotContain("example.com", first.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("cmdb-9", first.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("2200", first.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a denial is classified as unsupported by the failure table, the classification the audit event and the telemetry give a refusal.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookDenies_TheRefusalIsClassifiedAsUnsupported()
	{
		// Arrange
		RecordingApprovalHook hook = new() { Decision = ApprovalDecision.Deny() };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(refusal);

		// Assert
		Assert.True(diagnostic.IsClassified);
		Assert.Equal(NetTillerFailureKind.Unsupported, diagnostic.FailureKind);
		Assert.Equal(RefusalText("approval.denied"), refusal.Message);
	}

	#endregion

	#region Fail closed

	/// <summary>
	/// Verifies that a hook that throws at once denies with the fixed message and the code <c>approval.failed</c>, that what it threw is neither in the message nor chained, and that the pipeline never runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookThrows_DeniesWithTheFailedCode_AndDoesNotRepeatWhatItThrew()
	{
		// Arrange
		RecordingApprovalHook hook = new() { ThrowsSynchronously = new InvalidOperationException("ticket CR-4711 for core-sw-1.example.com is closed") };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.DoesNotContain("CR-4711", refusal.ToString(), StringComparison.Ordinal);
		Assert.Equal(0, _continued);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a hook whose task faults denies in the same way.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheTaskOfTheHookFaults_DeniesWithTheFailedCode()
	{
		// Arrange
		RecordingApprovalHook hook = new() { Faults = new IOException("backend at 10.9.8.7 unreachable") };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.DoesNotContain("10.9.8.7", refusal.ToString(), StringComparison.Ordinal);
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a hook that answers with no decision at all denies with the code <c>approval.failed</c>: silence is not consent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookAnswersNull_DeniesWithTheFailedCode()
	{
		// Arrange
		RecordingApprovalHook hook = new() { Decision = null };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a hook that cancels itself while neither the caller nor the timeout asked for it (it throws its own <see cref="OperationCanceledException"/>) denies, and is not taken for a cancellation by the caller.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookCancelsItself_DeniesWithTheFailedCode()
	{
		// Arrange
		RecordingApprovalHook hook = new() { Faults = new OperationCanceledException("the hook gave up") };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a hook that throws an <see cref="OperationCanceledException"/> from the call itself, with no cancellation requested, denies in the same way.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookThrowsCancellationAtOnce_DeniesWithTheFailedCode()
	{
		// Arrange
		RecordingApprovalHook hook = new() { ThrowsSynchronously = new OperationCanceledException() };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
	}

	/// <summary>
	/// Verifies that a fatal <see cref="OutOfMemoryException"/> from a hook, thrown at once or in its task, is not taken for a failure of the hook: it is not caught, so it is not turned into a denial.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The test proves that the fatal exception is not caught.")]
	public async Task InvokeAsync_WhenTheHookRunsOutOfMemory_DoesNotCatchIt()
	{
		// Arrange
		RecordingApprovalHook atOnce = new() { ThrowsSynchronously = new OutOfMemoryException() };
		RecordingApprovalHook inTheTask = new() { Faults = new OutOfMemoryException() };

		// Act and Assert
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await InvokeAsync(Filter(atOnce)));
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await InvokeAsync(Filter(inTheTask)));
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a hook that does not answer within the timeout denies with the code <c>approval.timeout</c>, to the millisecond: not before the timeout has passed on the clock, and at once when it has. The hook ignores its
	/// token, so only the filter can end the wait, and no timer is left.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookDoesNotAnswerInTime_DeniesWithTheTimeoutCode_OnTheFakeClock()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Ignoring(pending) };
		Task<string> call = InvokeAsync(Filter(hook)).AsTask();

		// Act
		Assert.Equal(1, _time.LiveTimerCount);
		_time.Advance(_timeout - TimeSpan.FromMilliseconds(1));

		// The timeout is a timer of the fake clock, which cancels the token of the hook inside Advance: a token that is not canceled means the wait cannot have ended.
		bool earlyExpiry = hook.Tokens[0].IsCancellationRequested;
		bool earlyEnd = call.IsCompleted;
		_time.Advance(TimeSpan.FromMilliseconds(1));
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.False(earlyExpiry);
		Assert.False(earlyEnd);
		Assert.Equal(RefusalText("approval.timeout"), refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.Equal(0, _continued);
		Assert.Equal(0, _time.LiveTimerCount);
		Assert.True(hook.Tokens[0].IsCancellationRequested);
	}

	/// <summary>
	/// Verifies that a hook that honours the token it is given, and so ends with a cancellation when the timeout passes, is still told apart from a cancellation by the caller: it denies with the code <c>approval.timeout</c>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookHonoursItsTokenAtTheTimeout_DeniesWithTheTimeoutCode()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Honouring(pending) };
		Task<string> call = InvokeAsync(Filter(hook)).AsTask();

		// Act
		_time.Advance(_timeout);
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.Equal(RefusalText("approval.timeout"), refusal.Message);
		Assert.Equal(0, _continued);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the failure that comes later from a hook which was given up on (it ignored its token) is read and dropped: the runtime never reports it as an unobserved task exception, and it changes nothing for the
	/// caller. The test does not read the task itself, since reading it would hide a missing observer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheAbandonedHookFailsLater_ItsFailureIsReadAndDropped()
	{
		// Arrange
		using UnobservedFaultWatch watch = new(LATE_HOOK_FAULT);

		// Act
		await GiveUpOnAHookThatFailsLaterAsync();
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
		Assert.Equal(0, _continued);
	}

	// The hook ignores its token, is given up on at the timeout, and then faults. Nothing here may keep the task of the hook alive afterwards, so that the runtime can finalize it if nobody read its failure.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private async Task GiveUpOnAHookThatFailsLaterAsync()
	{
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Ignoring(pending) };
		Task<string> call = InvokeAsync(Filter(hook)).AsTask();
		_time.Advance(_timeout);
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));
		pending.SetException(new IOException(LATE_HOOK_FAULT));
	}

	/// <summary>
	/// Verifies that a hook that answers after a wait shorter than the timeout is believed: the answer is an allowance, the operation runs, and the timer of the timeout is gone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookAnswersBeforeTheTimeout_UsesTheAnswer()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Ignoring(pending) };
		Task<string> call = InvokeAsync(Filter(hook)).AsTask();

		// Act
		_time.Advance(TimeSpan.FromSeconds(29));
		pending.SetResult(ApprovalDecision.Allow());
		string result = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		Assert.Equal("result", result);
		Assert.Equal(1, _continued);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a hook that answers with a denial after a wait is believed too.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookDeniesAfterAWait_UsesTheAnswer()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Ignoring(pending) };
		Task<string> call = InvokeAsync(Filter(hook)).AsTask();

		// Act
		_time.Advance(TimeSpan.FromSeconds(5));
		pending.SetResult(ApprovalDecision.Deny("four-eyes.missing"));
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.Equal(RefusalText("four-eyes.missing"), refusal.Message);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	#endregion

	#region Cancellation of the caller

	/// <summary>
	/// Verifies that the cancellation of the caller while the hook is waiting reaches the caller as the <see cref="OperationCanceledException"/> it is, and is not turned into a denial; the hook sees its token canceled, the pipeline
	/// never runs and no timer is left.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheCallerCancelsWhileTheHookWaits_PassesTheCancellationThrough()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Ignoring(pending) };
		using CancellationTokenSource caller = new();
		Task<string> call = InvokeWithTokenAsync(Filter(hook), context: null, caller.Token).AsTask();

		// Act
		await caller.CancelAsync();
		OperationCanceledException canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.IsNotType<DeviceUnsupportedException>(canceled);
		Assert.True(hook.Tokens[0].IsCancellationRequested);
		Assert.Equal(0, _continued);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller is passed through when the hook honours its token and ends with a cancellation itself.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheCallerCancelsAndTheHookHonoursTheToken_PassesTheCancellationThrough()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Honouring(pending) };
		using CancellationTokenSource caller = new();
		Task<string> call = InvokeWithTokenAsync(Filter(hook), context: null, caller.Token).AsTask();

		// Act
		await caller.CancelAsync();
		OperationCanceledException canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.IsNotType<DeviceUnsupportedException>(canceled);
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a token that is canceled before the call is passed through at once, without the hook being asked: a canceled caller is not a reason to start an approval.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheCallerHasCanceledAlready_DoesNotAskTheHook()
	{
		// Arrange
		RecordingApprovalHook hook = new();
		using CancellationTokenSource caller = new();
		await caller.CancelAsync();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await InvokeWithTokenAsync(Filter(hook), context: null, caller.Token));

		// Assert
		Assert.Empty(hook.Contexts);
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a hook which throws an <see cref="OperationCanceledException"/> because the caller canceled is not taken for a failure of the hook: the caller sees the cancellation.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookThrowsBecauseTheCallerCanceled_PassesTheCancellationThrough()
	{
		// Arrange
		using CancellationTokenSource caller = new();
		RecordingApprovalHook hook = new()
		{
			Handler = async (_, token) =>
			{
				await caller.CancelAsync();
				token.ThrowIfCancellationRequested();
				return ApprovalDecision.Allow();
			},
		};

		// Act
		OperationCanceledException canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await InvokeWithTokenAsync(Filter(hook), context: null, caller.Token));

		// Assert
		Assert.IsNotType<DeviceUnsupportedException>(canceled);
		Assert.Equal(0, _continued);
	}

	#endregion

	#region Several hooks

	/// <summary>
	/// Verifies that every hook is asked, in registration order, with the same context, and that the operation runs when all of them allow.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WithSeveralHooks_AsksEveryHookInOrder()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook first = new() { Log = log, Name = "first" };
		RecordingApprovalHook second = new() { Log = log, Name = "second" };
		RecordingApprovalHook third = new() { Log = log, Name = "third" };
		DeviceOperationContext context = ContextOf();

		// Act
		string result = await InvokeAsync(Filter(first, second, third), context);

		// Assert
		Assert.Equal("result", result);
		Assert.Equal(["first", "second", "third"], log.Events);
		Assert.Same(context, Assert.Single(first.Contexts));
		Assert.Same(context, Assert.Single(second.Contexts));
		Assert.Same(context, Assert.Single(third.Contexts));
		Assert.Equal(1, _continued);
	}

	/// <summary>
	/// Verifies that the first denial wins and stops the chain: the hooks after it are not asked, and the refusal carries the code of the hook that denied.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WithSeveralHooks_TheFirstDenialWinsAndStopsTheChain()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook first = new() { Log = log, Name = "first" };
		RecordingApprovalHook second = new() { Log = log, Name = "second", Decision = ApprovalDecision.Deny("second.said-no") };
		RecordingApprovalHook third = new() { Log = log, Name = "third", Decision = ApprovalDecision.Deny("third.said-no") };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(first, second, third)));

		// Assert
		Assert.Equal(RefusalText("second.said-no"), refusal.Message);
		Assert.Equal(["first", "second"], log.Events);
		Assert.Empty(third.Contexts);
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a hook that throws stops the chain like a denial does.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WithSeveralHooks_AHookThatThrowsStopsTheChain()
	{
		// Arrange
		RecordingApprovalHook first = new() { ThrowsSynchronously = new InvalidOperationException("boom") };
		RecordingApprovalHook second = new();

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(first, second)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
		Assert.Empty(second.Contexts);
	}

	/// <summary>
	/// Verifies that the timeout is the bound of each hook and not of the chain: a first hook that takes most of it does not shorten the time that the second one has.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WithSeveralHooks_EachHookHasTheWholeTimeout()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> slow = NewPending();
		TaskCompletionSource<ApprovalDecision> hanging = NewPending();
		RecordingApprovalHook first = new() { Handler = Ignoring(slow) };
		TaskCompletionSource secondAsked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Func<DeviceOperationContext, CancellationToken, ValueTask<ApprovalDecision>> hang = Ignoring(hanging);
		RecordingApprovalHook second = new()
		{
			Handler = (context, token) =>
			{
				_ = secondAsked.TrySetResult();
				return hang(context, token);
			},
		};
		Task<string> call = InvokeAsync(Filter(first, second)).AsTask();

		// Act
		_time.Advance(TimeSpan.FromSeconds(29));
		slow.SetResult(ApprovalDecision.Allow());
		await secondAsked.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		_time.Advance(TimeSpan.FromSeconds(29));
		bool earlyExpiry = second.Tokens[0].IsCancellationRequested;
		bool earlyEnd = call.IsCompleted;
		_time.Advance(TimeSpan.FromSeconds(1));
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.False(earlyExpiry);
		Assert.False(earlyEnd);
		Assert.Equal(RefusalText("approval.timeout"), refusal.Message);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the token a hook receives is its own, linked to the token of the caller: it can be canceled, and it is not the token of the caller.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_GivesTheHookALinkedToken()
	{
		// Arrange
		RecordingApprovalHook hook = new();
		using CancellationTokenSource caller = new();

		// Act
		_ = await InvokeWithTokenAsync(Filter(hook), context: null, caller.Token);

		// Assert
		CancellationToken given = Assert.Single(hook.Tokens);
		Assert.True(given.CanBeCanceled);
		Assert.NotEqual(caller.Token, given);
	}

	#endregion
}
