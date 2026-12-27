// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.Ssh.Certificates.Types.Doubles;
using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Certificates.Types;

public sealed partial class UserCertificateTests
{
	private static readonly (string Name, byte[] Value)[] EveryPermission =
	[
		("permit-X11-forwarding", []),
		("permit-agent-forwarding", []),
		("permit-port-forwarding", []),
		("permit-pty", []),
		("permit-user-rc", []),
	];

	[Theory]
	[InlineData("pty-req")]
	[InlineData("tcpip-forward")]
	[InlineData("direct-tcpip")]
	[InlineData("agent-req")]
	[InlineData("x11-req")]
	[Trait("Case", "TC-CERT-019")]
	public async Task FeatureWithoutItsPermission_IsRefused(string feature)
	{
		CertificateServer server = await StartServerAsync();
		ISshConnection permitted = await LogOnAsync(server, UserCertificate() with { Extensions = EveryPermission });
		ISshConnection bare = await LogOnAsync(server, UserCertificate());

		Assert.True(await GrantedAsync(permitted, feature));
		Assert.False(await GrantedAsync(bare, feature));
	}

	[Fact]
	[Trait("Case", "TC-CERT-020")]
	public async Task Permission_DoesNotWidenTheLocalPolicy()
	{
		CertificateServer server = await StartServerAsync(new ServerSetup
		{
			Users = new SshCertificatePublicKeyVerifier(Trust(), Time),
			DeniesForwarding = true,
		});
		ISshConnection connection = await LogOnAsync(
			server,
			UserCertificate() with { Extensions = [("permit-port-forwarding", []), ("permit-pty", [])] });

		Assert.True(await GrantedAsync(connection, "pty-req"));
		Assert.False(await GrantedAsync(connection, "direct-tcpip"));
	}

	[Fact]
	[Trait("Case", "TC-CERT-021")]
	public async Task ForcedCommand_ReplacesEveryProgram()
	{
		CertificateServer server = await StartServerAsync();
		ISshConnection connection = await LogOnAsync(
			server,
			UserCertificate() with { CriticalOptions = [("force-command", TestCertificate.Text("backup"))] });

		foreach (SshRequest request in new[] { SshSessionRequests.Command("rm -rf /"), SshSessionRequests.Shell(), SshSessionRequests.Subsystem("sftp") })
		{
			ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
			Assert.True(await channel.SendRequestAsync(request, Token));
		}

		Assert.Equal(["backup", "backup", "backup"], server.Commands);
	}

	[Theory]
	[InlineData("192.0.2.0/24,2001:db8::/32", "192.0.2.9", true)]
	[InlineData("192.0.2.0/24,2001:db8::/32", "2001:db8::9", true)]
	[InlineData("192.0.2.0/24,2001:db8::/32", "198.51.100.9", false)]
	[Trait("Case", "TC-CERT-022")]
	public async Task SourceAddress_LimitsWhereTheCertificateWorks(string list, string address, bool accepted) =>
		await AssertSourceAddressAsync(list, address, accepted);

	[Theory]
	[InlineData("192.0.2.?", true)]
	[InlineData("", false)]
	[InlineData("not-an-address", false)]
	[Trait("Case", "TC-CERT-023")]
	public async Task SourceAddress_TakesWildcardsAndOtherwiseMatchesNothing(string list, bool accepted) =>
		await AssertSourceAddressAsync(list, "192.0.2.9", accepted);

	[Fact]
	[Trait("Case", "TC-CERT-024")]
	public async Task VerificationRequired_RefusesASignatureWithoutIt()
	{
		CertificateServer server = await StartServerAsync();

		await RefusedAsync(server, UserCertificate() with { CriticalOptions = [("verify-required", [])] });
	}

	[Theory]
	[InlineData(ulong.MaxValue, true)]
	[InlineData(4_000_000_000UL, false)]
	[InlineData(ulong.MaxValue - 1, false)]
	[Trait("Case", "TC-PKACCOUNTS-016")]
	public async Task CertificateWithAnEnd_IsRefusedThePublicKeySubsystem(ulong validBefore, bool granted)
	{
		CertificateServer server = await StartServerAsync(new ServerSetup
		{
			Users = new SshCertificatePublicKeyVerifier(Trust(), Time),
			Subsystem = "publickey",
		});
		ISshConnection connection = await LogOnAsync(server, UserCertificate() with { ValidBefore = validBefore, Extensions = EveryPermission });
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.Equal(granted, await channel.SendRequestAsync(SshSessionRequests.Subsystem("publickey"), Token));
	}

	private async Task AssertSourceAddressAsync(string list, string address, bool accepted)
	{
		CertificateServer server = await StartServerAsync();
		server.Network.ClientAddress = IPAddress.Parse(address);

		await AssertOutcomeAsync<SshAuthenticationException>(LogOnAsync(
			server,
			UserCertificate() with { CriticalOptions = [("source-address", TestCertificate.Text(list))] }), accepted);
	}

	private async Task<bool> GrantedAsync(ISshConnection connection, string feature)
	{
		if (feature == "tcpip-forward")
		{
			byte[] data = new PeerDataWriter().WriteString("127.0.0.1").WriteUInt32(0).ToArray();

			return (await connection.SendGlobalRequestAsync(new SshRequest(feature, data, WantReply: true), Token)).Succeeded;
		}

		if (feature == "direct-tcpip")
		{
			return await OpensAsync(connection);
		}

		await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		SshRequest request = feature switch
		{
			"pty-req" => SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "vt100" }),
			"agent-req" => new SshRequest(feature, ReadOnlyMemory<byte>.Empty, WantReply: true),
			_ => new SshRequest(
				feature,
				new PeerDataWriter().WriteBoolean(false).WriteString("MIT-MAGIC-COOKIE-1").WriteString(new string('a', 32)).WriteUInt32(0).ToArray(),
				WantReply: true),
		};

		return await channel.SendRequestAsync(request, Token);
	}

	private async Task<bool> OpensAsync(ISshConnection connection)
	{
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();
		byte[] data = new PeerDataWriter()
			.WriteString("127.0.0.1")
			.WriteUInt32((uint)((IPEndPoint)target.LocalEndpoint).Port)
			.WriteString("127.0.0.1")
			.WriteUInt32(40000)
			.ToArray();

		try
		{
			await using ISshChannel channel = await connection.OpenChannelAsync("direct-tcpip", new SshChannelOptions { Data = data }, Token);

			return true;
		}
		catch (SshChannelOpenException refused) when (refused.FailureReason == SshChannelOpenFailureReason.AdministrativelyProhibited)
		{
			return false;
		}
	}
}
