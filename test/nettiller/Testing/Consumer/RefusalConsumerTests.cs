// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Consumer;

/// <summary>
/// Consumer-style tests of what a host that is set up wrongly gets back: the refusals that the replay protocol, the fake-device protocol and the recording decorator answer with when the host has no recording, no manual clock or no directory for recordings.
/// </summary>
/// <remarks>
/// A consumer sees these messages as the failure of its first test, so each one is asserted in full, as a literal. They say what to register, and the host is refused at its first connection, before any session is opened.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefusalConsumerTests : IAsyncDisposable
{
	private ServiceProvider? _provider;

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_provider is not null)
		{
			await _provider.DisposeAsync();
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private async Task<DeviceUnsupportedException> RefusalOfAsync(TimeProvider clock, Func<INetTillerBuilder, INetTillerBuilder> protocol)
	{
		(ServiceCollection services, INetTillerBuilder builder) = LabHost.Register(clock);
		_ = protocol(builder);
		_provider = LabHost.BuildProvider(services);
		return await Assert.ThrowsAsync<DeviceUnsupportedException>(() => LabHost.RunSessionAsync(_provider.GetRequiredService<INetTillerClient>(), LabHost.SessionLines(), Ct));
	}

	/// <summary>
	/// Verifies that a replay host that was given no recording for the host of the call is refused with the fixed message that says so.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Replay_OfAHostWithoutARecording_IsRefusedWithAFixedMessage()
	{
		// Act
		DeviceUnsupportedException refusal = await RefusalOfAsync(new ManualTimeProvider(), static builder => builder.UseReplayProtocol());

		// Assert
		Assert.Equal("The replay protocol has no recording for this host.", refusal.Message);
	}

	/// <summary>
	/// Verifies that a replay host whose clock is not a manual clock is refused with the fixed message that says which clock to register.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Replay_OnTheSystemClock_IsRefusedWithAFixedMessage()
	{
		// Act
		DeviceUnsupportedException refusal = await RefusalOfAsync(TimeProvider.System, static builder => builder.UseReplayProtocol());

		// Assert
		Assert.Equal("The replay protocol needs a ManualTimeProvider as the TimeProvider of the container.", refusal.Message);
	}

	/// <summary>
	/// Verifies that a fake-device host whose clock is not a manual clock is refused with the fixed message that says which clock to register.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FakeDevice_OnTheSystemClock_IsRefusedWithAFixedMessage()
	{
		// Act
		DeviceUnsupportedException refusal = await RefusalOfAsync(TimeProvider.System, static builder => builder.UseFakeDeviceProtocol());

		// Assert
		Assert.Equal("The fake device needs a ManualTimeProvider as the TimeProvider of the container.", refusal.Message);
	}

	/// <summary>
	/// Verifies that a host that records its sessions but has no session log directory is refused with the fixed message that says to set one: a recorder that cannot record fails loudly instead of leaving no recording.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Recording_WithoutASessionLogDirectory_IsRefusedWithAFixedMessage()
	{
		// Act
		DeviceUnsupportedException refusal = await RefusalOfAsync(new ManualTimeProvider(), static builder => builder.UseFakeDeviceProtocol().ConfigureDecorators(static decorators => decorators.AddRecording()));

		// Assert
		Assert.Equal("The recording has no directory to write to: set SessionLogDirectory for the credential domain.", refusal.Message);
	}
}
