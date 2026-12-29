// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.Experimental.Doubles;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Logging;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>ML-DSA keys (draft-sfluhrer-ssh-mldsa-08), and what holds for every draft algorithm.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MlDsaTests : IDisposable
{
	private const string NO_MLDSA = "The platform has no ML-DSA.";

	private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public MlDsaTests() => _cts.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _cts.Token;

	public void Dispose() => _cts.Dispose();

	[Fact]
	[Trait("Case", "TC-PQ-001")]
	public void DraftNames_AreNotOfferedUntilTurnedOn()
	{
		using ServiceProvider provider = Ends.Provider();
		ISshRegistry registry = Ends.Registry(provider);

		Assert.Contains("ecdsa-sha2-nistp256", registry.PublicKeyAlgorithms.Names);
		Assert.Empty(registry.PublicKeyAlgorithms.Names.Intersect(["ssh-mldsa-44", "ssh-mldsa-65", "ssh-mldsa-87", "ssh-mldsa87-p384"]));
		Assert.Empty(registry.KeyTypes.Names.Intersect(["ssh-mldsa-44", "ssh-mldsa-65", "ssh-mldsa-87", "ssh-mldsa87-p384"]));
		Assert.Empty(registry.KeyExchanges.Names.Intersect(["mlkem512-sha256", "mlkem768-sha256", "mlkem1024-sha384"]));
	}

	[Theory]
	[InlineData("ssh-mldsa-65", "curve25519-sha256")]
	[InlineData("ssh-mldsa87-p384", "curve25519-sha256")]
	[InlineData("ecdsa-sha2-nistp256", "mlkem768-sha256")]
	[Trait("Case", "TC-PQ-001")]
	public async Task PeerWithOnlyADraftName_FailsNegotiation(string hostKey, string keyExchange)
	{
		using ServiceProvider provider = Ends.Provider();
		using SshEcdsaPrivateKey key = TestKeys.Ecdsa();
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions options = new() { Registry = Ends.Registry(provider), HostKeys = [key] };
		Task<SshTransport> server = SshTransport.AcceptAsync(far, options, Token).AsTask();
		await using ScriptedPeer peer = new(near);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		await peer.ReadPacketAsync(Token);

		await peer.SendPacketAsync(KexPeer.KexInit([keyExchange], hostKey), Token);

		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		SshDisconnectedException ended = await Assert.ThrowsAnyAsync<SshDisconnectedException>(() => server);
		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, ended.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-PQ-002")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container owns what is registered.")]
	public async Task PlatformWithoutSupport_OffersNoneAndSaysSo()
	{
		RecordingLogger log = new();
		ServiceCollection services = new();
		services.AddSingleton<ISshPostQuantumPlatform>(new NoPostQuantum());
		services.AddSingleton<ILoggerFactory>(new SingleLoggerFactory(log));
		services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		services.AddSsh().ConfigureAlgorithms(algorithms => algorithms
			.AddMlDsa(Ends.OWNER)
			.AddCompositeSignatures(Ends.OWNER)
			.AddPureMlKem(Ends.OWNER));
		await using ServiceProvider provider = services.BuildServiceProvider();
		provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in provider.GetServices<IHostedService>())
		{
			await service.StartAsync(Token);
		}

		ISshRegistry registry = Ends.Registry(provider);

		string[] names = ["ssh-mldsa-44", "ssh-mldsa-65", "ssh-mldsa-87", "ssh-mldsa87-p384", "mlkem512-sha256", "mlkem768-sha256", "mlkem1024-sha384"];
		Assert.Empty(registry.PublicKeyAlgorithms.Names.Concat(registry.KeyExchanges.Names).Intersect(names));
		Assert.Empty(registry.KeyTypes.Names.Intersect(names));
		Assert.Contains("ecdsa-sha2-nistp256", registry.PublicKeyAlgorithms.Names);
		Assert.All(names, name => Assert.Contains(name, log.Text, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(44, 1312, 2420)]
	[InlineData(65, 1952, 3309)]
	[InlineData(87, 2592, 4627)]
	[Trait("Case", "TC-PQ-003")]
	public async Task Key_HasItsSizes_AndAuthenticatesBothSides(int set, int publicKey, int signature)
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		string name = $"ssh-mldsa-{set}";
		using SshMlDsaPrivateKey host = new(MLDsa.GenerateKey(Set(set)));
		using SshMlDsaPrivateKey user = new(MLDsa.GenerateKey(Set(set)));
		InMemoryCarrierConnector connector = new();
		await using LibraryServer server = await LibraryServer.StartAsync(
			connector,
			host,
			builder =>
			{
				builder.ConfigureAlgorithms(algorithms => algorithms.AddMlDsa(Ends.OWNER));
				builder.UsePublicKeyVerifier(Ends.OWNER, new OneKey(user.PublicKey.Blob));
			},
			Token);
		await using LibraryClient client = new(connector, builder => builder.ConfigureAlgorithms(algorithms => algorithms.AddMlDsa(Ends.OWNER)));

		await using ISshConnection connection = await client.ConnectAsync([new SshPublicKeyAuthenticationMethod(user)], Token);

		Assert.Equal(name, connection.Algorithms.HostKey);
		Assert.Equal(publicKey, Wire.Value(user.PublicKey.Blob, name).Length);
		ReadOnlyMemory<byte> signed = await user.SignAsync(name, "data"u8.ToArray(), Token);
		Assert.Equal(signature, Wire.Value(signed, name).Length);
	}

	[Theory]
	[InlineData(0, true)]
	[InlineData(1, false)]
	[Trait("Case", "TC-PQ-004")]
	public void SignatureWithAContext_IsRejected(int contextLength, bool accepted)
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddMlDsa(Ends.OWNER));
		using MLDsa key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
		byte[] data = "data"u8.ToArray();
		byte[] value = key.SignData(data, new byte[contextLength]);

		Assert.Equal(accepted, Verify(provider, key, data, value));
	}

	[Theory]
	[InlineData(3308, 0)]
	[InlineData(3310, 0)]
	[InlineData(3309, 1)]
	[Trait("Case", "TC-PQ-005")]
	public void SignatureOfAnotherLength_NeverReachesThePlatform(int length, int asked)
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		CountingPlatform platform = new();
		using ServiceProvider provider = Ends.Provider(
			builder => builder.ConfigureAlgorithms(algorithms => algorithms.AddMlDsa(Ends.OWNER)),
			services => services.AddSingleton<ISshPostQuantumPlatform>(platform));
		using MLDsa key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);

		Assert.False(Verify(provider, key, "data"u8.ToArray(), new byte[length]));
		Assert.Equal(asked, platform.Verifications);
	}

	[Theory]
	[InlineData(2592, 0, true)]
	[InlineData(2591, 0, false)]
	[InlineData(2593, 0, false)]
	[InlineData(2592, 1, false)]
	[Trait("Case", "TC-PQ-006")]
	public void KeyOfAnotherLength_IsMalformed(int length, int trailing, bool valid)
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddMlDsa(Ends.OWNER));
		using MLDsa key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);
		byte[] value = key.ExportMLDsaPublicKey();
		Array.Resize(ref value, length);
		byte[] blob = [.. Wire.Blob("ssh-mldsa-87", value), .. new byte[trailing]];

		Assert.True(Ends.Registry(provider).KeyTypes.TryGet("ssh-mldsa-87", out ISshKeyType? type));
		Assert.Equal(valid, type.IsValidPublicKey(blob));
	}

	[Fact]
	[Trait("Case", "TC-PQ-007")]
	public async Task KeyFile_KeepsTheSeed()
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddMlDsa(Ends.OWNER));
		byte[] seed = RandomNumberGenerator.GetBytes(32);
		using MLDsa original = MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa65, seed);
		using SshMlDsaPrivateKey key = new(MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa65, seed));

		string text = SshPrivateKeyFile.Write(key, new SshPrivateKeyWriteOptions { Unencrypted = true });
		using ISshPrivateKey read = SshPrivateKeyFile.Parse(text, Ends.Registry(provider));
		byte[] signature = (await read.SignAsync("ssh-mldsa-65", "data"u8.ToArray(), Token)).ToArray();

		PemFields fields = PemEncoding.Find(text);
		byte[] stored = Convert.FromBase64String(text[fields.Base64Data]);
		Assert.True(stored.Length < 100, $"The file holds {stored.Length} bytes, so more than the seed.");
		Assert.True(stored.AsSpan().IndexOf((byte[])[0x80, 0x20, .. seed]) >= 0, "The seed is not stored.");
		Assert.True(original.VerifyData("data"u8.ToArray(), Wire.Value(signature, "ssh-mldsa-65")));
	}

	[Fact]
	[Trait("Case", "TC-PQ-008")]
	public void HostKey_HasNoSshfpRecord()
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		using SshMlDsaPrivateKey key = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65));
		using SshEcdsaPrivateKey numbered = TestKeys.Ecdsa();

		Assert.False(SshSshfpRecordWriter.TryCreateRecords(key.PublicKey, out IReadOnlyList<SshSshfpRecord> records));
		Assert.Empty(records);
		Assert.True(SshSshfpRecordWriter.TryCreateRecords(numbered.PublicKey, out IReadOnlyList<SshSshfpRecord> others));
		Assert.NotEmpty(others);
	}

	[Theory]
	[InlineData("none", true)]
	[InlineData("signature of another set", false)]
	[InlineData("key of another set", false)]
	[InlineData("trailing signature byte", false)]
	[InlineData("trailing key byte", false)]
	[InlineData("another message", false)]
	[Trait("Case", "TC-PQ-046")]
	public async Task NamesAndForms_HaveToFit(string change, bool accepted)
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddMlDsa(Ends.OWNER));
		using SshMlDsaPrivateKey key = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65));
		byte[] data = "data"u8.ToArray();
		byte[] value = Wire.Value(await key.SignAsync("ssh-mldsa-65", data, Token), "ssh-mldsa-65");
		byte[] publicValue = Wire.Value(key.PublicKey.Blob, "ssh-mldsa-65");
		byte[] signature = Wire.Blob(change == "signature of another set" ? "ssh-mldsa-87" : "ssh-mldsa-65", value);
		byte[] blob = Wire.Blob(change == "key of another set" ? "ssh-mldsa-44" : "ssh-mldsa-65", publicValue);

		if (change == "trailing signature byte")
		{
			signature = [.. signature, 0];
		}
		else if (change == "trailing key byte")
		{
			blob = [.. blob, 0];
		}
		else if (change == "another message")
		{
			data = "other"u8.ToArray();
		}

		Assert.True(Ends.Registry(provider).PublicKeyAlgorithms.TryGet("ssh-mldsa-65", out ISshPublicKeyAlgorithm? algorithm));
		Assert.Equal(accepted, algorithm.Verify(new SshPublicKey { KeyType = "ssh-mldsa-65", Blob = blob }, data, signature));
	}

	[Fact]
	[Trait("Case", "TC-PQ-046")]
	public async Task Key_SignsUnderItsOwnNameOnly()
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		using SshMlDsaPrivateKey key = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65));

		SshKeyException refused = await Assert.ThrowsAsync<SshKeyException>(async () => await key.SignAsync("ssh-mldsa-87", "data"u8.ToArray(), Token));

		Assert.Equal(SshKeyFailure.AlgorithmNotSupported, refused.Failure);
	}

	[Theory]
	[InlineData("none")]
	[InlineData("public key of another seed")]
	[InlineData("short seed")]
	[InlineData("no seed")]
	[Trait("Case", "TC-PQ-047")]
	public void AgentForm_HasToHoldTheSeedOfItsPublicKey(string change)
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddMlDsa(Ends.OWNER));
		using SshMlDsaPrivateKey key = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65));
		using SshMlDsaPrivateKey other = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65));
		PeerDataReader fields = new(key.ExportAgentPrivateKey());
		byte[] publicValue = fields.ReadString().ToArray();
		byte[] seed = fields.ReadString().ToArray();
		Assert.Equal(32, seed.Length);
		byte[] data = change switch
		{
			"public key of another seed" => [.. Wire.String(Wire.Value(other.PublicKey.Blob, "ssh-mldsa-65")), .. Wire.String(seed)],
			"short seed" => [.. Wire.String(publicValue), .. Wire.String(seed.AsSpan(1))],
			"no seed" => Wire.String(publicValue),
			_ => [.. Wire.String(publicValue), .. Wire.String(seed)],
		};
		Assert.True(Ends.Registry(provider).KeyTypes.TryGet("ssh-mldsa-65", out ISshKeyType? type));

		if (change == "none")
		{
			using ISshPrivateKey read = type.ImportAgentPrivateKey(data, out int bytesRead);

			Assert.Equal(data.Length, bytesRead);
			Assert.Equal(key.PublicKey.Blob.ToArray(), read.PublicKey.Blob.ToArray());
		}
		else
		{
			SshKeyException refused = Assert.Throws<SshKeyException>(() => type.ImportAgentPrivateKey(data, out _));

			Assert.Equal(SshKeyFailure.Malformed, refused.Failure);
		}
	}

	[Fact]
	[Trait("Case", "TC-PQ-047")]
	public void KeyWithoutItsSeed_IsNotGivenToAnAgent()
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		using MLDsa made = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
		using SshMlDsaPrivateKey key = new(MLDsa.ImportMLDsaPrivateKey(MLDsaAlgorithm.MLDsa65, made.ExportMLDsaPrivateKey()));

		SshKeyException refused = Assert.Throws<SshKeyException>(() => key.ExportAgentPrivateKey());

		Assert.Equal(SshKeyFailure.Unsupported, refused.Failure);
	}

	[Fact]
	[Trait("Case", "TC-PQ-048")]
	public async Task PlatformRegisteredAfterTheCall_FailsTheStart()
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(algorithms => algorithms.AddMlDsa(Ends.OWNER).AddCompositeSignatures(Ends.OWNER).AddPureMlKem(Ends.OWNER));
		services.AddSingleton<ISshPostQuantumPlatform>(new NoPostQuantum());
		await using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failed = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("ssh-mldsa-65", failed.Message, StringComparison.Ordinal);
		Assert.Contains("ssh-mldsa87-p384", failed.Message, StringComparison.Ordinal);
		Assert.Contains("mlkem768-sha256", failed.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("ssh-mldsa-65")]
	[InlineData("ssh-mldsa87-p384")]
	[Trait("Case", "TC-PQ-048")]
	public async Task PlatformThatLosesSupport_VerifiesNothing(string name)
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		SwitchedPlatform platform = new();
		using ServiceProvider provider = Ends.Provider(
			builder => builder.ConfigureAlgorithms(algorithms => algorithms.AddMlDsa(Ends.OWNER).AddCompositeSignatures(Ends.OWNER)),
			services => services.AddSingleton<ISshPostQuantumPlatform>(platform));
		using ISshPrivateKey key = name == "ssh-mldsa-65" ? new SshMlDsaPrivateKey(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65)) : SshCompositePrivateKey.Generate();
		byte[] data = "data"u8.ToArray();
		ReadOnlyMemory<byte> signature = await key.SignAsync(name, data, Token);
		Assert.True(Ends.Registry(provider).PublicKeyAlgorithms.TryGet(name, out ISshPublicKeyAlgorithm? algorithm));
		Assert.True(algorithm.Verify(key.PublicKey, data, signature.Span));

		platform.Supported = false;

		Assert.False(algorithm.Verify(key.PublicKey, data, signature.Span));
	}

	private static MLDsaAlgorithm Set(int set) => set switch
	{
		44 => MLDsaAlgorithm.MLDsa44,
		65 => MLDsaAlgorithm.MLDsa65,
		_ => MLDsaAlgorithm.MLDsa87,
	};

	private static bool Verify(ServiceProvider provider, MLDsa key, byte[] data, byte[] value)
	{
		Assert.True(Ends.Registry(provider).PublicKeyAlgorithms.TryGet("ssh-mldsa-65", out ISshPublicKeyAlgorithm? algorithm));
		SshPublicKey publicKey = new() { KeyType = "ssh-mldsa-65", Blob = Wire.Blob("ssh-mldsa-65", key.ExportMLDsaPublicKey()) };

		return algorithm.Verify(publicKey, data, Wire.Blob("ssh-mldsa-65", value));
	}

	private sealed class SingleLoggerFactory(ILogger logger) : ILoggerFactory
	{
		public ILogger CreateLogger(string categoryName) => logger;

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public void Dispose()
		{
		}
	}
}
