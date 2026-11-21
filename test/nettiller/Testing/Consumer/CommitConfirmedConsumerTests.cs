// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Consumer;

/// <summary>
/// Consumer-style tests of a session on the in-memory device with the manual clock: what a project that references the test-support package writes to check that its code confirms a commit in time, and that the device rolls the commit back when it does not.
/// </summary>
/// <remarks>
/// The tests use only the public surface of the packages: the builder verbs, the client, the device directory, the recording of the session and the manual clock. Every expected value is a literal or is read from the recording of the session.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitConfirmedConsumerTests : IAsyncDisposable
{
	private readonly ManualTimeProvider _clock = new();
	private readonly string _directory = Path.Combine(Path.GetTempPath(), "nettiller-consumer-confirm-" + Guid.NewGuid().ToString("N"));
	private ServiceProvider? _provider;

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_provider is not null)
		{
			await _provider.DisposeAsync();
		}

		if (Directory.Exists(_directory))
		{
			Directory.Delete(_directory, recursive: true);
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private ServiceProvider BuildHost(bool recorded)
	{
		(ServiceCollection services, INetTillerBuilder builder) = LabHost.Register(_clock, recorded ? _directory : null);
		_ = builder.UseFakeDeviceProtocol();
		if (recorded)
		{
			_ = builder.ConfigureDecorators(static decorators => decorators.AddRecording());
		}

		_provider = LabHost.BuildProvider(services);
		return _provider;
	}

	/// <summary>
	/// Verifies that a commit that is confirmed within five minutes is in force at once, still in force one millisecond before the deadline, and rolled back by the device when the clock reaches the deadline. The deadline is read from the recording of the session: it is the
	/// moment at which the session wrote the commit line, on the clock of the host, plus five minutes, so nothing of how long the client waited after the commit enters the check.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitConfirmed_NotConfirmedBeforeTheDeadline_IsRolledBackAtTheDeadlineAndNotBefore()
	{
		// Arrange
		ServiceProvider provider = BuildHost(recorded: true);
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);
		TimeSpan connectedAt = _clock.Elapsed;

		// Act
		await provider.GetRequiredService<INetTillerClient>().ExecuteAsync(LabHost.Target(), async (session, token) =>
		{
			_ = await session.SendConfigAsync(["set a"], new ConfigOptions { ExitConfigMode = false }, token);
			return await session.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromMinutes(5) }, token);
		}, Ct);
		SessionRecording recording = await TranscriptReader.ReadFilesAsync(Directory.GetFiles(Path.Combine(_directory, "recordings"), "*.ndjson"), Ct);
		TimeSpan committedAt = connectedAt + recording.Entries.Single(static entry => entry.Direction == TranscriptDirection.Write && entry.Text!.StartsWith("commit confirmed", StringComparison.Ordinal)).Offset;
		TimeSpan deadline = committedAt + TimeSpan.FromMinutes(5);
		(bool waitsAtOnce, IReadOnlyList<string> runningAtOnce) = (device.AwaitsConfirmation, device.Running);
		_clock.Advance(deadline - TimeSpan.FromMilliseconds(1) - _clock.Elapsed);
		(bool waitsBefore, IReadOnlyList<string> runningBefore, int rollbacksBefore) = (device.AwaitsConfirmation, device.Running, device.Rollbacks);
		_clock.Advance(TimeSpan.FromMilliseconds(1));

		// Assert
		Assert.True(waitsAtOnce);
		Assert.Equal(["set a"], runningAtOnce);
		Assert.True(waitsBefore);
		Assert.Equal(["set a"], runningBefore);
		Assert.Equal(0, rollbacksBefore);
		Assert.False(device.AwaitsConfirmation);
		Assert.Empty(device.Running);
		Assert.Equal((1, 1), (device.Commits, device.Rollbacks));
	}

	/// <summary>
	/// Verifies that a plain commit that follows a confirmed one confirms it: the change stays on the device however far the clock runs afterwards, and the device never rolls back.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitConfirmed_ConfirmedByACommitBeforeTheDeadline_StaysWhateverTheClockDoes()
	{
		// Arrange
		ServiceProvider provider = BuildHost(recorded: false);
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);

		// Act
		await provider.GetRequiredService<INetTillerClient>().ExecuteAsync(LabHost.Target(), async (session, token) =>
		{
			_ = await session.SendConfigAsync(["set a"], new ConfigOptions { ExitConfigMode = false }, token);
			_ = await session.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromMinutes(5) }, token);
			_clock.Advance(TimeSpan.FromMinutes(4));
			return await session.CommitAsync(cancellationToken: token);
		}, Ct);
		_clock.Advance(TimeSpan.FromHours(1));

		// Assert
		Assert.False(device.AwaitsConfirmation);
		Assert.Equal(["set a"], device.Running);
		Assert.Equal((2, 0), (device.Commits, device.Rollbacks));
	}
}
