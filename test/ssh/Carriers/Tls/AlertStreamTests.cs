// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// The alert that the platform writes synchronously on Windows reaches a carrier that takes no synchronous write.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertStreamTests
{
	[Fact]
	[Trait("Case", "TC-CARRIER-016")]
	public async Task SynchronousWrite_IsHeldAndSentLater()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using (client)
		await using (server)
		{
			await using SshTlsAlertStream stream = new(client.Stream);
			byte[] alert = [21, 3, 3, 0, 2, 2, 42];

			stream.Write(alert);
			await stream.SendHeldAsync(TestContext.Current.CancellationToken);

			byte[] received = new byte[alert.Length];
			await server.Stream.ReadExactlyAsync(received, TestContext.Current.CancellationToken);
			Assert.Equal(alert, received);
		}
	}
}
