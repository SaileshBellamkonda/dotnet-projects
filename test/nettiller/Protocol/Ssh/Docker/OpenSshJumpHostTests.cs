// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A jump host that is a real <c>sshd</c>: the container is its own bastion. The test logs in to the published address and asks the container to open a tunnel to its own <c>sshd</c> on the
/// loopback address of the inside (port 2222), so one container serves both hops and the two hops have different pin keys.
/// </summary>
/// <param name="fixture">The container of the Docker tier.</param>
[Trait("Category", "Docker")]
[Collection(OpenSshCollection.NAME)]
public sealed class OpenSshJumpHostTests(OpenSshLabFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	private const string UNRELATED_FINGERPRINT = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

	/// <summary>
	/// The device answers through the bastion, closing the transport closes both connections (the server holds no session afterwards), a wrong pin on the device is refused with the key of the device,
	/// a wrong pin on the bastion is refused with the key of the bastion, and a wrong bastion password is an authentication failure that names the jump host and does not repeat the password.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ThroughTheContainerItself_ConnectsPinsBothHops_AndEndsBothConnections()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			// The image switches TCP forwarding off, which is what a jump host needs.
			await lab.ApplySshdConfigAsync(["AllowTcpForwarding yes"], ct);
			SshScenarioEndpoint bastion = OpenSshLabFixture.EndpointOf(lab);
			SshScenarioEndpoint device = OpenSshLabFixture.InsideEndpointOf(lab);

			await JumpHostScenarios.ConnectsThroughTheBastionAsync(bastion, device, bothEnded: null, ct);
			Assert.True(
				await StreamReading.PollAsync(async () => (await lab.FindSessionProcessesAsync(ct)).Count == 0, TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(200), ct),
				"The server still holds a session after the transport that went through the bastion was disposed.");

			await JumpHostScenarios.DevicePinMismatchIsRefusedAsync(bastion, device, UNRELATED_FINGERPRINT, ct);
			await JumpHostScenarios.BastionPinMismatchIsRefusedAsync(bastion, device, UNRELATED_FINGERPRINT, deviceConnections: null, ct);
			await JumpHostScenarios.BastionAuthenticationFailureNamesTheJumpHostAsync(bastion, device, ct);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}
}
