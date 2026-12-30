// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.Ssh.Carriers;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Models;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// What a failure of the SSH stack becomes: the right NetTiller exception, a fixed message, and nothing the device sent.
/// </summary>
public sealed class SshFailureMappingTests
{
	private const string DEVICE_TEXT = "device-says-password-is-hunter2";

	[Fact]
	public void ConnectFailure_AuthenticationException_IsAnAuthenticationFailure()
	{
		NetTillerException mapped = SshFailureMapper.MapConnectFailure(new SshAuthenticationException(DEVICE_TEXT), "device.example", 22, null, null, bastionOnly: false, timedOut: false);

		Assert.IsType<DeviceAuthenticationException>(mapped);
		AssertNoDeviceText(mapped);
	}

	[Fact]
	public void ConnectFailure_Timeouts_AreTimeouts()
	{
		Assert.IsType<DeviceConnectTimeoutException>(SshFailureMapper.MapConnectFailure(new TimeoutException(DEVICE_TEXT), "d", 22, null, null, false, false));
		Assert.IsType<DeviceConnectTimeoutException>(SshFailureMapper.MapConnectFailure(new SshDisconnectedException(DEVICE_TEXT), "d", 22, null, null, false, timedOut: true));
	}

	[Fact]
	public void ConnectFailure_SocketAndConnectionFailures_NameTheCauseByEnumeration()
	{
		NetTillerException socket = SshFailureMapper.MapConnectFailure(new SocketException((int)SocketError.ConnectionRefused), "device.example", 22, null, null, false, false);
		NetTillerException connection = SshFailureMapper.MapConnectFailure(Disconnected(SshDisconnectReason.ProtocolError), "device.example", 22, null, null, false, false);
		NetTillerException carrier = SshFailureMapper.MapConnectFailure(
			new SshCarrierException(DEVICE_TEXT, new SocketException((int)SocketError.ConnectionRefused)), "device.example", 22, null, null, false, false);

		Assert.IsType<DeviceConnectionException>(socket);
		Assert.Contains(nameof(SocketError.ConnectionRefused), socket.Message, StringComparison.Ordinal);
		Assert.IsType<DeviceConnectionException>(connection);
		Assert.Contains(nameof(SshDisconnectReason.ProtocolError), connection.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(SocketError.ConnectionRefused), carrier.Message, StringComparison.Ordinal);
		AssertNoDeviceText(socket);
		AssertNoDeviceText(connection);
		AssertNoDeviceText(carrier);
	}

	[Fact]
	public void ConnectFailure_NoCommonAlgorithm_NamesTheCategoryAndHowToAddAlgorithms()
	{
		NetTillerException mapped = SshFailureMapper.MapConnectFailure(
			new SshNegotiationException(DEVICE_TEXT) { Category = SshAlgorithmCategory.HostKey }, "device.example", 22, null, null, false, false);

		Assert.IsType<DeviceConnectionException>(mapped);
		Assert.Contains(nameof(SshAlgorithmCategory.HostKey), mapped.Message, StringComparison.Ordinal);
		Assert.Contains("UpdateSshClient", mapped.Message, StringComparison.Ordinal);
		Assert.Contains("GoldBull.Ssh.Algorithms.Legacy", mapped.Message, StringComparison.Ordinal);
		AssertNoDeviceText(mapped);
	}

	[Fact]
	public void ConnectFailure_AnythingElse_IsAConnectionFailure_WithoutItsMessage()
	{
		NetTillerException mapped = SshFailureMapper.MapConnectFailure(new InvalidOperationException(DEVICE_TEXT), "device.example", 22, null, null, false, false);

		Assert.IsType<DeviceConnectionException>(mapped);
		AssertNoDeviceText(mapped);
	}

	[Fact]
	public void ConnectFailure_ThroughTheJumpHost_NamesTheJumpHost()
	{
		using SshConnectionContext bastion = CreateContext("bastion.example", 2200);

		NetTillerException mapped = SshFailureMapper.MapConnectFailure(new SshAuthenticationException(DEVICE_TEXT), "device.example", 22, null, bastion, bastionOnly: true, timedOut: false);

		Assert.Contains("jump host 'bastion.example:2200'", mapped.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(typeof(TimeoutException), typeof(DeviceConnectTimeoutException), false)]
	[InlineData(typeof(SshDisconnectedException), typeof(DeviceConnectionException), true)]
	[InlineData(typeof(ObjectDisposedException), typeof(DeviceConnectionException), true)]
	[InlineData(typeof(InvalidOperationException), typeof(DeviceConnectionException), true)]
	[InlineData(typeof(IOException), typeof(DeviceConnectionException), true)]
	[InlineData(typeof(SshException), typeof(DeviceBusyException), true)]
	[InlineData(typeof(SshException), typeof(DeviceConnectionException), false)]
	public void ChannelOpenFailure_MapsToTheRightException(Type failureType, Type expected, bool connected)
	{
		Exception failure = failureType == typeof(ObjectDisposedException) ? new ObjectDisposedException("x") : (Exception)Activator.CreateInstance(failureType, DEVICE_TEXT)!;

		NetTillerException mapped = SshFailureMapper.MapChannelOpenFailure(failure, connected, SshChannelKind.Exec);

		Assert.IsType(expected, mapped);
		AssertNoDeviceText(mapped);
	}

	[Theory]
	[InlineData(SshChannelKind.Exec, SshChannelOpenFailureReason.AdministrativelyProhibited, typeof(DeviceBusyException))]
	[InlineData(SshChannelKind.Exec, SshChannelOpenFailureReason.ResourceShortage, typeof(DeviceBusyException))]
	[InlineData(SshChannelKind.Exec, SshChannelOpenFailureReason.ConnectFailed, typeof(DeviceBusyException))]
	[InlineData(SshChannelKind.DirectTcpIp, SshChannelOpenFailureReason.AdministrativelyProhibited, typeof(DeviceBusyException))]
	[InlineData(SshChannelKind.DirectTcpIp, SshChannelOpenFailureReason.ResourceShortage, typeof(DeviceBusyException))]
	[InlineData(SshChannelKind.DirectTcpIp, SshChannelOpenFailureReason.ConnectFailed, typeof(DeviceConnectionException))]
	public void ChannelOpenFailure_OfARefusedChannel_FollowsTheKindAndTheReason(SshChannelKind kind, SshChannelOpenFailureReason reason, Type expected)
	{
		NetTillerException mapped = SshFailureMapper.MapChannelOpenFailure(new SshChannelOpenException(DEVICE_TEXT) { FailureReason = reason }, connected: true, kind);

		Assert.IsType(expected, mapped);
		AssertNoDeviceText(mapped);
	}

	[Fact]
	public void OperationFailure_KeepsTheFixedMessage_AndASanitizedInner()
	{
		DeviceConnectionException mapped = SshFailureMapper.MapOperationFailure(new IOException(DEVICE_TEXT), "Writing failed.");

		Assert.Equal("Writing failed.", mapped.Message);
		Assert.IsType<SshFailureStandIn>(mapped.InnerException);
		AssertNoDeviceText(mapped);
	}

	[Fact]
	public void Sanitizer_KeepsCancellation_AndNamesOtherTypesOnly()
	{
		OperationCanceledException cancelled = new();

		Assert.Same(cancelled, SshExceptionSanitizer.Sanitize(cancelled));
		SshFailureStandIn standIn = Assert.IsType<SshFailureStandIn>(SshExceptionSanitizer.Sanitize(Disconnected(SshDisconnectReason.ConnectionLost)));
		Assert.Contains(nameof(SshDisconnectedException), standIn.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(SshDisconnectReason.ConnectionLost), standIn.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(DEVICE_TEXT, standIn.Message, StringComparison.Ordinal);
		Assert.Same(standIn, SshExceptionSanitizer.Sanitize(standIn));
	}

	private static void AssertNoDeviceText(Exception exception) =>
		Assert.DoesNotContain("hunter2", exception.ToString(), StringComparison.Ordinal);

	private static SshDisconnectedException Disconnected(SshDisconnectReason reason) => new(DEVICE_TEXT) { DisconnectReason = reason };

	private static SshConnectionContext CreateContext(string host, int port) =>
		SshConnectionContextFactory.Create(
			host,
			port,
			new SshCredentials("ops", "pw", null, null, null),
			new SshConnectionSettings(
				4,
				true,
				SshHostKeyVerificationMode.Strict,
				new Dictionary<string, string>(),
				null,
				Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance),
			SshHarness.Stack.Registry);
}
