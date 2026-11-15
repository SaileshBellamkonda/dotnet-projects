// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The circuit breaker at work in a client that the container builds over a scripted device and a fake clock: failures to connect open the circuit and the next call is refused before any connection is made, the connect retry makes every attempt count, a rejected login
/// never opens the circuit, a probe closes it or opens it again, and the devices are judged apart.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CircuitBreakerClientTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Resilience.Tests";

	private const string REFUSAL = "The connection was refused by a connection guard (reason code: circuit-breaker.open). No connection was opened to the device.";

	private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(100);

	private readonly ManualTimeProvider _time = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string NewHost() => $"breaker-{Guid.NewGuid():N}.example.test";

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "breaker-test-password";
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	private static void ThreeAttempts(ConnectRetryOptions options)
	{
		options.MaxAttempts = 3;
		options.InitialDelay = TimeSpan.FromMilliseconds(100);
		options.MaxDelay = TimeSpan.FromSeconds(1);
		options.JitterPercent = 0;
	}

	private (INetTillerClient Client, ScriptedTransportFactory Ssh) Build(int threshold, bool withRetry = false)
	{
		ScriptedTransportFactory ssh = new("ssh", _time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
		if (withRetry)
		{
			_ = builder.UseConnectRetryPolicy(ThreeAttempts);
		}

		_ = builder.ConfigureGovernance(governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(options => options.FailureThreshold = threshold));
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return (provider.GetRequiredService<INetTillerClient>(), ssh);
	}

	// One command to a device; the clock is advanced while the call waits for the delay of a repeat, and the exception the call ends with is returned.
	private async Task<Exception?> CallAsync(INetTillerClient client, string host)
	{
		Task<CommandResult> call = client.SendCommandAsync(new DeviceTarget(host), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		return await Record.ExceptionAsync(async () => await call);
	}

	/// <summary>
	/// Verifies that the failures of a device to connect open its circuit and the next call is refused with a busy device and fixed text that holds the reason code and neither the host nor a credential, and that no connection is asked for by the call that was refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterTheThresholdOfConnectFailures_IsRefusedWithFixedTextAndConnectsNothing()
	{
		// Arrange
		(INetTillerClient client, ScriptedTransportFactory ssh) = Build(threshold: 2);
		string host = NewHost();
		ssh.FailNext(new DeviceConnectionException("refused"), times: 2);

		// Act
		Exception? first = await CallAsync(client, host);
		Exception? second = await CallAsync(client, host);
		Exception? refused = await CallAsync(client, host);

		// Assert
		Assert.IsType<DeviceConnectionException>(first);
		Assert.IsType<DeviceConnectionException>(second);
		DeviceBusyException busy = Assert.IsType<DeviceBusyException>(refused);
		Assert.Equal(REFUSAL, busy.Message);
		Assert.DoesNotContain(host, busy.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.DeviceBusy, busy.FailureKind);
		Assert.Equal(2, ssh.Requests);
	}

	/// <summary>
	/// Verifies that with the connect retry the breaker sees each attempt: with a threshold of three and three attempts, one call that fails opens the circuit, and the next call is refused without a connection.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithThreeAttempts_PutsEveryAttemptOnTheCircuit()
	{
		// Arrange
		(INetTillerClient client, ScriptedTransportFactory ssh) = Build(threshold: 3, withRetry: true);
		string host = NewHost();
		ssh.FailNext(new DeviceConnectionException("refused"), times: 3);

		// Act
		Exception? first = await CallAsync(client, host);
		int afterTheFirst = ssh.Requests;
		Exception? second = await CallAsync(client, host);

		// Assert
		Assert.IsType<DeviceConnectionException>(first);
		Assert.Equal(3, afterTheFirst);
		Assert.Equal(REFUSAL, Assert.IsType<DeviceBusyException>(second).Message);
		Assert.Equal(3, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a circuit that opens in the middle of a call stops the repeats of that call, and that the refusal is not repeated by the connect retry: with a threshold of four and three attempts, the second call makes one attempt, which fails and opens the circuit, and its
	/// second attempt is refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCircuitOpensBetweenTwoAttempts_RefusesTheNextAttemptAndDoesNotRepeatTheRefusal()
	{
		// Arrange
		(INetTillerClient client, ScriptedTransportFactory ssh) = Build(threshold: 4, withRetry: true);
		string host = NewHost();
		ssh.FailNext(new DeviceConnectionException("refused"), times: 10);
		_ = await CallAsync(client, host);

		// Act
		Exception? second = await CallAsync(client, host);

		// Assert
		Assert.Equal(REFUSAL, Assert.IsType<DeviceBusyException>(second).Message);
		Assert.Equal(4, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a connect that timed out counts like one that failed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterConnectTimeouts_IsRefused()
	{
		// Arrange
		(INetTillerClient client, ScriptedTransportFactory ssh) = Build(threshold: 2);
		string host = NewHost();
		ssh.FailNext(new DeviceConnectTimeoutException("timed out"), times: 2);

		// Act
		_ = await CallAsync(client, host);
		_ = await CallAsync(client, host);
		Exception? refused = await CallAsync(client, host);

		// Assert
		Assert.IsType<DeviceBusyException>(refused);
		Assert.Equal(2, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a login that the device rejected never opens the circuit, however often it happens: five rejected logins with a threshold of two all reach the device, each ends with the rejection and not with a refusal of the breaker, and the next call connects.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterRejectedLogins_NeverOpensTheCircuit()
	{
		// Arrange
		(INetTillerClient client, ScriptedTransportFactory ssh) = Build(threshold: 2);
		string host = NewHost();
		ssh.FailNext(new DeviceAuthenticationException("denied") { IsDeviceRefusal = true }, times: 5);

		// Act
		List<Exception?> failures = [];
		for (int call = 0; call < 5; call++)
		{
			failures.Add(await CallAsync(client, host));
		}

		Exception? sixth = await CallAsync(client, host);

		// Assert
		Assert.All(failures, static failure => Assert.Equal(NetTillerFailureKind.AuthenticationFailed, Assert.IsType<DeviceAuthenticationException>(failure).FailureKind));
		Assert.Null(sixth);
		Assert.Equal(6, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a probe that connects closes the circuit and clears the count: after the cooldown the next call connects, and so does the one after it, and a single failure then leaves the circuit closed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterTheCooldown_ProbesAndAConnectionClosesTheCircuit()
	{
		// Arrange
		(INetTillerClient client, ScriptedTransportFactory ssh) = Build(threshold: 2);
		string host = NewHost();
		ssh.FailNext(new DeviceConnectionException("refused"), times: 2);
		_ = await CallAsync(client, host);
		_ = await CallAsync(client, host);
		Exception? refused = await CallAsync(client, host);
		_time.Advance(TimeSpan.FromSeconds(20));
		Exception? stillRefused = await CallAsync(client, host);
		_time.Advance(TimeSpan.FromSeconds(15));

		// Act
		Exception? probe = await CallAsync(client, host);
		Exception? next = await CallAsync(client, host);
		ssh.FailNext(new DeviceConnectionException("refused"));
		Exception? single = await CallAsync(client, host);
		Exception? afterTheSingleFailure = await CallAsync(client, host);

		// Assert
		Assert.IsType<DeviceBusyException>(refused);
		Assert.IsType<DeviceBusyException>(stillRefused);
		Assert.Null(probe);
		Assert.Null(next);
		Assert.IsType<DeviceConnectionException>(single);
		Assert.Null(afterTheSingleFailure);
		Assert.Equal(6, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a probe that reaches the device and is refused at the login closes the circuit: the device answered, so it is not down; the call that was the probe ends with the rejection, and the next call connects.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterAProbeThatWasRefusedAtTheLogin_ClosesTheCircuit()
	{
		// Arrange
		(INetTillerClient client, ScriptedTransportFactory ssh) = Build(threshold: 2);
		string host = NewHost();
		ssh.FailNext(new DeviceConnectionException("refused"), times: 2);
		_ = await CallAsync(client, host);
		_ = await CallAsync(client, host);
		_time.Advance(TimeSpan.FromSeconds(35));
		ssh.FailNext(new DeviceAuthenticationException("denied") { IsDeviceRefusal = true });

		// Act
		Exception? probe = await CallAsync(client, host);
		Exception? next = await CallAsync(client, host);

		// Assert
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, Assert.IsType<DeviceAuthenticationException>(probe).FailureKind);
		Assert.Null(next);
		Assert.Equal(4, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a probe that fails to connect opens the circuit again for a whole cooldown: the call after it is refused with no connection, and so is the call twenty seconds later, and the next probe is let through after the cooldown has passed from the failure.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterAProbeThatFailed_RefusesForAnotherCooldown()
	{
		// Arrange
		(INetTillerClient client, ScriptedTransportFactory ssh) = Build(threshold: 2);
		string host = NewHost();
		ssh.FailNext(new DeviceConnectionException("refused"), times: 2);
		_ = await CallAsync(client, host);
		_ = await CallAsync(client, host);
		_time.Advance(TimeSpan.FromSeconds(35));
		ssh.FailNext(new DeviceConnectionException("refused"));

		// Act
		Exception? probe = await CallAsync(client, host);
		int afterTheProbe = ssh.Requests;
		Exception? refused = await CallAsync(client, host);
		_time.Advance(TimeSpan.FromSeconds(20));
		Exception? stillRefused = await CallAsync(client, host);
		_time.Advance(TimeSpan.FromSeconds(15));
		Exception? secondProbe = await CallAsync(client, host);

		// Assert
		Assert.IsType<DeviceConnectionException>(probe);
		Assert.Equal(3, afterTheProbe);
		Assert.IsType<DeviceBusyException>(refused);
		Assert.IsType<DeviceBusyException>(stillRefused);
		Assert.Null(secondProbe);
		Assert.Equal(4, ssh.Requests);
	}

	/// <summary>
	/// Verifies that the devices are judged apart: when one device is refused, a call to another device connects.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ForAnotherDevice_IsNotRefused()
	{
		// Arrange
		(INetTillerClient client, ScriptedTransportFactory ssh) = Build(threshold: 2);
		string host = NewHost();
		ssh.FailNext(new DeviceConnectionException("refused"), times: 2);
		_ = await CallAsync(client, host);
		_ = await CallAsync(client, host);

		// Act
		Exception? refused = await CallAsync(client, host);
		Exception? other = await CallAsync(client, NewHost());

		// Assert
		Assert.IsType<DeviceBusyException>(refused);
		Assert.Null(other);
		Assert.Equal(3, ssh.Requests);
	}
}
