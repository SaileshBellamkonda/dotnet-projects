// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

public sealed partial class MikroTikLiveTests
{
	/// <summary>
	/// Verifies the first shape of a failed command on the real node: <c>/bogus</c> sent as a command returns the text of the router, <c>bad command name bogus (line 1 column 2)</c>, with no exception and the
	/// usual prompt after it.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Command_Unknown_ReturnsTheDeviceTextWithoutAnException()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result = await live.Client.SendCommandAsync(router.Target, "/bogus", null, limit.Token);

		// Assert
		Assert.Equal(BOGUS_TEXT, result.Output.Trim());
		Assert.Equal(OperationalPrompt, result.Prompt);
	}

	/// <summary>
	/// Verifies the second shape of a failed command: <c>/bogus</c> sent as a configuration line throws <see cref="DeviceConfigException"/> for line 0, with the line as the command and the text of the router as the
	/// matched error, and the session is still known to be in order.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_UnknownLine_ThrowsWithTheLineAndTheDeviceText()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		DeviceConfigException exception;
		bool shellStateKnown;
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (session)
		{
			exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["/bogus"], _send, limit.Token));
			shellStateKnown = session.IsShellStateKnown;
		}

		// Assert
		Assert.Equal(0, exception.LineIndex);
		Assert.Equal("/bogus", exception.Command);
		Assert.Equal(BOGUS_TEXT, exception.MatchedError);
		Assert.True(shellStateKnown);
	}

	/// <summary>
	/// Verifies that a rejected line stops the send: the line before it is on the router (and the exception says that one line is retained), the line after it is never written, and only the two lines up to the
	/// rejected one were sent. The bridge is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_RejectedLine_LeavesTheLinesAfterItUnwritten()
	{
		// Arrange
		const string BEFORE = "nt-live-before";
		const string AFTER = "nt-live-after";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		DeviceConfigException exception;
		int written;
		string? before;
		string? after;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([$"/interface bridge add name={BEFORE}", "/bogus", $"/interface bridge add name={AFTER}"], _send, limit.Token));
				written = session.ConfigLinesSent;
				before = await FlagsAsync(session, BEFORE, limit.Token);
				after = await FlagsAsync(session, AFTER, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend([$"/interface bridge remove [find name={BEFORE}]", $"/interface bridge remove [find name={AFTER}]"], _send));
		}

		// Assert
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(1, exception.RetainedLineCount);
		Assert.Equal(2, written);
		Assert.Equal("R", before);
		Assert.Null(after);
	}

	/// <summary>
	/// Verifies that a session goes on after a rejected line: the engine judged the rejection from a complete reply, so the shell state is still known, the next command is answered at the usual prompt, and a
	/// further configuration send on the same session is applied.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Session_AfterARejectedLine_AnswersTheNextCommandAndTheNextSend()
	{
		// Arrange
		const string BRIDGE = "nt-live-reuse";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		bool shellStateKnown;
		CommandResult next;
		string? created;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["/bogus"], _send, limit.Token));
				shellStateKnown = session.IsShellStateKnown;
				next = await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
				_ = await session.SendConfigAsync([$"/interface bridge add name={BRIDGE}"], _send, limit.Token);
				created = await FlagsAsync(session, BRIDGE, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveBridge(BRIDGE));
		}

		// Assert
		Assert.True(shellStateKnown);
		Assert.Equal(IDENTITY, IdentityName(next.Output));
		Assert.Equal(OperationalPrompt, next.Prompt);
		Assert.Equal("R", created);
	}

	/// <summary>
	/// Verifies what cancellation leaves behind: a <c>ping</c> that runs until it is interrupted is cancelled through its token, and the session then cannot vouch for its shell
	/// (<see cref="DeviceSession.IsShellStateKnown"/> is <see langword="false"/>) and fails a further operation, while the router has dropped the connection and answers a new session with the identity it had.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Cancel_DuringAPing_MarksTheShellUnknownAndTheRouterAnswersANewSession()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
		int before = await PollAsync(router.CountSshConnectionsAsync, static count => count == 0, _stateSettles, limit.Token);

		// Act
		bool runningWhenCancelled;
		Exception? cancelled;
		bool shellStateKnown;
		Exception? furtherOperation;
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (session)
		{
			Task<CommandResult> running = session.SendCommandAsync(LongCommand, null, cancel.Token);
			await Task.Delay(_runBeforeCancel, limit.Token);
			runningWhenCancelled = !running.IsCompleted;
			await cancel.CancelAsync();
			cancelled = await Record.ExceptionAsync(() => running);
			shellStateKnown = session.IsShellStateKnown;
			furtherOperation = await Record.ExceptionAsync(() => session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token));
		}

		int after = await PollAsync(router.CountSshConnectionsAsync, count => count == before, _stateSettles, limit.Token);
		CommandResult again;
		DeviceSession next = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (next)
		{
			again = await next.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
		}

		// Assert
		Assert.True(runningWhenCancelled, $"`{LongCommand}` ended by itself within {_runBeforeCancel.TotalSeconds:F0} s, so the test did not cancel a running command.");
		Assert.IsAssignableFrom<OperationCanceledException>(cancelled);
		Assert.False(shellStateKnown);
		Assert.NotNull(furtherOperation);
		Assert.Equal(before, after);
		Assert.Equal(IDENTITY, IdentityName(again.Output));
		Assert.Equal(OperationalPrompt, again.Prompt);
	}

	/// <summary>
	/// Verifies the question a command leaves open when an argument is missing, sent as a command: <c>/ip address add address=1.2.3.4</c> makes the router print <c>interface:</c> and wait on that line, the
	/// session cancels the question with Ctrl-C and fails the command with <see cref="DeviceReadException"/>, nothing is applied, the shell state is still known, and the next command is answered at the usual
	/// prompt. A stray address is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Command_WithAMissingArgument_IsCancelledByTheSessionAndTheSessionGoesOn()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		Exception? failure;
		bool shellStateKnown;
		CommandResult next;
		CommandResult applied;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				failure = await Record.ExceptionAsync(() => session.SendCommandAsync(MISSING_ARGUMENT, null, limit.Token));
				shellStateKnown = session.IsShellStateKnown;
				next = await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
				applied = await session.SendCommandAsync(ADDRESS_LISTING, null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveAddress());
		}

		// Assert
		Assert.IsType<DeviceReadException>(failure);
		Assert.True(shellStateKnown);
		Assert.Equal(IDENTITY, IdentityName(next.Output));
		Assert.Equal(OperationalPrompt, next.Prompt);
		Assert.Equal(string.Empty, applied.Output.Trim());
	}

	/// <summary>
	/// Verifies the same question in a configuration send: the line that leaves it open is rejected with <see cref="DeviceConfigException"/> for line 0 whose matched error is the question, the line after it is never
	/// written (no bridge appears), nothing was retained, and the session goes on answering at the usual prompt. A stray address and the bridge are removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_LineWithAMissingArgument_IsRejectedAndTheNextLineIsNeverWritten()
	{
		// Arrange
		const string BRIDGE = "nt-live-never";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		DeviceConfigException exception;
		int written;
		bool shellStateKnown;
		CommandResult next;
		string? bridge;
		CommandResult applied;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([MISSING_ARGUMENT, $"/interface bridge add name={BRIDGE}"], _send, limit.Token));
				written = session.ConfigLinesSent;
				shellStateKnown = session.IsShellStateKnown;
				next = await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
				bridge = await FlagsAsync(session, BRIDGE, limit.Token);
				applied = await session.SendCommandAsync(ADDRESS_LISTING, null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveAddress());
			await RestoreAsync(router, RemoveBridge(BRIDGE));
		}

		// Assert
		Assert.Equal(0, exception.LineIndex);
		Assert.Equal(MISSING_ARGUMENT, exception.Command);
		Assert.Contains("interface:", exception.MatchedError, StringComparison.Ordinal);
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.Equal(1, written);
		Assert.True(shellStateKnown);
		Assert.Equal(PromptOf(IDENTITY), next.Prompt);
		Assert.Null(bridge);
		Assert.Equal(string.Empty, applied.Output.Trim());
	}
}
