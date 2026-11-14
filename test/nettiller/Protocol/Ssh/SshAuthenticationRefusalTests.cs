// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet.Common;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Which authentication failures of the SSH transport are a refusal by the device (<see cref="DeviceAuthenticationException.IsDeviceRefusal"/>): the server refusing the credentials is, a user name or an
/// authentication method that is not configured and a private key that cannot be loaded are failures of this side that never reached the device.
/// </summary>
public sealed class SshAuthenticationRefusalTests
{
	private const string DEVICE_TEXT = "device-says-password-is-hunter2";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static SshConnectionSettings Settings() =>
		new(
			TimeSpan.FromSeconds(5),
			Encoding.UTF8,
			4,
			true,
			SshHostKeyVerificationMode.Strict,
			new Dictionary<string, string>(),
			null,
			true,
			Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

	[Fact]
	public void ConnectFailure_TheServerRefusesTheCredentials_IsADeviceRefusal()
	{
		NetTillerException mapped = SshFailureMapper.MapConnectFailure(new SshAuthenticationException(DEVICE_TEXT), "device.example", 22, null, null, bastionOnly: false, timedOut: false);

		DeviceAuthenticationException refusal = Assert.IsType<DeviceAuthenticationException>(mapped);
		Assert.True(refusal.IsDeviceRefusal);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, refusal.FailureKind);
	}

	[Fact]
	public void ConnectFailure_TheBastionRefusesTheCredentials_IsADeviceRefusal()
	{
		using SshConnectionContext bastion = SshConnectionContextFactory.Create("bastion.example", 2200, "bastion.example", 2200, new SshCredentials("ops", "pw", null, null, null), Settings());

		NetTillerException mapped = SshFailureMapper.MapConnectFailure(new SshAuthenticationException(DEVICE_TEXT), "device.example", 22, null, bastion, bastionOnly: true, timedOut: false);

		Assert.True(Assert.IsType<DeviceAuthenticationException>(mapped).IsDeviceRefusal);
	}

	[Fact]
	public void ConnectFailure_AnythingThatIsNotAnAuthenticationFailure_IsNotADeviceRefusal()
	{
		NetTillerException mapped = SshFailureMapper.MapConnectFailure(new InvalidOperationException(DEVICE_TEXT), "device.example", 22, null, null, bastionOnly: false, timedOut: false);

		Assert.IsNotType<DeviceAuthenticationException>(mapped);
	}

	[Fact]
	public void Create_WithoutAUserName_IsNotADeviceRefusal()
	{
		DeviceAuthenticationException failure = Assert.Throws<DeviceAuthenticationException>(
			() => SshConnectionContextFactory.Create("device.example", 22, "device.example", 22, new SshCredentials(" ", "pw", null, null, null), Settings()));

		Assert.False(failure.IsDeviceRefusal);
	}

	[Fact]
	public void Create_WithoutAnAuthenticationMethod_IsNotADeviceRefusal()
	{
		DeviceAuthenticationException failure = Assert.Throws<DeviceAuthenticationException>(
			() => SshConnectionContextFactory.Create("device.example", 22, "device.example", 22, new SshCredentials("ops", null, null, null, null), Settings()));

		Assert.False(failure.IsDeviceRefusal);
	}

	[Fact]
	public void Create_WithAPrivateKeyThatCannotBeLoaded_IsNotADeviceRefusal()
	{
		DeviceAuthenticationException failure = Assert.Throws<DeviceAuthenticationException>(
			() => SshConnectionContextFactory.Create("device.example", 22, "device.example", 22, new SshCredentials("ops", null, "this is not a private key", null, null), Settings()));

		Assert.False(failure.IsDeviceRefusal);
		Assert.DoesNotContain("this is not a private key", failure.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Open_WithoutAUserName_IsNotADeviceRefusalAndOpensNoSocket()
	{
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshConnection.OpenAsync(SshHarness.Request("device.example", 22, username: null), new SshOptions(), Ct));

		Assert.False(failure.IsDeviceRefusal);
	}

	[Fact]
	public async Task Open_WithoutAnyAuthenticationSecret_IsNotADeviceRefusalAndOpensNoSocket()
	{
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshConnection.OpenAsync(SshHarness.Request("device.example", 22, password: null), new SshOptions(), Ct));

		Assert.False(failure.IsDeviceRefusal);
	}
}
