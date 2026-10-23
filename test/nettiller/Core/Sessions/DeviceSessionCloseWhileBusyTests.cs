// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of closing a session while an operation still runs: the close refuses new operations at once, lets the running one finish for part of <see cref="DeviceConnectionOptions.SessionCloseTimeout"/>,
/// then cancels it, and never lets the cleanup of the session read or write beside an operation that still uses the read engine.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionCloseWhileBusyTests
{
	private const string REPLY = "show clock\r\n12:00:00 UTC\r\nrouter>";

	private static readonly TimeSpan _closeTimeout = TimeSpan.FromSeconds(4);

	private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(50);

	private readonly ManualTimeProvider _time = new();

	private readonly CapturingLogger _logger = new();

	private readonly Guid _sessionId = Guid.CreateVersion7();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static CommandOptions NoPromptSearch => new() { RefreshPrompt = false };

	private async Task<DeviceSession> OpenAsync(OverlapTransport transport, bool restoresSettings = false)
	{
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos();
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder()
			.Add(descriptor.Name, () => restoresSettings ? new RestoringDriver(descriptor) : new DescriptorDriver(descriptor))
			.Build();
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 2222,
			DeviceType = descriptor.Name,
			Transport = TransportDescriptor.ForSshLike(),
			SessionId = _sessionId,
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			Logger = _logger,
			DriverRegistry = registry,
			SessionCloseTimeout = _closeTimeout,
			ReadTimeout = TimeSpan.FromHours(1),
		};
		return await DeviceSession.CreateAsync(transport, options, Ct);
	}

	// Moves the fake clock in small steps, with a real pause between them so that the work the session continues with on other threads gets its turn, until the close is over.
	private async Task<TimeSpan> DriveAsync(Task closing, TimeSpan before)
	{
		for (int i = 0; i < 600 && !closing.IsCompleted; i++)
		{
			_time.Advance(_step);
			await Task.Delay(1, Ct);
		}

		await closing.WaitAsync(TimeSpan.FromSeconds(5), Ct);
		return _time.Elapsed - before;
	}

	private static void WaitUntil(Func<bool> condition) =>
		Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(30)), "The condition was not reached.");

	/// <summary>
	/// Verifies that a close that starts while a command waits for its reply writes nothing and reads nothing of its own until the command ended: the engine has one user at a time.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhileACommandWaitsForItsReply_WritesNothingUntilTheCommandEnded()
	{
		// Arrange
		await using OverlapTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport);
		transport.Gate.Block();
		Task<CommandResult> running = session.SendCommandAsync("show clock", NoPromptSearch, Ct);
		int writes = transport.Gate.Writes.Count;

		// Act: DisposeAsync returns its task only once the close waits for the command, so what it has not written by now it does not write before the command ends.
		Task closing = session.DisposeAsync().AsTask();
		_time.Advance(TimeSpan.FromSeconds(1));
		int writesWhileTheCommandRuns = transport.Gate.Writes.Count;
		bool closedEarly = closing.IsCompleted;
		transport.Gate.Emit(REPLY);
		transport.Gate.Release();
		CommandResult result = await running.WaitAsync(TimeSpan.FromSeconds(5), Ct);
		await DriveAsync(closing, _time.Elapsed);

		// Assert
		Assert.False(closedEarly);
		Assert.Equal(writes, writesWhileTheCommandRuns);
		Assert.Empty(transport.WritesWhileReading);
		Assert.Equal(1, transport.MostReadsAtOnce);
		Assert.Contains("12:00:00 UTC", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a command that finishes within the close timeout completes normally, after which the session logs out as it does when it is idle, and ends closed without an abort.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCommandFinishesInTime_LogsOutAfterItAndEndsClosed()
	{
		// Arrange
		await using OverlapTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport);
		transport.Gate.Block();
		Task<CommandResult> running = session.SendCommandAsync("show clock", NoPromptSearch, Ct);
		Task closing = session.DisposeAsync().AsTask();
		_time.Advance(TimeSpan.FromSeconds(1));

		// Act
		transport.Gate.Emit(REPLY);
		transport.Gate.Release();
		CommandResult result = await running.WaitAsync(TimeSpan.FromSeconds(5), Ct);
		await DriveAsync(closing, _time.Elapsed);

		// Assert
		Assert.Contains("12:00:00 UTC", result.Output, StringComparison.Ordinal);
		List<string> writes = [.. transport.Gate.Writes];
		Assert.True(writes.IndexOf("show clock\n") < writes.IndexOf("exit\n"));
		Assert.Equal("exit\n", writes[^1]);
		Assert.True(session.IsShellStateKnown);
		Assert.False(session.IsAlive);
		Assert.True(transport.Gate.Disposed);
		Assert.Equal(0, transport.AbortCalls);
		Assert.Empty(transport.WritesWhileReading);
	}

	/// <summary>
	/// Verifies that an operation that starts after the close was requested is refused the way an operation on a closed session is, and writes nothing.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AfterTheCloseWasRequestedDuringACommand_ThrowsObjectDisposed()
	{
		// Arrange
		await using OverlapTransport transport = new(_time, "router>");
		transport.ReleaseOnCancel = true;
		DeviceSession session = await OpenAsync(transport);
		transport.Gate.Block();
		Task<CommandResult> running = session.SendCommandAsync("show clock", NoPromptSearch, Ct);
		Task closing = session.DisposeAsync().AsTask();

		// Act
		// Assert
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => session.SendCommandAsync("show version", cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => session.SendConfigAsync(["hostname x"], cancellationToken: Ct));
		Assert.DoesNotContain("show version\n", transport.Gate.Writes);
		Assert.False(session.IsAlive);

		await DriveAsync(closing, _time.Elapsed);
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));
	}

	/// <summary>
	/// Verifies that a command that is still running when the wait for it runs out is cancelled by the session itself (the token of the caller is never cancelled), that a driver whose cleanup restores a
	/// setting of the device then finds the prompt again and runs that cleanup, and that nothing is read or written beside the command.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCommandRunsPastTheWait_CancelsItAndRunsTheRestoringCleanupAfterIt()
	{
		// Arrange
		await using OverlapTransport transport = new(_time, "router>");
		transport.ReleaseOnCancel = true;
		DeviceSession session = await OpenAsync(transport, restoresSettings: true);
		transport.Gate.Block();
		using CancellationTokenSource callerToken = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<CommandResult> running = session.SendCommandAsync("show clock", NoPromptSearch, callerToken.Token);
		int writes = transport.Gate.Writes.Count;
		TimeSpan before = _time.Elapsed;

		// Act
		Task closing = session.DisposeAsync().AsTask();
		TimeSpan took = await DriveAsync(closing, before);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));
		Assert.False(callerToken.IsCancellationRequested);
		Assert.Equal(["\n", "restore\n", "exit\n"], transport.Gate.Writes.Skip(writes));
		Assert.Empty(transport.WritesWhileReading);
		Assert.Equal(0, transport.AbortCalls);
		Assert.False(session.IsShellStateKnown);
		Assert.True(transport.Gate.Disposed);
		Assert.True(took >= _closeTimeout / 2);
		Assert.True(took <= _closeTimeout);
	}

	/// <summary>
	/// Verifies that a command that is still running when the wait for it runs out is cancelled, and that a driver that restores nothing aborts the transport and sends no cleanup.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCommandRunsPastTheWait_CancelsItAndAbortsForADriverThatRestoresNothing()
	{
		// Arrange
		await using OverlapTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport);
		transport.Gate.Block();
		Task<CommandResult> running = session.SendCommandAsync("show clock", NoPromptSearch, Ct);
		int writes = transport.Gate.Writes.Count;
		TimeSpan before = _time.Elapsed;

		// Act
		Task closing = session.DisposeAsync().AsTask();
		TimeSpan took = await DriveAsync(closing, before);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));
		Assert.Equal(1, transport.AbortCalls);
		Assert.Equal(writes, transport.Gate.Writes.Count);
		Assert.False(session.IsShellStateKnown);
		Assert.True(transport.Gate.Disposed);
		Assert.True(took <= _closeTimeout);
	}

	/// <summary>
	/// Verifies that a command that does not stop when it is cancelled leads to an abort of the transport, one warning that names the session and says that settings of the device may not have been
	/// restored, no cleanup at all, and a close that is over within the close timeout.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCommandNeverLetsGo_AbortsTheTransportAndWarnsOnce()
	{
		// Arrange
		await using OverlapTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport, restoresSettings: true);
		transport.Gate.Block();
		transport.IgnoreCancellation = true;
		Task<CommandResult> running = session.SendCommandAsync("show clock", NoPromptSearch, Ct);
		int writes = transport.Gate.Writes.Count;
		WaitUntil(() => transport.ReadsInFlight == 1);
		TimeSpan before = _time.Elapsed;

		// Act
		Task closing = session.DisposeAsync().AsTask();
		TimeSpan took = await DriveAsync(closing, before);

		// Assert
		Assert.Equal(1, transport.AbortCalls);
		Assert.Equal(1, transport.ReadsInFlightAtAbort);
		Assert.Equal(writes, transport.Gate.Writes.Count);
		CapturedLog warning = Assert.Single(_logger.Entries, static entry => entry.Level == LogLevel.Warning);
		Assert.Contains(_sessionId.ToString(), warning.Message, StringComparison.Ordinal);
		Assert.Contains("cisco_ios", warning.Message, StringComparison.Ordinal);
		Assert.Contains("may not have been restored", warning.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, _logger.AllText, StringComparison.Ordinal);
		Assert.False(session.IsShellStateKnown);
		Assert.True(transport.Gate.Disposed);
		Assert.True(took <= _closeTimeout);
		_ = await Assert.ThrowsAnyAsync<Exception>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));
	}

	/// <summary>
	/// Verifies that the time of the whole close stays inside one close timeout when the device stops answering after the command was cancelled: the cleanup gets what the wait left of it.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheDeviceStopsAnsweringAfterTheCancel_EndsWithinTheCloseTimeout()
	{
		// Arrange
		await using OverlapTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport, restoresSettings: true);
		transport.Gate.Block();
		Task<CommandResult> running = session.SendCommandAsync("show clock", NoPromptSearch, Ct);
		TimeSpan before = _time.Elapsed;

		// Act
		Task closing = session.DisposeAsync().AsTask();
		TimeSpan took = await DriveAsync(closing, before);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));
		Assert.True(took > _closeTimeout / 2);
		Assert.True(took <= _closeTimeout + _step);
		Assert.True(transport.Gate.Disposed);
		Assert.Empty(transport.WritesWhileReading);
	}

	/// <summary>A driver whose cleanup restores a setting of the device: it writes <c>restore</c>, then logs out.</summary>
	/// <param name="descriptor">The description of the platform.</param>
	private sealed class RestoringDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
	{
		public override bool CleanupRestoresDeviceSettings => true;

		protected internal override async ValueTask CleanupAsync(DriverContext context, CancellationToken cancellationToken)
		{
			await context.WriteLineAsync("restore", cancellationToken).ConfigureAwait(false);
			await context.WriteLineAsync("exit", cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// A transport over a <see cref="GatedTransport"/> that notes every write that starts while a wait for data is in progress (two users of the read engine at once), can ignore the cancellation of a wait
	/// the way a blocked call inside a wire library does until it is aborted, and counts the aborts.
	/// </summary>
	private sealed class OverlapTransport : IDeviceTransport, IAbortableTransport
	{
		private readonly Lock _sync = new();

		private readonly List<string> _writesWhileReading = [];

		private readonly TaskCompletionSource _stuck = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _readsInFlight;

		private int _mostReadsAtOnce;

		private int _readsInFlightAtAbort;

		private int _abortCalls;

		private bool _aborted;

		internal OverlapTransport(ManualTimeProvider time, string prompt)
		{
			Gate = new GatedTransport(time, prompt);
		}

		internal GatedTransport Gate { get; }

		/// <summary>Gets or sets whether the device answers again once a wait was cancelled: the gate is opened.</summary>
		internal bool ReleaseOnCancel { get; set; }

		/// <summary>Gets or sets whether a wait for data ignores its token and ends only when the transport is aborted.</summary>
		internal bool IgnoreCancellation { get; set; }

		internal int ReadsInFlight => Volatile.Read(ref _readsInFlight);

		internal int MostReadsAtOnce => Volatile.Read(ref _mostReadsAtOnce);

		internal int ReadsInFlightAtAbort => Volatile.Read(ref _readsInFlightAtAbort);

		internal int AbortCalls => Volatile.Read(ref _abortCalls);

		internal IReadOnlyList<string> WritesWhileReading
		{
			get
			{
				lock (_sync)
				{
					return [.. _writesWhileReading];
				}
			}
		}

		public bool IsAlive
		{
			get
			{
				lock (_sync)
				{
					return !_aborted && Gate.IsAlive;
				}
			}
		}

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
		{
			if (ReadsInFlight > 0)
			{
				lock (_sync)
				{
					_writesWhileReading.Add(data);
				}
			}

			return Gate.WriteAsync(data, cancellationToken);
		}

		public string ReadAvailable() => Gate.ReadAvailable();

		public async ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
		{
			int inFlight = Interlocked.Increment(ref _readsInFlight);
			lock (_sync)
			{
				_mostReadsAtOnce = Math.Max(_mostReadsAtOnce, inFlight);
			}

			try
			{
				if (IgnoreCancellation)
				{
					await _stuck.Task.ConfigureAwait(false);
					return false;
				}

				return await Gate.WaitForDataAsync(timeout, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (ReleaseOnCancel)
			{
				Gate.Release();
				throw;
			}
			finally
			{
				_ = Interlocked.Decrement(ref _readsInFlight);
			}
		}

		public ValueTask DisposeAsync() => Gate.DisposeAsync();

		public void Abort()
		{
			lock (_sync)
			{
				_aborted = true;
			}

			Volatile.Write(ref _readsInFlightAtAbort, ReadsInFlight);
			_ = Interlocked.Increment(ref _abortCalls);
			_ = _stuck.TrySetException(new IOException("The transport was aborted."));
		}
	}
}
