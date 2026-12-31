// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests that the SSH transport uses one trimmed form of the host of a request, for the pin lookup and for everything after it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshConnectionHostTrimTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a host with white space around it connects with the pin of the trimmed host under strict host-key verification.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithAPaddedHostAndAPin_Connects()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshScenarioEndpoint endpoint = SshScenarioEndpoint.For(server);
		DeviceTransportRequest request = SshHarness.Request(" " + endpoint.Host + "\t", endpoint.Port, endpoint.User, endpoint.Password);

		// Act
		await using IDeviceTransport transport = await SshHarness.Factory(endpoint.Pinned()).CreateAsync(request, Ct);

		// Assert
		Assert.True(transport.IsAlive);
		Assert.Equal(endpoint.FingerprintSha256, ((SshShellTransport)transport).Details.HostKeyFingerprintSha256);
	}
}
