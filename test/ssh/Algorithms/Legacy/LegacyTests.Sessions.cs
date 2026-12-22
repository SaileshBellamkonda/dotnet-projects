// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.Legacy.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Legacy;

public sealed partial class LegacyTests
{
	[Fact]
	[Trait("Case", "TC-LEGACY-006")]
	public async Task PeerWithOnlyNoMac_GetsAKeyExchangeFailure()
	{
		using ServiceProvider provider = LegacyHost.Everything();
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions options = new() { Registry = LegacyHost.Registry(provider), HostKeys = [hostKey] };
		Task<SshTransport> accepting = SshTransport.AcceptAsync(far, options, Token).AsTask();
		await using ScriptedPeer peer = new(near);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		await peer.ReadPacketAsync(Token);

		await peer.SendPacketAsync(KexInit(cipher: "aes128-ctr", mac: "none"), Token);

		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		SshNegotiationException failure = await Assert.ThrowsAsync<SshNegotiationException>(() => accepting);
		Assert.Equal(SshAlgorithmCategory.Mac, failure.Category);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-LEGACY-007")]
	[Trait("Category", "Pending")]
	public async Task WithoutServerSigAlgs_SshRsaIsTheFallbackOfTheLegacyPackageOnly(bool legacy)
	{
		using ServiceProvider provider = LegacyHost.Create();
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		using RsaTestSigner signer = new();
		InMemoryCarrierConnector connector = new();
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient().ConfigureTransport(transport => transport.UseCarrierConnector(LegacyHost.OWNER, connector));

		if (legacy)
		{
			builder.ConfigureAlgorithms(static scope => scope.AddLegacyAlgorithms(LegacyHost.OWNER));
		}

		await using ServiceProvider clients = services.BuildServiceProvider();
		await using RsaOnlyServer server = new();
		Task<ISshConnection> connecting = clients.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example.test",
				UserName = "alice",
				HostTrust = new SshHostTrust { Verifier = new TrustingVerifier() },
				Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(signer)] },
			},
			Token).AsTask();
		Task serving = server.ServeAsync(await connector.AcceptAsync(Token), LegacyHost.Registry(provider), hostKey, Token);

		if (legacy)
		{
			await using ISshConnection connection = await connecting;
			await serving;
			Assert.StartsWith("rsa-sha2-", server.Asked.First(), StringComparison.Ordinal);
			Assert.Equal("ssh-rsa", server.Asked.Last());
		}
		else
		{
			await Assert.ThrowsAsync<SshAuthenticationException>(() => connecting);
			Assert.NotEmpty(server.Asked);
			Assert.DoesNotContain("ssh-rsa", server.Asked);
		}
	}

	[Fact]
	[Trait("Case", "TC-LEGACY-011")]
	[Trait("Category", "Pending")]
	public async Task Agent_AddsADsaKey_AndSignsWithIt()
	{
		using DSA dsa = DSA.Create(1024);
		DSAParameters values = dsa.ExportParameters(includePrivateParameters: true);
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-dss")
			.WriteMpint(Number(values.P!))
			.WriteMpint(Number(values.Q!))
			.WriteMpint(Number(values.G!))
			.WriteMpint(Number(values.Y!))
			.ToArray();
		PeerDataWriter add = new PeerDataWriter()
			.WriteString("ssh-dss")
			.WriteMpint(Number(values.P!))
			.WriteMpint(Number(values.Q!))
			.WriteMpint(Number(values.G!))
			.WriteMpint(Number(values.Y!))
			.WriteMpint(Number(values.X!))
			.WriteString("dsa");
		byte[] data = RandomNumberGenerator.GetBytes(64);
		using ServiceProvider provider = LegacyHost.Create();
		await using AgentPipe agent = new(LegacyHost.Registry(provider));

		(byte added, _) = await agent.RequestAsync(AgentPipe.ADD_IDENTITY, add, Token);
		(byte answered, byte[] response) = await agent.RequestAsync(AgentPipe.SIGN_REQUEST, SignRequest(blob, data), Token);

		Assert.Equal(AgentPipe.SUCCESS, added);
		Assert.Equal(AgentPipe.SIGN_RESPONSE, answered);
		PeerDataReader signature = new(new PeerDataReader(response).ReadString());
		Assert.Equal("ssh-dss", signature.ReadText());
		Assert.True(dsa.VerifyData(data, signature.ReadString().ToArray(), HashAlgorithmName.SHA1, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
	}

	[Fact]
	[Trait("Case", "TC-LEGACY-012")]
	[Trait("Category", "Pending")]
	public async Task Agent_SignsAnRsaRequestWithoutAFlag_WithSshRsa()
	{
		using RSA rsa = RSA.Create(3072);
		RSAParameters values = rsa.ExportParameters(includePrivateParameters: true);
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteMpint(Number(values.Exponent!))
			.WriteMpint(Number(values.Modulus!))
			.ToArray();
		PeerDataWriter add = new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteMpint(Number(values.Modulus!))
			.WriteMpint(Number(values.Exponent!))
			.WriteMpint(Number(values.D!))
			.WriteMpint(Number(values.InverseQ!))
			.WriteMpint(Number(values.P!))
			.WriteMpint(Number(values.Q!))
			.WriteString("rsa");
		byte[] data = RandomNumberGenerator.GetBytes(64);
		using ServiceProvider provider = LegacyHost.Create();
		await using AgentPipe agent = new(LegacyHost.Registry(provider));
		(byte added, _) = await agent.RequestAsync(AgentPipe.ADD_IDENTITY, add, Token);

		(byte answered, byte[] response) = await agent.RequestAsync(AgentPipe.SIGN_REQUEST, SignRequest(blob, data), Token);

		Assert.Equal(AgentPipe.SUCCESS, added);
		Assert.Equal(AgentPipe.SIGN_RESPONSE, answered);
		PeerDataReader signature = new(new PeerDataReader(response).ReadString());
		Assert.Equal("ssh-rsa", signature.ReadText());
		Assert.True(rsa.VerifyData(data, signature.ReadString().ToArray(), HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1));
	}

	private static PeerDataWriter SignRequest(byte[] blob, byte[] data) => new PeerDataWriter().WriteString(blob).WriteString(data).WriteUInt32(0);

	private static byte[] KexInit(string cipher, string mac) => new PeerDataWriter()
		.WriteByte(SshMessageNumbers.KEXINIT)
		.WriteRaw(new byte[16])
		.WriteNameList("ecdh-sha2-nistp256")
		.WriteNameList("ecdsa-sha2-nistp256")
		.WriteNameList(cipher)
		.WriteNameList(cipher)
		.WriteNameList(mac)
		.WriteNameList(mac)
		.WriteNameList("none")
		.WriteNameList("none")
		.WriteNameList()
		.WriteNameList()
		.WriteBoolean(false)
		.WriteUInt32(0)
		.ToArray();

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
