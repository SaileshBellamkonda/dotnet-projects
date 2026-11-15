// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// Tests of the lockout guard at work in a client that the container builds over scripted devices: after the refusals of the device the client refuses the call before anything is opened, with the exception and the failure kind that the step layers
/// read and fixed text, a reset, other credentials and the end of the cooldown let the next call through, and the failures that are not a refusal by the device never count.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LockoutGuardClientTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Resilience.Tests";

	private const string PASSWORD = "lockout-test-password";

	private const string DEVICE_KEY = "core-sw-01";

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

	private static string NewHost() => $"lockout-{Guid.NewGuid():N}.example.test";

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = PASSWORD;
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	private static DeviceAuthenticationException Refusal() => new("The device refused the credentials.") { IsDeviceRefusal = true };

	private ScriptedTransportFactory Scripted() => new("ssh", _time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };

	private ServiceProvider Build(ScriptedTransportFactory ssh, Action<LockoutGuardOptions>? options = null, Func<INetTillerBuilder, INetTillerBuilder>? configure = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
		_ = configure?.Invoke(builder);
		_ = builder.ConfigureGovernance(governance => governance.AddLockoutGuard().UpdateLockoutGuard(guard =>
		{
			guard.MaxRefusals = 3;
			guard.Cooldown = TimeSpan.FromMinutes(15);
			options?.Invoke(guard);
		}));
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static Task<CommandResult> CallAsync(ServiceProvider provider, DeviceTarget target) => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(target, "uname -r", cancellationToken: Ct);

	private static async Task RefuseTimesAsync(ServiceProvider provider, ScriptedTransportFactory ssh, DeviceTarget target, int times)
	{
		ssh.FailNext(Refusal(), times);
		for (int call = 0; call < times; call++)
		{
			_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => CallAsync(provider, target));
		}
	}

	/// <summary>
	/// Verifies the whole path through a client: three refusals by the device are three calls that reach the device, the fourth call is refused before anything is opened, with a <see cref="DeviceAuthenticationException"/> of the failure kind of the guard,
	/// which is not marked as a refusal by the device, with text that holds the reason code and neither the host, the device key nor the password, and the device saw no fourth connection.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterTheRefusalsOfTheDevice_RefusesBeforeAnythingIsOpened()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh);
		string host = NewHost();
		DeviceTarget target = new(host, DeviceKey: DEVICE_KEY);
		await RefuseTimesAsync(provider, ssh, target, 3);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => CallAsync(provider, target));

		// Assert
		Assert.Equal(typeof(DeviceAuthenticationException), failure.GetType());
		Assert.Equal(NetTillerFailureKind.LockoutGuard, failure.FailureKind);
		Assert.False(failure.IsDeviceRefusal);
		Assert.False(failure.IsRetriable);
		Assert.Equal("The connection was refused by a connection guard to protect the account from a lockout (reason code: lockout.active). The device was not contacted.", failure.Message);
		Assert.DoesNotContain(host, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(DEVICE_KEY, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Equal(3, ssh.Requests);
	}

	/// <summary>
	/// Verifies that two refusals are not enough: with a limit of three the third call after two refusals still reaches the device and connects.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_BelowTheLimit_StillReachesTheDevice()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh);
		DeviceTarget target = new(NewHost(), DeviceKey: DEVICE_KEY);
		await RefuseTimesAsync(provider, ssh, target, 2);

		// Act
		CommandResult result = await CallAsync(provider, target);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(3, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a failure that is not a refusal by the device is never counted: a connect that failed, a connect that timed out and an authentication failure that is not marked as a refusal (the way a secret that could not be resolved reads) each reach
	/// the device again however often they happen, and the call after them is not refused by the guard.
	/// </summary>
	/// <param name="failureType">The kind of failure.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("connect")]
	[InlineData("timeout")]
	[InlineData("local-auth")]
	public async Task SendCommandAsync_AfterFailuresThatAreNotRefusalsByTheDevice_NeverRefuses(string failureType)
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh);
		DeviceTarget target = new(NewHost(), DeviceKey: DEVICE_KEY);
		NetTillerException failure = failureType switch
		{
			"connect" => new DeviceConnectionException("refused"),
			"timeout" => new DeviceConnectTimeoutException("timed out"),
			_ => new DeviceAuthenticationException("The secret could not be resolved."),
		};
		ssh.FailNext(failure, times: 5);

		// Act
		for (int call = 0; call < 5; call++)
		{
			_ = await Assert.ThrowsAsync(failure.GetType(), () => CallAsync(provider, target));
		}

		CommandResult result = await CallAsync(provider, target);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(6, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a refusal by the device that the transport wraps in another exception is still a refusal and is counted, because the engine looks through the exceptions that an exception wraps.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterRefusalsThatAreWrapped_RefusesToo()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh);
		DeviceTarget target = new(NewHost(), DeviceKey: DEVICE_KEY);
		ssh.FailNext(new DeviceConnectionException("The login failed.", Refusal()), times: 3);
		for (int call = 0; call < 3; call++)
		{
			_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => CallAsync(provider, target));
		}

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => CallAsync(provider, target));

		// Assert
		Assert.Equal(NetTillerFailureKind.LockoutGuard, failure.FailureKind);
		Assert.Equal(3, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a connection clears the count: two refusals, a call that connects and two more refusals never lock the device, and the next call still reaches it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterAConnection_CountsTheRefusalsFromZero()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh);
		DeviceTarget target = new(NewHost(), DeviceKey: DEVICE_KEY);
		await RefuseTimesAsync(provider, ssh, target, 2);
		_ = await CallAsync(provider, target);
		await RefuseTimesAsync(provider, ssh, target, 2);

		// Act
		CommandResult result = await CallAsync(provider, target);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(6, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a reset of the device through the control surface that the container serves lets the next call through after the guard locked it, that the call then connects, and that the guard counts from zero again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reset_AfterALockout_LetsTheNextCallReachTheDevice()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh);
		DeviceTarget target = new(NewHost(), DeviceKey: DEVICE_KEY);
		await RefuseTimesAsync(provider, ssh, target, 3);
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => CallAsync(provider, target));
		Assert.Equal(3, ssh.Requests);

		// Act
		bool reset = provider.GetRequiredService<ILockoutGuard>().Reset(DEVICE_KEY);
		CommandResult result = await CallAsync(provider, target);

		// Assert
		Assert.True(reset);
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(4, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a reset of another device does not let the locked device through, and that the reset says it held nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reset_OfAnotherDevice_DoesNotLetTheLockedDeviceThrough()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh);
		DeviceTarget target = new(NewHost(), DeviceKey: DEVICE_KEY);
		await RefuseTimesAsync(provider, ssh, target, 3);

		// Act
		bool reset = provider.GetRequiredService<ILockoutGuard>().Reset("another-device");
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => CallAsync(provider, target));

		// Assert
		Assert.False(reset);
		Assert.Equal(NetTillerFailureKind.LockoutGuard, failure.FailureKind);
		Assert.Equal(3, ssh.Requests);
	}

	/// <summary>
	/// Verifies that credentials with another hash are let through after the guard locked the device for the first ones, that they reach the device, and that the first ones stay locked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAnotherPassword_ReachesTheDevice_AndTheOldPasswordStaysLocked()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh);
		string host = NewHost();
		DeviceTarget target = new(host, DeviceKey: DEVICE_KEY);
		DeviceTarget rotated = new(host, DeviceKey: DEVICE_KEY, Credentials: new DeviceCredentials("netops", "rotated-password"));
		await RefuseTimesAsync(provider, ssh, target, 3);

		// Act
		CommandResult result = await CallAsync(provider, rotated);
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => CallAsync(provider, target));

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(4, ssh.Requests);
		Assert.Equal(NetTillerFailureKind.LockoutGuard, failure.FailureKind);
	}

	/// <summary>
	/// Verifies the cooldown at the clock of the container with literal boundaries: the call is refused one tick before fifteen minutes have passed, and reaches the device when they have.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterTheCooldown_ReachesTheDeviceAgain()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh);
		DeviceTarget target = new(NewHost(), DeviceKey: DEVICE_KEY);
		await RefuseTimesAsync(provider, ssh, target, 3);

		// Act and Assert
		_time.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromTicks(1));
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => CallAsync(provider, target));
		Assert.Equal(3, ssh.Requests);

		_time.Advance(TimeSpan.FromTicks(1));
		CommandResult result = await CallAsync(provider, target);
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(4, ssh.Requests);
	}

	/// <summary>
	/// Verifies that the connect retry never repeats a refusal by the device, so a lockout counts calls and not repeats: with three attempts allowed, three refusals are three connections, and the guard then refuses the next call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithTheConnectRetry_CountsEachRefusedCallOnce()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh, configure: static builder => builder.UseConnectRetryPolicy(static options =>
		{
			options.MaxAttempts = 3;
			options.InitialDelay = TimeSpan.FromMilliseconds(100);
			options.JitterPercent = 0;
		}));
		DeviceTarget target = new(NewHost(), DeviceKey: DEVICE_KEY);
		await RefuseTimesAsync(provider, ssh, target, 3);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => CallAsync(provider, target));

		// Assert
		Assert.Equal(NetTillerFailureKind.LockoutGuard, failure.FailureKind);
		Assert.Equal(3, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a probe of a locked-out device reports the failure as data and does not open a connection.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TestConnectionAsync_OfALockedOutDevice_ReportsAFailure_WithoutOpeningAConnection()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh);
		DeviceTarget target = new(NewHost(), DeviceKey: DEVICE_KEY);
		await RefuseTimesAsync(provider, ssh, target, 3);

		// Act
		DeviceProbeResult result = await provider.GetRequiredService<INetTillerClient>().TestConnectionAsync(target, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal("DeviceAuthenticationException", result.ErrorKind);
		Assert.Equal(3, ssh.Requests);
	}
}
