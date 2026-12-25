// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Broker.Doubles;
using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Broker;

public sealed partial class BrokerTests
{
	[Theory]
	[InlineData(SshHostKeyDecision.Revoked)]
	[InlineData(SshHostKeyDecision.Rejected)]
	[Trait("Case", "TC-BROKER-020")]
	public async Task OpenOnAConnectionWhoseKeyIsRefusedNow_FailsAndEndsIt(SshHostKeyDecision decision)
	{
		BrokerServer server = await StartServerAsync();
		SwitchableTrust trust = Switchable(server);
		await StartBrokerAsync(server, Sharing);
		ISshConnection connection = await ConnectAsync(server, Sharing);
		Assert.Equal("one\n", await RunAsync(connection, "echo one"));
		trust.Decision = decision;

		await Assert.ThrowsAnyAsync<SshException>(() => connection.OpenChannelAsync("session", cancellationToken: Token).AsTask());

		await connection.Closed.WaitAsync(Token);
		Assert.Equal(1, server.Authentications);
		Assert.Single(server.Programs);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-020")]
	public async Task ConnectToAConnectionWhoseKeyIsRevoked_MakesAnewAndIsRefused()
	{
		BrokerServer server = await StartServerAsync();
		SwitchableTrust trust = Switchable(server);
		await StartBrokerAsync(server, Sharing);
		ISshConnection first = await ConnectAsync(server, Sharing);
		trust.Decision = SshHostKeyDecision.Revoked;

		SshBrokerException refused = await Assert.ThrowsAsync<SshBrokerException>(() => ConnectAsync(server, Sharing));

		Assert.Equal("The broker refused the host key of the server.", refused.Message);
		await first.Closed.WaitAsync(Token);

		// The key exchange of the new connection refused the key, so nothing was sent to authenticate.
		Assert.Equal(1, server.Authentications);
	}

	// The key that was revoked is not the one the server shows any more, which only a new connection finds out.
	[Fact]
	[Trait("Case", "TC-BROKER-020")]
	public async Task ConnectAfterARevocation_IsServedByAConnectionVerifiedAnew()
	{
		BrokerServer server = await StartServerAsync();
		SwitchableTrust trust = Switchable(server);
		await StartBrokerAsync(server, Sharing);
		ISshConnection first = await ConnectAsync(server, Sharing);
		trust.RevokedOnce = true;

		ISshConnection second = await ConnectAsync(server, Sharing);

		await first.Closed.WaitAsync(Token);
		Assert.Equal("two\n", await RunAsync(second, "echo two"));
		Assert.Equal(2, server.Authentications);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-020")]
	public async Task FailingLookup_GivesNoConnectionAndNoChannel()
	{
		BrokerServer server = await StartServerAsync();
		SwitchableTrust trust = Switchable(server);
		await StartBrokerAsync(server, Sharing);
		ISshConnection connection = await ConnectAsync(server, Sharing);
		trust.Fails = true;

		await Assert.ThrowsAsync<SshBrokerException>(() => ConnectAsync(server, Sharing));
		await Assert.ThrowsAnyAsync<SshException>(() => connection.OpenChannelAsync("session", cancellationToken: Token).AsTask());

		Assert.False(connection.Closed.IsCompleted);
		trust.Fails = false;
		Assert.Equal("two\n", await RunAsync(await ConnectAsync(server, Sharing), "echo two"));
		Assert.Equal("one\n", await RunAsync(connection, "echo one"));
		Assert.Equal(1, server.Authentications);
	}

	private SwitchableTrust Switchable(BrokerServer server)
	{
		SwitchableTrust trust = new(server);
		_resolver.Trust = new SshHostTrust { Verifier = trust };

		return trust;
	}

	private sealed class SwitchableTrust(ISshHostKeyVerifier inner) : ISshHostKeyVerifier
	{
		public SshHostKeyDecision? Decision { get; set; }

		public bool RevokedOnce { get; set; }

		public bool Fails { get; set; }

		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
		{
			if (Fails)
			{
				throw new IOException("The store cannot be read.");
			}

			if (RevokedOnce)
			{
				RevokedOnce = false;

				return ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Revoked });
			}

			return Decision is SshHostKeyDecision decided
				? ValueTask.FromResult(new SshHostKeyVerification { Decision = decided })
				: inner.VerifyAsync(context, cancellationToken);
		}
	}
}
