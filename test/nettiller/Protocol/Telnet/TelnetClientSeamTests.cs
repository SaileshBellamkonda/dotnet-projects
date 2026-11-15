// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net.Sockets;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The seam between the client and the Telnet package, through the public client over a real loopback socket: Telnet is refused for every device type whose platform accepts a login dialog until
/// <see cref="TelnetOptions.Allow"/> is set, and the refusal comes before a socket is opened; once it is set, the client connects and starts the login, and a login that is cancelled ends within a second and leaves
/// no socket open.
/// </summary>
public sealed class TelnetClientSeamTests
{
	private const string HOST = "127.0.0.1";

	private static readonly string[] _dialogKeys = ["arista_eos", "cisco_ios", "cisco_ioswlc", "cisco_nxos", "cisco_xe", "cisco_xr", "generic", "generic_termserver", "huawei", "huawei_vrp", "juniper", "juniper_junos", "paloalto_panos", "terminal_server"];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets every key of the built-in registry whose platform accepts a login dialog, the login of Telnet: a table of this class, not a list read from the descriptors.</summary>
	public static TheoryData<string> TelnetKeys => [.. _dialogKeys];

	/// <summary>
	/// Verifies that the table of keys of this class is the set of keys whose platform accepts a login dialog, so that a platform that is added, or whose logins change, has to be put in the table or taken out of it.
	/// </summary>
	[Fact]
	public void TelnetKeys_AreTheKeysWhosePlatformAcceptsALoginDialog()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		string[] accepting = [.. registry.DeviceTypes.Where(key => registry.TryGetPlatform(key, out PlatformDescriptor? platform) && platform.AcceptedLogins.Contains(TransportLoginStyle.InBandDialog)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal([.. _dialogKeys.Order(StringComparer.Ordinal)], accepting);
	}

	private static ServiceProvider Provider(bool allow)
	{
		ServiceCollection services = new();
		_ = services
			.AddNetTillerWithDefaultDrivers(static options =>
			{
				options.Username = "netops";
				options.Password = "not-a-real-password";
			})
			.UseTelnetProtocol(options => options.Allow = allow);
		return services.BuildServiceProvider();
	}

	[Theory]
	[MemberData(nameof(TelnetKeys))]
	public async Task NotAllowed_EveryKeyThatAcceptsADialogLoginIsRefused_WithTheFixedMessage_BeforeASocketIsOpened(string deviceType)
	{
		await using LoopbackDevice device = new();
		using ServiceProvider provider = Provider(allow: false);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await client.SendCommandAsync(new DeviceTarget(HOST, device.Port, deviceType), "show version", cancellationToken: Ct));

		Assert.Equal(TelnetTransportFactory.DISABLED_MESSAGE, failure.Message);
		await Task.Delay(200, Ct);
		Assert.False(device.HasPendingConnection);
	}

	[Fact]
	public async Task NotAllowed_TheProbeThrowsLikeAnyConfigurationError()
	{
		await using LoopbackDevice device = new();
		using ServiceProvider provider = Provider(allow: false);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await client.TestConnectionAsync(new DeviceTarget(HOST, device.Port, "cisco_ios"), Ct));

		Assert.Equal(TelnetTransportFactory.DISABLED_MESSAGE, failure.Message);
		await Task.Delay(200, Ct);
		Assert.False(device.HasPendingConnection);
	}

	[Fact]
	public async Task NotAllowed_ADeviceTypeWhosePlatformAcceptsNoLoginDialogIsRefusedByTheDriver_NotByTheTelnetTransport()
	{
		await using LoopbackDevice device = new();
		using ServiceProvider provider = Provider(allow: false);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// The Linux platform accepts no login dialog, so the call is refused for that reason and not because Telnet is off.
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await client.SendCommandAsync(new DeviceTarget(HOST, device.Port, "linux"), "show version", cancellationToken: Ct));

		Assert.DoesNotContain("TelnetOptions.Allow", failure.Message, StringComparison.Ordinal);
		Assert.Contains("does not support the session protocol", failure.Message, StringComparison.Ordinal);
		Assert.False(device.HasPendingConnection);
	}

	/// <summary>
	/// Verifies that the pre-flight comes before the Telnet transport: a request that the platform cannot honour (the change would be lost without a commit) is reported as such, before anything is opened, whatever
	/// the transport would have said.
	/// </summary>
	[Fact]
	public async Task SendConfig_OverTelnetWithARequestThatWouldBeLost_ReportsThePreflightBeforeAnySocketIsOpened()
	{
		await using LoopbackDevice device = new();
		using ServiceProvider provider = Provider(allow: false);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			async () => await client.SendConfigAsync(new DeviceTarget(HOST, device.Port, "juniper_junos"), ["set system host-name lab-1"], cancellationToken: Ct));

		Assert.Contains("committed", failure.Message, StringComparison.Ordinal);
		await Task.Delay(200, Ct);
		Assert.False(device.HasPendingConnection);
	}

	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("huawei")]
	[InlineData("juniper_junos")]
	public async Task Allowed_TheClientOpensTheSocketAndStartsTheLogin_AndACancelledLoginLeavesNoSocketOpen(string deviceType)
	{
		await using LoopbackDevice device = new();
		using ServiceProvider provider = Provider(allow: true);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		Task<CommandResult> call = client.SendCommandAsync(new DeviceTarget(HOST, device.Port, deviceType), "show version", cancellationToken: cancel.Token);
		using NetworkStream stream = await device.AcceptAsync(Ct);
		long cancelledAt = Stopwatch.GetTimestamp();
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await call);
		TimeSpan took = Stopwatch.GetElapsedTime(cancelledAt);
		bool closed = await LoopbackDevice.ReadsToTheEndAsync(stream, TimeSpan.FromSeconds(5), Ct);

		Assert.True(took < TimeSpan.FromSeconds(1), $"The cancelled login took {took}.");
		Assert.True(closed);
	}
}
