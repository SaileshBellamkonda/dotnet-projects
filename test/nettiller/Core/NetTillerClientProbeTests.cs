// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="NetTillerClient.TestConnectionAsync"/>: what a successful probe reports, which failures become data and which are thrown, and that no text of a device reaches the report or the log.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientProbeTests
{
	private const string HOSTILE = "HOSTILE-DEVICE-TEXT-5e0a";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	/// <summary>
	/// Verifies a successful probe: the endpoint, the device type, the prompt of the device and the duration on the fake clock; a transport that tells nothing leaves the server members empty.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenTheDeviceAnswers_ReportsTheConnection()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.ConfigureLinux = shell =>
		{
			rig.Time.Advance(TimeSpan.FromMilliseconds(250));
			shell.Outputs["uname -r"] = ["6.8.0-generic"];
		};

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(new DeviceTarget(ClientRig.HOST, Port: 2200), Ct);

		// Assert
		Assert.True(result.Connected);
		Assert.Equal(ClientRig.HOST, result.Host);
		Assert.Equal(2200, result.Port);
		Assert.Equal("linux", result.DeviceType);
		Assert.EndsWith("$", result.Prompt, StringComparison.Ordinal);
		Assert.InRange(result.Duration, TimeSpan.FromMilliseconds(250), rig.Time.Elapsed);
		Assert.Null(result.ServerVersion);
		Assert.Null(result.HostKeyName);
		Assert.Null(result.HostKeyFingerprintSha256);
		Assert.Null(result.Error);
		Assert.Null(result.ErrorKind);
	}

	/// <summary>
	/// Verifies that what the transport learned about the server (version, host key) reaches the report.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_ReportsWhatTheTransportLearned()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.Details = new DeviceConnectionDetails { ServerVersion = "SSH-2.0-OpenSSH_9.6", HostKeyName = "ssh-ed25519", HostKeyFingerprintSha256 = "abc123" };

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.True(result.Connected);
		Assert.Equal("SSH-2.0-OpenSSH_9.6", result.ServerVersion);
		Assert.Equal("ssh-ed25519", result.HostKeyName);
		Assert.Equal("abc123", result.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies that a probe leaves the device as it found it: it does not enter enable mode even when a secret is configured, and it closes the session and releases the lease.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_DoesNotEnterEnableMode_AndReleasesEverything()
	{
		// Arrange
		using ClientRig rig = new(static o => o.PrivilegedModeSecret = TestSessions.SECRET);

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.True(result.Connected);
		Assert.DoesNotContain(rig.Transports.Transports.Single().Writes, static write => write.Contains("sudo", StringComparison.Ordinal));
		Assert.True(rig.Transports.Transports.Single().Disposed);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that the failures of connecting are data: not connected, the type name of the exception as the kind, and a message that is fixed text; and that the lease is released.
	/// </summary>
	/// <param name="scenario">The failure.</param>
	/// <param name="expectedError">The fixed text for a failure that is not one of the exceptions of NetTiller; <see langword="null"/> when the message of the exception itself is reported.</param>
	[Theory]
	[InlineData("connection", null)]
	[InlineData("authentication", null)]
	[InlineData("connect-timeout", null)]
	[InlineData("prompt", null)]
	[InlineData("io", "The connection failed (IOException).")]
	[InlineData("socket", "The connection failed (SocketException(ConnectionRefused)).")]
	public async Task TestConnectionAsync_WhenConnectingFails_ReportsTheFailureAsData(string scenario, string? expectedError)
	{
		// Arrange
		using ClientRig rig = new();
		Exception failure = scenario switch
		{
			"connection" => new DeviceConnectionException("The device refused the connection."),
			"authentication" => new DeviceAuthenticationException("Authentication failed."),
			"connect-timeout" => new DeviceConnectTimeoutException("The connection timed out."),
			"prompt" => new DevicePromptNotFoundException("No prompt was found."),
			"io" => new IOException(HOSTILE),
			_ => new SocketException((int)SocketError.ConnectionRefused),
		};
		rig.Transports.FailNext(failure);

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(ClientRig.HOST, result.Host);
		Assert.Equal(22, result.Port);
		Assert.Equal("linux", result.DeviceType);
		Assert.Equal(failure.GetType().Name, result.ErrorKind);
		Assert.DoesNotContain(HOSTILE, result.Error, StringComparison.Ordinal);
		Assert.Null(result.Prompt);
		Assert.Equal(expectedError ?? failure.Message, result.Error);

		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a rejected host key reports the key the device presented, so a caller can pin it.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenTheHostKeyIsRejected_ReportsThePresentedKey()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.FailNext(new DeviceHostKeyException("The host key is not trusted.") { HostKeyName = "ssh-ed25519", PresentedFingerprintSha256 = "fp-presented" });

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(nameof(DeviceHostKeyException), result.ErrorKind);
		Assert.Equal("ssh-ed25519", result.HostKeyName);
		Assert.Equal("fp-presented", result.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies that a device that logs in but then shows no prompt is reported as data too: the probe asks for the prompt it shows now (it sends Enter) and a silent device is a failed probe.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenTheDeviceShowsNoPrompt_ReportsItAsData()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedTransportFactory transports = new(TestProtocols.SSH, time);
		using ClientRig rig = new(sessions: new SilencingSessionFactory(new DeviceSessionFactory([transports]), transports), time: time);

		// Act
		Task<DeviceProbeResult> probe = rig.Client.TestConnectionAsync(Target, Ct);
		await time.AdvanceUntilCompletedAsync(probe, TimeSpan.FromSeconds(1));
		DeviceProbeResult result = await probe;

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(nameof(DevicePromptNotFoundException), result.ErrorKind);
		Assert.Null(result.Prompt);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.True(transports.Transports.Single().Disposed);
	}

	/// <summary>
	/// Verifies that a probe that fails because the device is busy reports it as data too.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenTheLeaseIsRefused_ReportsBusyAsData()
	{
		// Arrange
		using ClientRig rig = new(leases: new BusyCoordinator());

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(nameof(DeviceBusyException), result.ErrorKind);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that the failure of a probe travels through the filters as the exception it is, so that governance and telemetry see it, while the caller still gets data.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_ShowsTheFailureToTheFilters_AndStillReturnsData()
	{
		// Arrange
		FailureSeeingFilter filter = new();
		using ClientRig rig = new(filters: [filter]);
		DeviceConnectionException failure = new("The device refused the connection.");
		rig.Transports.FailNext(failure);

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Same(failure, filter.Seen);
	}

	/// <summary>
	/// Verifies that a refusal by a filter is thrown and not turned into data, because it is a decision and not a property of the device.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenAFilterRefuses_Throws()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter refusing = new("gov", events) { Refuse = new InvalidOperationException("refused by policy") };
		using ClientRig rig = new(filters: [refusing], eventLog: events);

		// Act
		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.TestConnectionAsync(Target, Ct));

		// Assert
		Assert.Same(refusing.Refuse, thrown);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that problems of the configuration are thrown, not reported as a failed probe: they are not facts about the device.
	/// </summary>
	/// <param name="scenario">The problem.</param>
	[Theory]
	[InlineData("no-host")]
	[InlineData("unsupported-device-type")]
	[InlineData("no-user-name")]
	public async Task TestConnectionAsync_WhenTheConfigurationIsWrong_Throws(string scenario)
	{
		// Arrange
		using ClientRig rig = new(o =>
		{
			o.Host = null;
			o.Username = scenario == "no-user-name" ? null : "netops";
		});
		DeviceTarget target = scenario switch
		{
			"no-host" => new DeviceTarget(" "),
			"unsupported-device-type" => new DeviceTarget(ClientRig.HOST, DeviceType: "no_such_os"),
			_ => Target,
		};

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.TestConnectionAsync(target, Ct));
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that a cancelled probe is thrown and not reported as a failure of the device.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenCancelledWhileConnecting_Throws()
	{
		// Arrange
		using ClientRig rig = new();
		using CancellationTokenSource cancel = new();
		rig.Transports.FailNext(new OperationCanceledException(cancel.Token));

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.TestConnectionAsync(Target, cancel.Token));
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a probe logs one line at Information, with the device type and the outcome as the only values, and that no text of the failure reaches the log.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_LogsOneLineWithoutDeviceText()
	{
		// Arrange
		EventLogger logger = new();
		using ClientRig rig = new(logger: logger);
		rig.Transports.FailNext(new IOException(HOSTILE));

		// Act
		_ = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		LoggedEvent probe = Assert.Single(logger.Events, static e => e.EventId == 1001);
		Assert.Equal(LogLevel.Information, probe.Level);
		Assert.Equal("linux", probe.State["DeviceType"]);
		Assert.Equal(false, probe.State["Connected"]);
		Assert.Equal(NetTillerTelemetryNames.OUTCOME_ERROR, probe.State["Outcome"]);
		Assert.DoesNotContain(HOSTILE, logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain(ClientRig.HOST, string.Join('\n', logger.Events.Where(static e => e.Level >= LogLevel.Information).Select(static e => e.Message)), StringComparison.Ordinal);
	}

	private sealed class SilencingSessionFactory(IDeviceSessionFactory inner, ScriptedTransportFactory transports) : IDeviceSessionFactory
	{
		public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			DeviceSession session = await inner.ConnectAsync(options, cancellationToken).ConfigureAwait(false);
			transports.Transports[^1].Responder = static _ => [];
			return session;
		}
	}

	private sealed class BusyCoordinator : IDeviceLeaseCoordinator
	{
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) =>
			throw new DeviceBusyException("The device is busy.");
	}

	private sealed class FailureSeeingFilter : INetTillerOperationFilter
	{
		public Exception? Seen { get; private set; }

		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			try
			{
				return await continuation(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex)
			{
				Seen = ex;
				throw;
			}
		}
	}
}
