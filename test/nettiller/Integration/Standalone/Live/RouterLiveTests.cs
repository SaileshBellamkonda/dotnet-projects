// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The rows that every router class of the Core-only live tier runs against its real node, through the public session API: open and one show command, a rejected configuration line, cancellation of a
/// running command, close, and two sessions to one node. The platform classes derive from it, give their platform's facts, and add the rows that differ by platform (configuration, discard, the commit
/// model, detection).
/// </summary>
/// <typeparam name="TLab">The lab fixture of the platform.</typeparam>
/// <param name="lab">The lab of the class.</param>
/// <remarks>
/// The node is shared by the tests of the class, so each test changes only what it owns and puts it back. Every await on the device is bounded (<see cref="TIMEOUT_MILLISECONDS"/> per test,
/// <see cref="CallLimit"/> per call), because a closed published port hangs instead of refusing on Rancher Desktop/WSL2.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers the test methods of a base class only on public types.")]
public abstract class RouterLiveTests<TLab>(TLab lab) : IClassFixture<TLab>
	where TLab : RouterLab
{
	/// <summary>The limit of one test.</summary>
	protected const int TIMEOUT_MILLISECONDS = 300_000;

	private static readonly TimeSpan _cancellationBound = TimeSpan.FromSeconds(1);

	private static readonly TimeSpan _runBeforeCancel = TimeSpan.FromSeconds(2);

	private static readonly TimeSpan _connectionsSettle = TimeSpan.FromSeconds(15);

	/// <summary>Gets the limit of one call to the node.</summary>
	private protected static TimeSpan CallLimit { get; } = TimeSpan.FromSeconds(150);

	/// <summary>Gets the lab of the class.</summary>
	protected TLab Lab { get; } = lab;

	/// <summary>Gets a pattern that the output of the node's show command matches.</summary>
	private protected abstract string ShowPattern { get; }

	/// <summary>Gets the prompt of the node in operational mode, as the session reports it.</summary>
	private protected abstract string OperationalPrompt { get; }

	/// <summary>Gets a read-only command that runs until it is interrupted.</summary>
	private protected abstract string LongCommand { get; }

	/// <summary>Gets a send that the node rejects: lines, the index of the rejected one, and a piece of the device's own text of the rejection.</summary>
	private protected abstract RejectedSend Rejected { get; }

	/// <summary>
	/// Verifies a session from open to close on the real node: the login, the session preparation and one show command, whose output and prompt are the node's own.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Session_OpenAndShow_AnswersAtTheOperationalPrompt()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		Note($"{router.Node.Name}: {router.Image} at {router.Node.Address}");

		// Act
		CommandResult result;
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (session)
		{
			result = await session.SendCommandAsync(router.Node.ShowCommand, null, limit.Token);
		}

		// Assert
		Assert.Matches(ShowPattern, result.Output);
		Assert.Equal(OperationalPrompt, result.Prompt);
	}

	/// <summary>
	/// Verifies a configuration line the real node rejects: the send stops at that line and raises <see cref="DeviceConfigException"/> with the line's position, and the device's own text of the rejection is
	/// in the bounded fields that carry it (<see cref="DeviceConfigException.Output"/>, <see cref="DeviceConfigException.MatchedError"/>) and nowhere else: not in the message, not in the rendered
	/// exception, not in a log line of any level.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_RejectedLine_ReportsTheDeviceTextOnlyInItsBoundedFields()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		RejectedSend rejected = Rejected;

		// Act
		DeviceConfigException exception;
		try
		{
			exception = await Assert.ThrowsAsync<DeviceConfigException>(() => live.Client.SendConfigAsync(router.Target, rejected.Lines, rejected.Options, limit.Token));
		}
		finally
		{
			await RestoreAsync(router, rejected.Restore);
		}

		// Assert
		Assert.Equal(rejected.RejectedIndex, exception.LineIndex);
		Assert.Equal(rejected.Lines[rejected.RejectedIndex], exception.Command);
		Assert.Contains(rejected.DeviceText, exception.Output, StringComparison.Ordinal);
		Assert.False(string.IsNullOrEmpty(exception.MatchedError));
		Assert.DoesNotContain(rejected.Lines[rejected.RejectedIndex], exception.Message, StringComparison.Ordinal);
		DeviceTextProbe.AssertExceptionIsClean(rejected.DeviceText, exception);
		DeviceTextProbe.AssertLogsAreClean(rejected.DeviceText, live.Logs);
	}

	/// <summary>
	/// Verifies cancellation on the real node: a read-only command that would run until interrupted is cancelled through its token, the call ends with <see cref="OperationCanceledException"/> within one
	/// second of the cancellation, and a new session to the node answers afterwards.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Cancel_DuringALongReadOnlyCommand_EndsWithinOneSecondAndTheNodeAnswersAgain()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);

		// Act
		bool runningWhenCancelled;
		Exception? failure;
		TimeSpan elapsed;
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (session)
		{
			Task<CommandResult> running = session.SendCommandAsync(LongCommand, null, cancel.Token);
			await Task.Delay(_runBeforeCancel, limit.Token);
			runningWhenCancelled = !running.IsCompleted;
			Stopwatch stopwatch = Stopwatch.StartNew();
			await cancel.CancelAsync();
			failure = await Record.ExceptionAsync(() => running);
			elapsed = stopwatch.Elapsed;
		}

		CommandResult again;
		DeviceSession next = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (next)
		{
			again = await next.SendCommandAsync(router.Node.ShowCommand, null, limit.Token);
		}

		Note($"`{LongCommand}` cancelled after {_runBeforeCancel.TotalSeconds:F0} s; the call ended {elapsed.TotalMilliseconds:F0} ms after the cancellation.");

		// Assert
		Assert.True(runningWhenCancelled, $"`{LongCommand}` ended by itself within {_runBeforeCancel.TotalSeconds:F0} s, so the test did not cancel a running command.");
		Assert.IsAssignableFrom<OperationCanceledException>(failure);
		Assert.True(elapsed < _cancellationBound, $"The cancelled call ended {elapsed.TotalMilliseconds:F0} ms after the cancellation.");
		Assert.Matches(ShowPattern, again.Output);
	}

	/// <summary>
	/// Verifies close on the real node: while a session is open the node holds one SSH connection more; closing it returns within the session's close timeout, and the node itself reports the connection gone.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Close_DisposingTheSession_EndsItsConnectionOnTheNode()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		int before = await PollAsync(router.CountSshConnectionsAsync, static count => count == 0, _connectionsSettle, limit.Token);

		// Act
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		int open = await router.CountSshConnectionsAsync(limit.Token);
		Stopwatch stopwatch = Stopwatch.StartNew();
		await session.DisposeAsync();
		TimeSpan close = stopwatch.Elapsed;
		int after = await PollAsync(router.CountSshConnectionsAsync, count => count == before, _connectionsSettle, limit.Token);
		Note($"Close took {close.TotalMilliseconds:F0} ms; SSH connections on the node: {before} before, {open} open, {after} after.");

		// Assert
		Assert.Equal(0, before);
		Assert.Equal(1, open);
		Assert.True(close < router.Node.Connection.SessionCloseTimeout, $"The close took {close.TotalMilliseconds:F0} ms.");
		Assert.Equal(0, after);
	}

	/// <summary>
	/// Verifies two sessions to one real node: both are open at the same time (the node holds two SSH connections), both answer a command sent to them at the same moment, and closing one leaves the other
	/// answering.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TwoSessions_ToOneNode_AnswerSideBySide()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		// A router that throttles logins may have to be retried for each of the two logins in turn, which takes longer than one call.
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, router.RetriesRefusedLogins ? CallLimit + TimeSpan.FromSeconds(90) : CallLimit);
		_ = await PollAsync(router.CountSshConnectionsAsync, static count => count == 0, _connectionsSettle, limit.Token);

		// Act
		Task<DeviceSession> opening = live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		if (router.RetriesRefusedLogins)
		{
			// Two retry loops at once are the likely reason such a router once refused both logins until the retries gave up.
			_ = await opening;
		}

		DeviceSession[] sessions = await Task.WhenAll(opening, live.Factory.ConnectAsync(router.Node.Connection, limit.Token));
		await using DeviceSession first = sessions[0];
		await using DeviceSession second = sessions[1];
		int open = await router.CountSshConnectionsAsync(limit.Token);
		CommandResult[] together = await Task.WhenAll(first.SendCommandAsync(router.Node.ShowCommand, null, limit.Token), second.SendCommandAsync(router.Node.ShowCommand, null, limit.Token));
		await first.DisposeAsync();
		CommandResult afterwards = await second.SendCommandAsync(router.Node.ShowCommand, null, limit.Token);

		// Assert
		Assert.Equal(2, open);
		Assert.All(together, result => Assert.Matches(ShowPattern, result.Output));
		Assert.Matches(ShowPattern, afterwards.Output);
		Assert.Equal(OperationalPrompt, afterwards.Prompt);
	}

	/// <summary>Writes a line to the test output and the diagnostic stream.</summary>
	/// <param name="message">The line.</param>
	private protected static void Note(string message)
	{
		TestContext.Current.TestOutputHelper?.WriteLine(message);
		TestContext.Current.SendDiagnosticMessage(message);
	}

	/// <summary>Puts the configuration of the node back with a committed send, best effort: a failure here must not hide the failure of the test that called it, so it goes to the output only.</summary>
	/// <param name="router">The node.</param>
	/// <param name="lines">The lines that undo what the test changed; nothing is sent when there are none.</param>
	/// <returns>A task that completes when the attempt is over.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Restoring the node runs in a finally block: whatever goes wrong there must not replace the failure of the test.")]
	private protected static async Task RestoreAsync(RouterNode router, RestoreSend? lines)
	{
		ArgumentNullException.ThrowIfNull(router);

		if (lines is null)
		{
			return;
		}

		try
		{
			using RouterClient live = RouterClient.Create(router);
			using CancellationTokenSource limit = new(CallLimit);
			_ = await live.Client.SendConfigAsync(router.Target, lines.Lines, lines.Options, limit.Token);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			Note($"Restoring the {router.Node.Name} node ({string.Join("; ", lines.Lines)}) failed: {ex.GetType().Name}: {ex.Message}");
		}
	}

	/// <summary>Reads a value until it is accepted or the time is up, and returns the last value read.</summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="read">Reads the value.</param>
	/// <param name="accept">Says whether a value is the one waited for.</param>
	/// <param name="timeout">How long to read.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The first accepted value, or the last value read when none was accepted in time.</returns>
	private protected static async Task<T> PollAsync<T>(Func<CancellationToken, Task<T>> read, Func<T, bool> accept, TimeSpan timeout, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(read);
		ArgumentNullException.ThrowIfNull(accept);

		Stopwatch stopwatch = Stopwatch.StartNew();
		T value = await read(cancellationToken);
		while (!accept(value) && stopwatch.Elapsed < timeout)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
			value = await read(cancellationToken);
		}

		return value;
	}
}

/// <summary>A configuration send that the node rejects, and how to undo what it may have left.</summary>
/// <param name="Lines">The lines, in order.</param>
/// <param name="RejectedIndex">The position of the line the node rejects.</param>
/// <param name="DeviceText">A piece of the node's own text of the rejection.</param>
/// <param name="Options">The options of the send.</param>
/// <param name="Restore">The send that undoes the lines before the rejected one, or <see langword="null"/> when the platform keeps none of them.</param>
internal sealed record RejectedSend(IReadOnlyList<string> Lines, int RejectedIndex, string DeviceText, ConfigOptions Options, RestoreSend? Restore);

/// <summary>A configuration send that puts the node back.</summary>
/// <param name="Lines">The lines.</param>
/// <param name="Options">The options of the send.</param>
internal sealed record RestoreSend(IReadOnlyList<string> Lines, ConfigOptions Options);
