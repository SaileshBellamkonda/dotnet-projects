// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// End-to-end tests that the one Error-level log call for an unclassified step failure
/// (<see cref="NetTillerStepLog.UnclassifiedFailure"/>) is sanitized by <see cref="StepLogExceptionSanitizer"/> before it
/// reaches the logger: an SSH-shaped exception logs with no marker text, and a plain exception logs unchanged.
/// </summary>
/// <remarks>
/// Mirrors the DI setup of <see cref="NetTillerStepLoggingTests"/> (a failing SSH transport under the real step and Core
/// client), but drives it with an exception no <see cref="DeviceErrorCodes"/> mapping recognizes, so the step layer reports it
/// as <see cref="DeviceErrorCodes.UNKNOWN"/> at <see cref="LogLevel.Error"/> with the exception object attached.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerStepUnclassifiedFailureLoggingTests
{
	private const string STEPS_CATEGORY = "GoldBull.NetTiller.Workflow.Steps";

	private const string MARKER = "DEVICE-SENT-TEXT-9e07";

	// The SSH transport of the device: the real client and the real session factory run over it, and it fails the way the test scripts.
	private sealed class ScriptedTransports(Func<DeviceTransportRequest, CancellationToken, Task<IDeviceTransport>> connect) : IDeviceTransportFactory
	{
		public string Name => TestProtocols.SSH;

		public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
			=> await connect(request, cancellationToken).ConfigureAwait(false);
	}

	private static ServiceProvider Build(CapturingLogger capture, Func<DeviceTransportRequest, CancellationToken, Task<IDeviceTransport>> connect)
	{
		ServiceCollection services = new();
		services.AddSingleton<ILoggerFactory>(_ => new CapturingLoggerFactory(capture));
		services.AddSingleton(typeof(ILogger<>), typeof(CategoryLogger<>));
		services.AddSingleton<TimeProvider>(new ManualTimeProvider());
		services.AddSingleton<IDeviceTransportFactory>(new ScriptedTransports(connect));
		services.AddSingleton(TransportDescriptor.ForSshLike());
		services.Configure<NetTillerOptions>(o =>
		{
			o.Host = "sw01.example.net";
			o.DeviceType = "linux";
			o.Username = "netops";
			o.Password = "device-password";
			o.Port = 22;
		});
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
		services.AddNetTillerWithDefaultDrivers(configure: null);
		return services.BuildServiceProvider(validateScopes: true);
	}

	private static CapturedLog AssertReportedAtError(CapturingLogger capture)
	{
		Assert.DoesNotContain(capture.Entries, static entry => entry.Category != STEPS_CATEGORY && entry.Level >= LogLevel.Warning);
		return Assert.Single(capture.Entries, entry => entry.Category == STEPS_CATEGORY && entry.Level == LogLevel.Error);
	}

	/// <summary>
	/// Verifies that an unclassified failure whose chain contains a <see cref="SocketException"/> is logged at Error with the
	/// exception attached, but its marker text does not survive into the exception object the logger receives.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WhenAnUnclassifiedFailureIsSshShaped_LogsItWithoutTheMarker()
	{
		// Arrange
		Exception thrown = new InvalidOperationException($"boom: {MARKER}", new SocketException((int)SocketError.ConnectionReset));
		CapturingLogger capture = new();
		await using ServiceProvider provider = Build(capture, (_, _) => throw thrown);
		INetTillerCommandSteps steps = provider.GetRequiredService<INetTillerCommandSteps>();

		// Act
		_ = await Assert.ThrowsAsync<StepFailureException>(() => steps.SendCommandV2Async(new DeviceCommandRequestV2("uname -r"), TestContext.Current.CancellationToken));

		// Assert
		CapturedLog reported = AssertReportedAtError(capture);
		Assert.Contains("Code=UnknownAfterChange,", reported.Message, StringComparison.Ordinal);
		Assert.NotNull(reported.Exception);
		Assert.NotSame(thrown, reported.Exception);
		Assert.DoesNotContain(MARKER, reported.Exception!.ToString(), StringComparison.Ordinal);
	}

	/// <summary>Verifies that an unclassified failure with no SSH stack or socket exception in its chain is logged unchanged.</summary>
	[Fact]
	public async Task SendCommandV2Async_WhenAnUnclassifiedFailureIsPlain_LogsItUnchanged()
	{
		// Arrange
		Exception thrown = new InvalidOperationException("a plain failure, no device text");
		CapturingLogger capture = new();
		await using ServiceProvider provider = Build(capture, (_, _) => throw thrown);
		INetTillerCommandSteps steps = provider.GetRequiredService<INetTillerCommandSteps>();

		// Act
		_ = await Assert.ThrowsAsync<StepFailureException>(() => steps.SendCommandV2Async(new DeviceCommandRequestV2("uname -r"), TestContext.Current.CancellationToken));

		// Assert
		CapturedLog reported = AssertReportedAtError(capture);
		Assert.Contains("Code=UnknownAfterChange,", reported.Message, StringComparison.Ordinal);
		Assert.Same(thrown, reported.Exception);
	}
}
