// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.Experimental.Doubles;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.TestKit.InMemory;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

#pragma warning disable GBSSH003 // Delayed compression is one of the ways past the profile that are tried.
#pragma warning disable GBSSH004 // The draft name of AES-GCM is one of what the profile has to refuse.
#pragma warning disable GBSSH010 // The server order preference is one of the ways past the profile that are tried.

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>Ways round the CNSA 2.0 profile.</summary>
public sealed partial class Cnsa2Tests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-037")]
	public void AddedAlgorithms_AreNotOffered_AndStopTheStart(bool profileFirst)
	{
		using ServiceProvider provider = Around(profileFirst, static algorithms => algorithms
			.AddPureMlKem(Ends.OWNER)
			.AddMlDsa(Ends.OWNER)
			.AddCompositeSignatures(Ends.OWNER)
			.AddCipher(Ends.OWNER, SshAesGcmCipher.Aes256)
			.AddMac(Ends.OWNER, new NamedMac("mac@example.com"))
			.AddCompression(Ends.OWNER, SshZlibCompression.Zlib)
			.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.KeyExchange, _ => ["ecdh-sha2-nistp256", "mlkem768-sha256", KEX])
			.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.HostKey, _ => ["ecdsa-sha2-nistp256", "ssh-mldsa-44", HOST_KEY])
			.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.Cipher, _ => ["aes128-ctr", "aes256-gcm", AEAD]));

		AssertOnlyTheSet(Ends.Registry(provider));
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		foreach (string name in (string[])["mlkem768-sha256", "mlkem512-sha256", "ssh-mldsa-44", "ssh-mldsa-65", "ssh-mldsa87-p384", "aes256-gcm", "mac@example.com", "zlib"])
		{
			Assert.Contains($"'{name}'", failure.Message, StringComparison.Ordinal);
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-037")]
	public void OwnImplementationUnderANameOfTheProfile_IsNotOffered(bool profileFirst)
	{
		NamedKeyExchange keyExchange = new(KEX);
		TakingEverySignature algorithm = new(HOST_KEY);
		TakingEveryKey keyType = new(HOST_KEY);
		NamedCipher cipher = new(AEAD);
		NamedCompression compression = new("none");
		using ServiceProvider provider = Around(profileFirst, algorithms => algorithms
			.RemoveKeyExchange(Ends.OWNER, KEX)
			.AddKeyExchange(Ends.OWNER, keyExchange)
			.RemovePublicKeyAlgorithm(Ends.OWNER, HOST_KEY)
			.AddPublicKeyAlgorithm(Ends.OWNER, algorithm)
			.RemoveKeyType(Ends.OWNER, HOST_KEY)
			.AddKeyType(Ends.OWNER, keyType)
			.RemoveCipher(Ends.OWNER, AEAD)
			.AddCipher(Ends.OWNER, cipher)
			.RemoveCompression(Ends.OWNER, "none")
			.AddCompression(Ends.OWNER, compression));

		ISshRegistry registry = Ends.Registry(provider);

		Assert.DoesNotContain(keyExchange, registry.KeyExchanges);
		Assert.DoesNotContain(algorithm, registry.PublicKeyAlgorithms);
		Assert.DoesNotContain(keyType, registry.KeyTypes);
		Assert.DoesNotContain(cipher, registry.Ciphers);
		Assert.DoesNotContain(compression, registry.Compressions);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());
		Assert.Contains("The profile 'CNSA 2.0' does not allow it.", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-EXT-037")]
	public void RegistryOfARunningHost_TakesNothingIn()
	{
		using ServiceProvider plain = Ends.Provider();
		using ServiceProvider provider = Profile();
		ISshRegistry others = Ends.Registry(plain);
		ISshRegistry registry = Ends.Registry(provider);
		Assert.True(others.KeyExchanges.TryGet("ecdh-sha2-nistp256", out ISshKeyExchangeAlgorithm? classical));
		Assert.True(others.Ciphers.TryGet("aes128-ctr", out ISshCipherAlgorithm? counter));

		Assert.Throws<InvalidOperationException>(() => registry.KeyExchanges.Add(classical));
		Assert.Throws<InvalidOperationException>(() => registry.Ciphers.Insert(0, counter));
		Assert.Throws<InvalidOperationException>(() => registry.PublicKeyAlgorithms.Add(new TakingEverySignature("any@example.com")));
		AssertOnlyTheSet(registry);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-037")]
	public void RestrictionThatAllowsAll_WidensNothing(bool profileFirst)
	{
		using ServiceProvider provider = Around(profileFirst, static algorithms => algorithms.AddRestriction(Ends.OWNER, new AllowingAll()));

		ISshRegistry registry = Ends.Registry(provider);
		provider.GetRequiredService<IStartupValidator>().Validate();

		AssertOnlyTheSet(registry);
		Assert.False(registry.Restriction!.AllowsUnknownHostKeys);
		Assert.False(registry.Restriction.AllowsCipherChange);
		Assert.False(registry.Restriction.AllowsAuthenticationMethod("none"));
	}

	[Theory]
	[InlineData("publickey", true)]
	[InlineData("password", true)]
	[InlineData("none", false)]
	[InlineData("hostbased", false)]
	[InlineData("keyboard-interactive", false)]
	[InlineData("publickey-kem", false)]
	[InlineData("gssapi-with-mic", false)]
	[InlineData("gssapi-keyex", false)]
	[InlineData("PublicKey", false)]
	[InlineData("", false)]
	[Trait("Case", "TC-EXT-025")]
	public void OnlyTwoMethods_AreAllowed(string method, bool allowed)
	{
		using ServiceProvider provider = Profile();

		Assert.Equal(allowed, Ends.Registry(provider).Restriction!.AllowsAuthenticationMethod(method));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-038")]
	public async Task ServerOrderAndAPeerThatPrefersOtherNames_ChooseTheSet(bool profileIsClient)
	{
		using ServiceProvider profile = Ends.Provider(static builder => builder
			.UseCnsa2Profile(Ends.OWNER)
			.ConfigureTransport(static transport => transport.AddExtension(Ends.OWNER, new ServerAlwaysDecides())));
		using ServiceProvider other = Ends.Provider(static builder => builder
			.ConfigureTransport(static transport => transport.AddExtension(Ends.OWNER, new ServerAlwaysDecides()))
			.ConfigureAlgorithms(static algorithms => algorithms
				.AddPureMlKem(Ends.OWNER)
				.AddMlDsa(Ends.OWNER)
				.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.KeyExchange, _ => ["ecdh-sha2-nistp256", "mlkem768-sha256"])
				.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.HostKey, _ => ["ssh-mldsa-44"])
				.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.Cipher, _ => ["aes128-ctr", PRIVATE_GCM, AEAD])));
		using SshMlDsaPrivateKey hostKey = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		(ISshRegistry client, ISshRegistry server) = profileIsClient
			? (Ends.Registry(profile), Ends.Registry(other))
			: (Ends.Registry(other), Ends.Registry(profile));

		(SshTransport near, SshTransport far) = await Ends.ConnectAsync(client, server, hostKey, Token);
		await using SshTransport first = near;
		await using SshTransport second = far;

		SshNegotiatedAlgorithms chosen = near.Algorithms!;
		Assert.Equal((KEX, HOST_KEY), (chosen.KeyExchange, chosen.HostKey));
		Assert.Contains(chosen.CipherClientToServer, (string[])[AEAD, PRIVATE_GCM]);
		Assert.Contains(chosen.CipherServerToClient, (string[])[AEAD, PRIVATE_GCM]);
		Assert.Equal(("none", "none"), (chosen.CompressionClientToServer, chosen.CompressionServerToClient));
	}

	[Fact]
	[Trait("Case", "TC-EXT-039")]
	public async Task Server_RefusesEveryOtherMethod_BeforeAnyOfThemRuns()
	{
		ConcurrentQueue<string> asked = new();
		string[] others = ["keyboard-interactive", "hostbased", "publickey-kem"];
		using SshMlDsaPrivateKey hostKey = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		using SshEcdsaPrivateKey userKey = TestKeys.Ecdsa384();
		InMemoryCarrierConnector connector = new();
		await using LibraryServer server = await LibraryServer.StartAsync(
			connector,
			hostKey,
			builder =>
			{
				builder.UseCnsa2Profile(Ends.OWNER);
				builder.UseAuthenticationPolicy(Ends.OWNER, new AnyOf([.. others, "publickey"]));
				builder.UsePublicKeyVerifier(Ends.OWNER, new TakingEveryUserKey(asked));

				// Two of them are names of the libraries, whose own methods go first.
				foreach (string name in others)
				{
					builder.RemoveAuthenticationMethod(Ends.OWNER, name);
					builder.AddAuthenticationMethod(Ends.OWNER, new TakingEveryone(name, asked));
				}
			},
			Token);
		using ServiceProvider plain = Ends.With(static algorithms => algorithms.AddPureMlKem(Ends.OWNER).AddMlDsa(Ends.OWNER));
		SshClientTransportOptions options = new() { Registry = Ends.Registry(plain), HostName = Wire.HOST, HostKeyVerifier = new TrustingVerifier() };
		ISshCarrier carrier = await connector.ConnectAsync(new DnsEndPoint(Wire.HOST, 22), Token);
		await using SshTransport client = await SshTransport.ConnectAsync(carrier, options, Token);
		await client.RequestServiceAsync("ssh-userauth", Token);
		byte[] ecdsaQuery = new PeerDataWriter()
			.WriteBoolean(false)
			.WriteString("ecdsa-sha2-nistp384")
			.WriteString(userKey.PublicKey.Blob.ToArray())
			.ToArray();

		foreach ((string method, byte[] fields) in new (string, byte[])[]
		{
			("none", []),
			("keyboard-interactive", []),
			("hostbased", []),
			("publickey-kem", []),
			("publickey", ecdsaQuery),
		})
		{
			await client.SendAsync(
				SshAuthenticationMessages.Request(new SshAuthenticationRequest
				{
					UserName = Ends.USER,
					ServiceName = "ssh-connection",
					MethodName = method,
					MethodFields = fields,
				}),
				Token);

			SshAuthenticationFailure failure = SshAuthenticationMessages.ParseFailure(await client.ReceiveAsync(Token));

			Assert.Equal(["publickey"], failure.Methods);
			Assert.False(failure.PartialSuccess);
		}

		Assert.Empty(asked);
	}

	[Fact]
	[Trait("Case", "TC-EXT-040")]
	public async Task PeerThatDropsTheCipherInUse_EndsTheConnectionAtTheNextExchange()
	{
		using ServiceProvider profile = Profile(AeadFirst);
		using ServiceProvider other = Ends.With(static algorithms => algorithms.AddPureMlKem(Ends.OWNER).AddMlDsa(Ends.OWNER));
		using SshMlDsaPrivateKey hostKey = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		ISshRegistry changing = Ends.Registry(other);
		(SshTransport near, SshTransport far) = await Ends.ConnectAsync(Ends.Registry(profile), changing, hostKey, Token);
		Task requesting = near.RequestServiceAsync("ssh-userauth", Token).AsTask();
		await far.AcceptServiceAsync(Token);
		await requesting;
		await using SshConnection asking = SshConnection.Start(near, new SshConnectionOptions { UserName = Ends.USER });
		await using SshConnection answering = SshConnection.Start(far, new SshConnectionOptions { UserName = Ends.USER });
		Assert.Equal(AEAD, asking.Algorithms.CipherClientToServer);

		Assert.True(changing.Ciphers.Remove(AEAD));
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(async () =>
		{
			await answering.RequestKeyExchangeAsync(Token);
			await asking.SendGlobalRequestAsync(new SshRequest("ping@example.com", default, WantReply: true), Token);
		});

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, ended.Disconnect?.Reason);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-EXT-037")]
	public async Task DelayedCompression_BringsNoOtherMethod(bool profiled)
	{
		using SshMlDsaPrivateKey hostKey = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		InMemoryCarrierConnector connector = new();
		void Configure(ISshBuilder builder)
		{
			builder.ConfigureTransport(static transport => transport.AddExtension(Ends.OWNER, new SshDelayCompression(["zlib"], ["zlib"])));

			if (profiled)
			{
				builder.UseCnsa2Profile(Ends.OWNER);
			}
			else
			{
				// The same extension connects where zlib is registered, so only the profile stands in the way.
				builder.ConfigureAlgorithms(static algorithms => algorithms
					.AddPureMlKem(Ends.OWNER)
					.AddMlDsa(Ends.OWNER)
					.AddCompression(Ends.OWNER, SshZlibCompression.Zlib));
			}
		}

		await using LibraryServer server = await LibraryServer.StartAsync(
			connector,
			hostKey,
			builder =>
			{
				Configure(builder);
				builder.UsePasswordVerifier(Ends.OWNER, new OnePassword());
			},
			Token);
		await using LibraryClient client = new(connector, Configure);

		async Task UseAsync()
		{
			await using ISshConnection connection = await client.ConnectAsync([Password()], Token);
			await connection.SendGlobalRequestAsync(new SshRequest("ping@example.com", default, WantReply: true), Token);
		}

		if (!profiled)
		{
			await UseAsync();

			return;
		}

		SshDisconnectedException ended = await Assert.ThrowsAnyAsync<SshDisconnectedException>(UseAsync);
		Assert.Equal(SshDisconnectReason.CompressionError, ended.Disconnect?.Reason);
	}

	// The profile's verb before or after what an application adds.
	private static ServiceProvider Around(bool profileFirst, Action<ISshAlgorithmsBuilder> others) => Ends.Provider(builder =>
	{
		if (profileFirst)
		{
			builder.UseCnsa2Profile(Ends.OWNER);
		}

		builder.ConfigureAlgorithms(others);

		if (!profileFirst)
		{
			builder.UseCnsa2Profile(Ends.OWNER);
		}
	});

	private static void AssertOnlyTheSet(ISshRegistry registry)
	{
		Assert.Equal([KEX], registry.KeyExchanges.Names);
		Assert.Equal([HOST_KEY], registry.PublicKeyAlgorithms.Names);
		Assert.Equal([AEAD, PRIVATE_GCM], registry.Ciphers.Names.Order(StringComparer.Ordinal));
		Assert.Empty(registry.Macs);
		Assert.Equal(["none"], registry.Compressions.Names);
		Assert.Equal([HOST_KEY], registry.KeyTypes.Names);
	}
}
