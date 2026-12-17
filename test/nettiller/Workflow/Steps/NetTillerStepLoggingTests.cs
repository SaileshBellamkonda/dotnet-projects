// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Cross-layer tests of who owns the failure log: a step runs over the real Core client with a failing SSH transport, and one
/// logger provider records the messages of every category. A failed attempt must be reported exactly once at Warning or above, by
/// the step layer; the Core client logs what it throws at Debug only.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerStepLoggingTests
{
	private const string STEPS_CATEGORY = "GoldBull.NetTiller.Workflow.Steps";

	private const string CORE_CATEGORY = "GoldBull.NetTiller.Core.NetTillerClient";

	// The SSH transport of the device: the real client and the real session factory run over it, and it fails the way the test scripts.
	private sealed class ScriptedTransports(Func<DeviceTransportRequest, CancellationToken, Task<IDeviceTransport>> connect) : IDeviceTransportFactory
	{
		public string Name => TestProtocols.SSH;

		public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
			=> await connect(request, cancellationToken).ConfigureAwait(false);
	}

	private static ServiceProvider Build(
		CapturingLogger capture,
		Func<DeviceTransportRequest, CancellationToken, Task<IDeviceTransport>> connect,
		ManualTimeProvider time,
		Action<NetTillerOptions>? configure = null)
	{
		ServiceCollection services = new();
		services.AddSingleton<ILoggerFactory>(_ => new CapturingLoggerFactory(capture));
		services.AddSingleton(typeof(ILogger<>), typeof(CategoryLogger<>));
		services.AddSingleton<TimeProvider>(time);
		services.AddSingleton<IDeviceTransportFactory>(new ScriptedTransports(connect));
		services.AddSingleton(TransportDescriptor.ForSshLike());

		// The device type of the commit case is a platform of a vendor package, so the host adds the default drivers.
		_ = services.AddNetTillerWithDefaultDrivers();
		services.Configure<NetTillerOptions>(o =>
		{
			o.Host = "sw01.example.net";
			o.DeviceType = "linux";
			o.Username = "netops";
			o.Password = "device-password";
			configure?.Invoke(o);
		});
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
		return services.BuildServiceProvider(validateScopes: true);
	}

	private static void AssertReportedOnceByTheStepLayer(CapturingLogger capture, string expectedCode, string operation = NetTillerOperations.COMMAND_SEND, string deviceType = "linux")
	{
		CapturedLog reported = Assert.Single(capture.Entries, static entry => entry.Level >= LogLevel.Warning);
		Assert.Equal(STEPS_CATEGORY, reported.Category);
		Assert.Equal(LogLevel.Warning, reported.Level);
		Assert.Null(reported.Exception);
		Assert.Contains($"Code={expectedCode}", reported.Message, StringComparison.Ordinal);
		Assert.Contains(operation, reported.Message, StringComparison.Ordinal);
		Assert.Contains($"DeviceType={deviceType}", reported.Message, StringComparison.Ordinal);
		Assert.Contains("Device=sw01.example.net:22", reported.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("device-password", capture.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure while connecting is one Warning line from the step layer, and that Core logged it at Debug only.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WhenConnectingFails_IsReportedOnce()
	{
		// Arrange
		CapturingLogger capture = new();
		await using ServiceProvider provider = Build(capture, static (_, _) => throw new DeviceConnectionException("connection refused"), new ManualTimeProvider());
		INetTillerCommandSteps steps = provider.GetRequiredService<INetTillerCommandSteps>();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => steps.SendCommandV2Async(new DeviceCommandRequestV2("uname -r"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConnectFailed]", failure.Message, StringComparison.Ordinal);
		AssertReportedOnceByTheStepLayer(capture, DeviceErrorCodes.CONNECT_FAILED);
		CapturedLog[] core = [.. capture.Entries.Where(static entry => entry.Category == CORE_CATEGORY)];
		Assert.Contains(core, static entry => entry.Message.Contains("failed", StringComparison.Ordinal));
		Assert.All(core, static entry => Assert.Equal(LogLevel.Debug, entry.Level));
	}

	/// <summary>
	/// Verifies that a failure while resolving the connection, which Core never logged, is one Warning line from the step layer too.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WhenTheCredentialsAreMissing_IsReportedOnce()
	{
		// Arrange
		CapturingLogger capture = new();
		await using ServiceProvider provider = Build(
			capture,
			static (_, _) => throw new InvalidOperationException("must not connect"),
			new ManualTimeProvider(),
			static o =>
			{
				o.Username = null;
				o.Password = null;
			});
		INetTillerCommandSteps steps = provider.GetRequiredService<INetTillerCommandSteps>();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => steps.SendCommandV2Async(new DeviceCommandRequestV2("uname -r"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:AuthFailed]", failure.Message, StringComparison.Ordinal);
		AssertReportedOnceByTheStepLayer(capture, DeviceErrorCodes.AUTH_FAILED);
	}

	/// <summary>
	/// Verifies that a step timeout, which the Core client does not log at all, is one Warning line from the step layer.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WhenTheStepTimesOut_IsReportedOnce()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource connecting = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CapturingLogger capture = new();
		await using ServiceProvider provider = Build(
			capture,
			async (_, token) =>
			{
				connecting.TrySetResult();
				await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
				throw new InvalidOperationException("unreachable");
			},
			time);
		INetTillerCommandSteps steps = provider.GetRequiredService<INetTillerCommandSteps>();

		// Act
		Task<DeviceCommandResultV2> running = steps.SendCommandV2Async(new DeviceCommandRequestV2("uname -r"), TestContext.Current.CancellationToken);
		await connecting.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:TimeoutAfterChange]", failure.Message, StringComparison.Ordinal);
		AssertReportedOnceByTheStepLayer(capture, DeviceErrorCodes.TIMEOUT_AFTER_CHANGE);
	}

	/// <summary>
	/// Verifies that a failure of a configuration step names the device (host and port) in its one Warning line, like the command and
	/// file steps do, instead of reporting an unspecified device.
	/// </summary>
	/// <param name="step">Which configuration step to run.</param>
	/// <param name="operation">The operation name the log line carries.</param>
	[Theory]
	[InlineData("send", NetTillerOperations.CONFIG_SEND)]
	[InlineData("get", NetTillerOperations.CONFIG_GET)]
	[InlineData("save", NetTillerOperations.CONFIG_SAVE)]
	[InlineData("commit", NetTillerOperations.CONFIG_COMMIT)]
	public async Task ConfigSteps_WhenConnectingFails_NameTheDeviceInTheFailureLog(string step, string operation)
	{
		// Arrange
		// A save needs a device type that has a save command, and a read needs one that has a configuration retrieval: on linux (like fortinet and generic) both are refused before connecting, so they
		// never reach the failing transport. A commit needs a commit model (a platform without one refuses a commit before connecting) whose candidate is shared (a session-scoped one refuses a commit-only call).
		string deviceType = step switch
		{
			"get" or "save" => "cisco_ios",
			"commit" => "juniper_junos",
			_ => "linux",
		};
		CapturingLogger capture = new();
		await using ServiceProvider provider = Build(capture, static (_, _) => throw new DeviceConnectionException("connection refused"), new ManualTimeProvider(), o => o.DeviceType = deviceType);
		INetTillerConfigSteps steps = provider.GetRequiredService<INetTillerConfigSteps>();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => step switch
		{
			"send" => steps.SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { Options = DeviceConfigOptions.NoDefaultErrorPattern }, TestContext.Current.CancellationToken),
			"get" => steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken),
			"save" => steps.SaveConfigV2Async(new DeviceConfigSaveRequestV2(), TestContext.Current.CancellationToken),
			_ => steps.CommitConfigV2Async(new DeviceConfigCommitRequestV2(), TestContext.Current.CancellationToken),
		}).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConnectFailed]", failure.Message, StringComparison.Ordinal);
		AssertReportedOnceByTheStepLayer(capture, DeviceErrorCodes.CONNECT_FAILED, operation, deviceType);
		Assert.DoesNotContain("Device=unspecified", capture.AllText, StringComparison.Ordinal);
	}
}
