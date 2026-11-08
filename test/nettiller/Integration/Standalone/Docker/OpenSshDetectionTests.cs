// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T2: the detection of the device type (<see cref="INetTillerClient.DetectDeviceTypeAsync"/>) against a real OpenSSH server (a Testcontainers <c>linuxserver/openssh-server</c> container, or the bring-your-own host
/// of <c>NETTILLER_IT_HOST</c>), which is a Linux host. The detection only reads, so it is safe against a bring-your-own host too.
/// </summary>
/// <param name="fixture">The shared SSH server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpenSshDetectionTests(SshTargetFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	/// <summary>
	/// Verifies that a real Linux host is recognized as <c>linux</c> when the caller names no device type, and that the best match is not a tie.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DetectDeviceTypeAsync_OnARealLinuxHostWithoutAHint_RecognizesLinux()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using TargetClient host = TargetClient.Create(target, options => options.DeviceType = null);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceTypeDetectionResult result = await host.Client.DetectDeviceTypeAsync(host.DeviceTarget with { DeviceType = null }, cancellationToken: limit.Token);

		// Assert
		Assert.Equal("linux", result.BestMatch);
		Assert.False(result.IsTie);
	}

	/// <summary>
	/// Verifies that the same host is recognized when the caller hints <c>linux</c>.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DetectDeviceTypeAsync_OnARealLinuxHostWithTheHint_RecognizesLinux()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using TargetClient host = TargetClient.Create(target);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceTypeDetectionResult result = await host.Client.DetectDeviceTypeAsync(host.DeviceTarget, cancellationToken: limit.Token);

		// Assert
		Assert.Equal("linux", result.BestMatch);
	}
}
