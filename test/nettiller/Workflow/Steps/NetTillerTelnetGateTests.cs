// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using GoldBull.NetTiller.Core.Transport;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// The Telnet gate seen from the steps: a request over Telnet is refused when the connection is opened, by the Telnet package, until its <c>TelnetOptions.Allow</c> is set, and no
/// socket is opened for it. The steps decide nothing about Telnet themselves.
/// </summary>
/// <remarks>
/// <para>
/// The Telnet package owns the decision to refuse (<c>TelnetClientSeamTests</c> and <c>TelnetFactoryTests</c> in <c>NetTiller.Protocol.Telnet.Tests</c> pin its message and that no socket is opened), so
/// what is proved here is the part of the steps: every step that reaches a device passes the request to the client untouched, the refusal comes back as the non-retriable
/// <c>Unsupported</c> failure, the SSH device types of the same family are not affected, and the same request is let through once the package is told to allow Telnet.
/// </para>
/// <para>
/// The stack is the real one: the real client, the real Telnet package, and a loopback listener that the request addresses, which records whether anything connected. The SSH transport is a double that
/// records the request and fails with a sentinel, so that a request that reaches it is told apart from one that is refused.
/// </para>
/// <para>
/// A credential domain has one session protocol, so the two protocols live in two domains that share the host and the credentials: the Telnet package is the protocol of the default domain, which every
/// request of these tests goes through, and the SSH double is the protocol of the domain keyed <c>ssh</c>, which only the steps that serve an SSH device type go through.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerTelnetGateTests
{
	private const string HOST = "127.0.0.1";
	private const string TELNET_REFUSAL = "Telnet is disabled";
	private const string SSH_SENTINEL = "sentinel: the ssh transport was asked";
	private const string SSH_DOMAIN = "ssh";
	private const string OWNER = "GoldBull.NetTiller.Workflow.Steps.Tests";

	/// <summary>Gets the steps that reach a device, by name.</summary>
	public static TheoryData<string> ReachingSteps => ["send", "batch", "probe", "detect", "get", "config", "save"];

	private sealed class SshRecorder : IDeviceTransportFactory
	{
		private readonly List<string?> _deviceTypes = [];

		public string Name => TestProtocols.SSH;

		public IReadOnlyList<string?> DeviceTypes => _deviceTypes;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(request);
			_deviceTypes.Add(request.DeviceType);
			throw new DeviceConnectionException(SSH_SENTINEL);
		}
	}

	private sealed class Listener : IDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

		public Listener() => _listener.Start();

		public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

		// Gives a connection that was attempted time to arrive; a refused request attempts none.
		public async Task<bool> ReceivedAConnectionAsync(CancellationToken cancellationToken)
		{
			for (int attempt = 0; attempt < 20; attempt++)
			{
				if (_listener.Pending())
				{
					using TcpClient accepted = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
					return true;
				}

				await Task.Delay(50, cancellationToken).ConfigureAwait(false);
			}

			return false;
		}

		public void Dispose()
		{
			_listener.Stop();
			_listener.Dispose();
		}
	}

	private static void ConfigureCore(NetTillerOptions o)
	{
		o.Username = "netops";
		o.Password = TestHarness.PASSWORD;
		o.ConnectionTimeout = TimeSpan.FromSeconds(5);
		o.ReadTimeout = TimeSpan.FromSeconds(2);
	}

	// The default domain speaks Telnet and the domain keyed "ssh" speaks the SSH double: one session protocol each, the same host options.
	private static ServiceProvider Build(bool allowTelnet, SshRecorder ssh, Action<IDriversBuilder>? drivers = null)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(ConfigureCore).UseTelnetProtocol(o => o.Allow = allowTelnet);
		_ = services.AddNetTiller(ConfigureCore, SSH_DOMAIN).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
		services.Configure<NetTillerStepOptions>(static options => options.AllowRequestConnectionOverride = true);
		services.Configure<NetTillerStepOptions>(SSH_DOMAIN, static options => options.AllowRequestConnectionOverride = true);
		if (drivers is not null)
		{
			builder.ConfigureDrivers(drivers);
		}

		services.AddWorkflowWorker(builder =>
		{
			_ = builder.AddNetTillerSteps();
			_ = builder.AddNetTillerSteps(SSH_DOMAIN);
		});
		return services.BuildServiceProvider();
	}

	private static Task RunAsync(ServiceProvider provider, string step, DeviceConnectionOverrideV2 connection, string? domain = null)
	{
		INetTillerCommandSteps commands = domain is null ? provider.GetRequiredService<INetTillerCommandSteps>() : provider.GetRequiredKeyedService<INetTillerCommandSteps>(domain);
		INetTillerConfigSteps configs = domain is null ? provider.GetRequiredService<INetTillerConfigSteps>() : provider.GetRequiredKeyedService<INetTillerConfigSteps>(domain);
		return step switch
		{
			"send" => commands.SendCommandV2Async(new DeviceCommandRequestV2("show version", connection), TestContext.Current.CancellationToken),
			"batch" => commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version", "show clock"], connection), TestContext.Current.CancellationToken),
			"probe" => commands.TestConnectionV2Async(new DeviceProbeRequestV2(connection), TestContext.Current.CancellationToken),
			"detect" => commands.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(connection), TestContext.Current.CancellationToken),
			"get" => configs.GetConfigV2Async(new DeviceGetConfigRequestV2(connection), TestContext.Current.CancellationToken),
			"config" => configs.SendConfigV2Async(new DeviceConfigRequestV2(["hostname lab-1"], connection), TestContext.Current.CancellationToken),
			"save" => configs.SaveConfigV2Async(new DeviceConfigSaveRequestV2(connection), TestContext.Current.CancellationToken),
			_ => throw new ArgumentOutOfRangeException(nameof(step), step, "Unknown step."),
		};
	}

	/// <summary>
	/// Verifies, for every step that reaches a device, that a request over Telnet is refused with the non-retriable <c>Unsupported</c> failure that names the Telnet package's switch, that no
	/// socket is opened for it, and that the SSH transport is never asked.
	/// </summary>
	/// <param name="step">The step.</param>
	[Theory]
	[MemberData(nameof(ReachingSteps))]
	public async Task Steps_WithATelnetDeviceType_AreRefusedByTheTelnetPackage_BeforeASocketIsOpened(string step)
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: false, ssh);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(provider, step, new DeviceConnectionOverrideV2(HOST, device.Port, "cisco_ios"))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}] {TELNET_REFUSAL}", failure.Message, StringComparison.Ordinal);
		Assert.Contains("TelnetOptions.Allow", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.False(await device.ReceivedAConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(ssh.DeviceTypes);
	}

	/// <summary>
	/// Verifies that a commit, and the transfer of a file, are refused over Telnet as well: the commit by the same seam, the file transfer by its own pre-flight (a file is never moved over
	/// Telnet), and in both cases as the non-retriable <c>Unsupported</c> failure with no socket opened.
	/// </summary>
	[Fact]
	public async Task CommitAndFileSteps_WithATelnetDeviceType_AreUnsupportedBeforeASocketIsOpened()
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: false, ssh);
		INetTillerConfigSteps configs = provider.GetRequiredService<INetTillerConfigSteps>();
		INetTillerFileSteps files = provider.GetRequiredService<INetTillerFileSteps>();
		DeviceConnectionOverrideV2 junos = new(HOST, device.Port, "juniper_junos");
		DeviceConnectionOverrideV2 ios = new(HOST, device.Port, "cisco_ios");

		// Act
		StepFailureException commit = await Assert.ThrowsAsync<StepFailureException>(() => configs.CommitConfigV2Async(new DeviceConfigCommitRequestV2(junos), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException upload = await Assert.ThrowsAsync<StepFailureException>(() => files.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/a.txt", ios) { InlineContentBase64 = Convert.ToBase64String("a"u8.ToArray()) }, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException download = await Assert.ThrowsAsync<StepFailureException>(() => files.DownloadFileV2Async(new DeviceFileDownloadRequestV2("flash:/a.txt", "a.txt", ios), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}] {TELNET_REFUSAL}", commit.Message, StringComparison.Ordinal);
		foreach (StepFailureException failure in (StepFailureException[])[commit, upload, download])
		{
			Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}] ", failure.Message, StringComparison.Ordinal);
			Assert.True(NetTillerFailure.IsNonRetriable(failure));
		}

		Assert.False(await device.ReceivedAConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(ssh.DeviceTypes);
	}

	/// <summary>
	/// Verifies the order of the refusals for a commit-model platform reached over Telnet: the commit guard of the step (a push that would be lost without <c>CommitAfter</c>) answers first, as
	/// the non-retriable <c>ConfigRejected</c> failure, and a push with <c>CommitAfter</c> is then refused by the Telnet package as <c>Unsupported</c>. Both refuse before a socket is opened, so the order costs
	/// the caller one corrected request and nothing on the device.
	/// </summary>
	/// <param name="deviceType">A commit-model device type whose platform accepts the in-band login dialog, the login style of Telnet.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	public async Task SendConfigV2Async_WithACommitModelTelnetType_IsGuardedBeforeTheTelnetGate(string deviceType)
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: false, ssh);
		INetTillerConfigSteps configs = provider.GetRequiredService<INetTillerConfigSteps>();
		DeviceConnectionOverrideV2 connection = new(HOST, device.Port, deviceType);

		// Act
		StepFailureException guarded = await Assert.ThrowsAsync<StepFailureException>(() => configs.SendConfigV2Async(new DeviceConfigRequestV2(["hostname lab-1"], connection), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException refused = await Assert.ThrowsAsync<StepFailureException>(() => configs.SendConfigV2Async(new DeviceConfigRequestV2(["hostname lab-1"], connection) { Options = DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:{DeviceErrorCodes.CONFIG_REJECTED}] ", guarded.Message, StringComparison.Ordinal);
		Assert.Contains("CommitAfter", guarded.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(guarded));
		Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}] {TELNET_REFUSAL}", refused.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(refused));
		Assert.False(await device.ReceivedAConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(ssh.DeviceTypes);
	}

	/// <summary>
	/// Verifies that a device type the host registered itself and that needs Telnet is refused like the built-in ones: the steps hand its name to the client untouched, and the Telnet package
	/// decides by the transport of the driver, so no list of device types for Telnet lives in the steps.
	/// </summary>
	[Fact]
	public async Task Steps_WithACustomTelnetDriver_AreRefusedByTheTelnetPackage()
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: false, ssh, static drivers => drivers.AddTelnetGenericDriver("lab_os"));

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(provider, "send", new DeviceConnectionOverrideV2(HOST, device.Port, "lab_os"))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}] {TELNET_REFUSAL}", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.False(await device.ReceivedAConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(ssh.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the SSH device types of the same family are not touched by the Telnet gate: the request, sent through the steps of the domain that speaks SSH, reaches the SSH transport with its
	/// device type, as a retriable connection failure here, and the Telnet package is never asked.
	/// </summary>
	/// <param name="deviceType">The base or SSH device type.</param>
	[Theory]
	[InlineData("cisco_ios")]
	public async Task Steps_WithTheSshTypeOfTheSameFamily_ReachTheSshTransport(string deviceType)
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: false, ssh);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(provider, "send", new DeviceConnectionOverrideV2(HOST, device.Port, deviceType), SSH_DOMAIN)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:{DeviceErrorCodes.CONNECT_FAILED}] {SSH_SENTINEL}", failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.Equal(deviceType, Assert.Single(ssh.DeviceTypes));
		Assert.False(await device.ReceivedAConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	/// <summary>
	/// Verifies that the gate is the option of the Telnet package and nothing in the steps: with <c>Allow</c> set, the same request opens the socket (the loopback device sees the
	/// connection) and fails for another reason than the refusal.
	/// </summary>
	[Fact]
	public async Task Steps_WhenTelnetIsAllowed_OpenTheSocketForTheSameRequest()
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: true, ssh);

		// Act
		bool connected = false;
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(async () =>
		{
			Task running = RunAsync(provider, "send", new DeviceConnectionOverrideV2(HOST, device.Port, "cisco_ios"));
			connected = await device.ReceivedAConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
			await running.ConfigureAwait(true);
		}).ConfigureAwait(true);

		// Assert
		Assert.True(connected);
		Assert.DoesNotContain(TELNET_REFUSAL, failure.Message, StringComparison.Ordinal);
		Assert.Empty(ssh.DeviceTypes);
	}
}
