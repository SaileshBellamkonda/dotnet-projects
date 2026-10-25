// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using GoldBull.NetTiller.Core.Transport;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// The Telnet gate seen from the activities: a request over Telnet is refused when the connection is opened, by the Telnet package, until its <c>TelnetOptions.Allow</c> is set, and no
/// socket is opened for it. The activities decide nothing about Telnet themselves.
/// </summary>
/// <remarks>
/// <para>
/// The Telnet package owns the decision to refuse (<c>TelnetClientSeamTests</c> and <c>TelnetFactoryTests</c> in <c>NetTiller.Protocol.Telnet.Tests</c> pin its message and that no socket is opened), so
/// what is proved here is the part of the activities: every activity that reaches a device passes the request to the client untouched, the refusal comes back as the non-retriable
/// <c>Unsupported</c> failure, the SSH device types of the same family are not affected, and the same request is let through once the package is told to allow Telnet.
/// </para>
/// <para>
/// The stack is the real one: the real client, the real Telnet package, and a loopback listener that the request addresses, which records whether anything connected. The SSH transport is a double that
/// records the request and fails with a sentinel, so that a request that reaches it is told apart from one that is refused.
/// </para>
/// <para>
/// A credential domain has one session protocol, so the two protocols live in two domains that share the host and the credentials: the Telnet package is the protocol of the default domain, which every
/// request of these tests goes through, and the SSH double is the protocol of the domain keyed <c>ssh</c>, which only the activities that serve an SSH device type go through.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerTelnetGateTests
{
	private const string HOST = "127.0.0.1";
	private const string TELNET_REFUSAL = "Telnet is disabled";
	private const string SSH_SENTINEL = "sentinel: the ssh transport was asked";
	private const string SSH_DOMAIN = "ssh";
	private const string OWNER = "GoldBull.NetTiller.DTFx.Activities.Tests";

	/// <summary>Gets the activities that reach a device, by name.</summary>
	public static TheoryData<string> ReachingActivities => ["send", "batch", "probe", "detect", "get", "config", "save"];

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
		services.Configure<NetTillerActivityOptions>(static options => options.AllowRequestConnectionOverride = true);
		services.Configure<NetTillerActivityOptions>(SSH_DOMAIN, static options => options.AllowRequestConnectionOverride = true);
		if (drivers is not null)
		{
			builder.ConfigureDrivers(drivers);
		}

		services.AddDurableTaskWorker(builder =>
		{
			_ = builder.AddNetTillerActivities();
			_ = builder.AddNetTillerActivities(SSH_DOMAIN);
		});
		return services.BuildServiceProvider();
	}

	private static Task RunAsync(ServiceProvider provider, string activity, DeviceConnectionOverrideV2 connection, string? domain = null)
	{
		INetTillerCommandActivities commands = domain is null ? provider.GetRequiredService<INetTillerCommandActivities>() : provider.GetRequiredKeyedService<INetTillerCommandActivities>(domain);
		INetTillerConfigActivities configs = domain is null ? provider.GetRequiredService<INetTillerConfigActivities>() : provider.GetRequiredKeyedService<INetTillerConfigActivities>(domain);
		return activity switch
		{
			"send" => commands.SendCommandV2Async(new DeviceCommandRequestV2("show version", connection)),
			"batch" => commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version", "show clock"], connection)),
			"probe" => commands.TestConnectionV2Async(new DeviceProbeRequestV2(connection)),
			"detect" => commands.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(connection)),
			"get" => configs.GetConfigV2Async(new DeviceGetConfigRequestV2(connection)),
			"config" => configs.SendConfigV2Async(new DeviceConfigRequestV2(["hostname lab-1"], connection)),
			"save" => configs.SaveConfigV2Async(new DeviceConfigSaveRequestV2(connection)),
			_ => throw new ArgumentOutOfRangeException(nameof(activity), activity, "Unknown activity."),
		};
	}

	/// <summary>
	/// Verifies, for every activity that reaches a device, that a request over Telnet is refused with the non-retriable <c>Unsupported</c> failure that names the Telnet package's switch, that no
	/// socket is opened for it, and that the SSH transport is never asked.
	/// </summary>
	/// <param name="activity">The activity.</param>
	[Theory]
	[MemberData(nameof(ReachingActivities))]
	public async Task Activities_WithATelnetDeviceType_AreRefusedByTheTelnetPackage_BeforeASocketIsOpened(string activity)
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: false, ssh);

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => RunAsync(provider, activity, new DeviceConnectionOverrideV2(HOST, device.Port, "cisco_ios"))).ConfigureAwait(true);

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
	public async Task CommitAndFileActivities_WithATelnetDeviceType_AreUnsupportedBeforeASocketIsOpened()
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: false, ssh);
		INetTillerConfigActivities configs = provider.GetRequiredService<INetTillerConfigActivities>();
		INetTillerFileActivities files = provider.GetRequiredService<INetTillerFileActivities>();
		DeviceConnectionOverrideV2 junos = new(HOST, device.Port, "juniper_junos");
		DeviceConnectionOverrideV2 ios = new(HOST, device.Port, "cisco_ios");

		// Act
		DurableTaskFailureException commit = await Assert.ThrowsAsync<DurableTaskFailureException>(() => configs.CommitConfigV2Async(new DeviceConfigCommitRequestV2(junos))).ConfigureAwait(true);
		DurableTaskFailureException upload = await Assert.ThrowsAsync<DurableTaskFailureException>(() => files.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/a.txt", ios) { InlineContentBase64 = Convert.ToBase64String("a"u8.ToArray()) })).ConfigureAwait(true);
		DurableTaskFailureException download = await Assert.ThrowsAsync<DurableTaskFailureException>(() => files.DownloadFileV2Async(new DeviceFileDownloadRequestV2("flash:/a.txt", "a.txt", ios))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}] {TELNET_REFUSAL}", commit.Message, StringComparison.Ordinal);
		foreach (DurableTaskFailureException failure in (DurableTaskFailureException[])[commit, upload, download])
		{
			Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}] ", failure.Message, StringComparison.Ordinal);
			Assert.True(NetTillerFailure.IsNonRetriable(failure));
		}

		Assert.False(await device.ReceivedAConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(ssh.DeviceTypes);
	}

	/// <summary>
	/// Verifies the order of the refusals for a commit-model platform reached over Telnet: the commit guard of the activity (a push that would be lost without <c>CommitAfter</c>) answers first, as
	/// the non-retriable <c>ConfigRejected</c> failure, and a push with <c>CommitAfter</c> is then refused by the Telnet package as <c>Unsupported</c>. Both refuse before a socket is opened, so the order costs
	/// the caller one corrected request and nothing on the device.
	/// </summary>
	/// <param name="deviceType">A commit-model device type that is reached over the Telnet package, whose login is a dialog in the session.</param>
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
		INetTillerConfigActivities configs = provider.GetRequiredService<INetTillerConfigActivities>();
		DeviceConnectionOverrideV2 connection = new(HOST, device.Port, deviceType);

		// Act
		DurableTaskFailureException guarded = await Assert.ThrowsAsync<DurableTaskFailureException>(() => configs.SendConfigV2Async(new DeviceConfigRequestV2(["hostname lab-1"], connection))).ConfigureAwait(true);
		DurableTaskFailureException refused = await Assert.ThrowsAsync<DurableTaskFailureException>(() => configs.SendConfigV2Async(new DeviceConfigRequestV2(["hostname lab-1"], connection) { Options = DeviceConfigOptions.CommitAfter })).ConfigureAwait(true);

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
	/// Verifies that a device type the host registered itself and that needs Telnet is refused like the built-in ones: the activities hand its name to the client untouched, and the Telnet package
	/// decides by the transport of the driver, so no list of Telnet device types lives in the activities.
	/// </summary>
	[Fact]
	public async Task Activities_WithACustomTelnetDriver_AreRefusedByTheTelnetPackage()
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: false, ssh, static drivers => drivers.AddTelnetGenericDriver("lab_os"));

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => RunAsync(provider, "send", new DeviceConnectionOverrideV2(HOST, device.Port, "lab_os"))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}] {TELNET_REFUSAL}", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.False(await device.ReceivedAConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(ssh.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the SSH device types of the same family are not touched by the Telnet gate: the request, sent through the activities of the domain that speaks SSH, reaches the SSH transport with its
	/// device type, as a retriable connection failure here, and the Telnet package is never asked.
	/// </summary>
	/// <param name="deviceType">The base or SSH device type.</param>
	[Theory]
	[InlineData("cisco_ios")]
	public async Task Activities_WithTheSshTypeOfTheSameFamily_ReachTheSshTransport(string deviceType)
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: false, ssh);

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => RunAsync(provider, "send", new DeviceConnectionOverrideV2(HOST, device.Port, deviceType), SSH_DOMAIN)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:{DeviceErrorCodes.CONNECT_FAILED}] {SSH_SENTINEL}", failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.Equal(deviceType, Assert.Single(ssh.DeviceTypes));
		Assert.False(await device.ReceivedAConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	/// <summary>
	/// Verifies that the gate is the option of the Telnet package and nothing in the activities: with <c>Allow</c> set, the same request opens the socket (the loopback device sees the
	/// connection) and fails for another reason than the refusal.
	/// </summary>
	[Fact]
	public async Task Activities_WhenTelnetIsAllowed_OpenTheSocketForTheSameRequest()
	{
		// Arrange
		using Listener device = new();
		SshRecorder ssh = new();
		await using ServiceProvider provider = Build(allowTelnet: true, ssh);

		// Act
		bool connected = false;
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(async () =>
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
