// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

public sealed partial class NetTillerClientTests
{
	#region TestConnectionAsync

	/// <summary>
	/// Verifies that connection details from the transport (server version, host key) are copied into the probe result.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_CopiesTheConnectionDetailsOfTheSession()
	{
		// Arrange
		DetailedSessionFactory factory = new(_time, new DeviceConnectionDetails
		{
			ServerVersion = "SSH-2.0-OpenSSH_9.6",
			HostKeyName = "ssh-ed25519",
			HostKeyFingerprintSha256 = "3nu+JVmB3PW/BsKEQdzqZe139Q49QQr3aZ4jEP62RiQ",
		});
		Harness h = CreateHarness(factory: factory);

		// Act
		DeviceProbeResult result = await h.Client.TestConnectionAsync(_linuxTarget, Ct);

		// Assert
		Assert.Equal("SSH-2.0-OpenSSH_9.6", result.ServerVersion);
		Assert.Equal("ssh-ed25519", result.HostKeyName);
		Assert.Equal("3nu+JVmB3PW/BsKEQdzqZe139Q49QQr3aZ4jEP62RiQ", result.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies that failures while connecting are reported in the result with a category and a message, never thrown.
	/// </summary>
	/// <param name="failureType">The failure the factory throws.</param>
	[Theory]
	[InlineData(typeof(DeviceAuthenticationException))]
	[InlineData(typeof(DeviceConnectionException))]
	[InlineData(typeof(DeviceConnectTimeoutException))]
	[InlineData(typeof(DeviceBusyException))]
	[InlineData(typeof(DeviceReadTimeoutException))]
	[InlineData(typeof(DevicePromptNotFoundException))]
	public async Task TestConnectionAsync_WhenConnectingFails_ReportsTheFailureInTheResult(Type failureType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(failureType);
		Harness h = CreateHarness();
		Exception failure = (Exception)Activator.CreateInstance(failureType, "the device said no")!;
		h.Farm.Factory.FailNextConnect(failure);

		// Act
		DeviceProbeResult result = await h.Client.TestConnectionAsync(_linuxTarget, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(failureType.Name, result.ErrorKind);
		Assert.Equal("the device said no", result.Error);
		Assert.Equal(HOST, result.Host);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a rejected host key reports the fingerprint the device presented so it can be configured.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenTheHostKeyIsRejected_ReportsThePresentedFingerprint()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.Factory.FailNextConnect(new DeviceHostKeyException("SSH host key verification failed for 'device.example.com'.")
		{
			HostKeyName = "ssh-ed25519",
			PresentedFingerprintSha256 = "3nu+JVmB3PW/BsKEQdzqZe139Q49QQr3aZ4jEP62RiQ",
		});

		// Act
		DeviceProbeResult result = await h.Client.TestConnectionAsync(_linuxTarget, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(nameof(DeviceHostKeyException), result.ErrorKind);
		Assert.Equal("ssh-ed25519", result.HostKeyName);
		Assert.Equal("3nu+JVmB3PW/BsKEQdzqZe139Q49QQr3aZ4jEP62RiQ", result.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies that a failure that is not a NetTiller error is reported by type only, without its message.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WithAnIOFailure_ReportsTheTypeOnly()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.Factory.FailNextConnect(new IOException("raw socket text with 10.1.2.3"));

		// Act
		DeviceProbeResult result = await h.Client.TestConnectionAsync(_linuxTarget, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(nameof(IOException), result.ErrorKind);
		Assert.DoesNotContain("10.1.2.3", result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that configuration problems still throw from a probe (they are not connection failures).
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WithAConfigurationProblem_Throws()
	{
		// Arrange
		Harness h = CreateHarness(o => o.Password = null);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceAuthenticationException>(() => h.Client.TestConnectionAsync(_linuxTarget, Ct));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.TestConnectionAsync(new DeviceTarget(HOST, DeviceType: "nope"), Ct));
		Assert.Empty(h.Farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that a probe failure that is not a connection failure (an unexpected exception type) is not swallowed.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WithAnUnexpectedException_Propagates()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.Factory.FailNextConnect(new InvalidOperationException("bug"));

		// Act & Assert
		await Assert.ThrowsAsync<InvalidOperationException>(() => h.Client.TestConnectionAsync(_linuxTarget, Ct));
	}

	/// <summary>
	/// Verifies that cancelling a probe propagates instead of being reported as a failed connection.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenCancelled_ThrowsOperationCanceledException()
	{
		// Arrange
		Harness h = CreateHarness();
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.Client.TestConnectionAsync(_linuxTarget, cancellation.Token));
	}

	#endregion
}
