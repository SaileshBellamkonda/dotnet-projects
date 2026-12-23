// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Signers.Pkcs11.Doubles;

namespace GoldBull.Ssh.Signers.Pkcs11;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Pkcs11Tests : IDisposable
{
	private const string LABEL = "test key";
	private const string OTHER_MODULE = "/opt/other/pkcs11.so";

	/// <summary>Names the software token's module. The token cases are skipped without it.</summary>
	private const string MODULE_VARIABLE = "SSH_PKCS11_TESTS_MODULE";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ModuleDouble _module = new();

	public Pkcs11Tests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-SIGNER-003")]
	public async Task AlgorithmTheKeyCannotSign_FailsWithoutUsingTheKey()
	{
		_module.AddEcdsa(LABEL);
		PinDouble pin = new();
		using SshPkcs11Signer signer = await OpenAsync(pin);

		SshKeyException failure = await SignFailsAsync(signer, "rsa-sha2-256");

		Assert.Equal(SshKeyFailure.AlgorithmNotSupported, failure.Failure);
		Assert.Equal(0, _module.Signs);
		Assert.Empty(pin.Given);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-010")]
	public async Task OnlyTheConfiguredModule_IsLoaded()
	{
		// The key's label and the server's banner both name another module.
		ECDsa key = _module.AddEcdsa(OTHER_MODULE);
		using SshPkcs11Signer signer = await SshPkcs11Signer.OpenAsync(Options(new PinDouble(), OTHER_MODULE), Token);
		await using SignerHost host = await SignerHost.StartAsync($"load {OTHER_MODULE}", [ModuleDouble.PublicKeyOf(key)], Token);

		await using ISshConnection connection = await host.ConnectAsync(signer, Token);

		Assert.Equal([ModuleDouble.PATH], _module.Loaded);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SIGNER-011")]
	public async Task ModuleThatCannotBeLoaded_IsAModuleErrorThatNamesThePath(bool fileExists)
	{
		string path = Path.Combine(Path.GetTempPath(), $"pkcs11-{Guid.NewGuid():N}.so");

		if (fileExists)
		{
			await File.WriteAllTextAsync(path, "not a library", Token);
		}

		try
		{
			SshPkcs11SignerOptions options = new() { ModulePath = path, KeyLabel = LABEL, PinProvider = new PinDouble() };

			SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(async () => await SshPkcs11Signer.OpenAsync(options, Token));

			Assert.Equal(SshKeyFailure.DeviceUnavailable, failure.Failure);
			Assert.Contains(path, failure.Message, StringComparison.Ordinal);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-012")]
	public async Task Pin_ComesFromTheCallback_IsNotLogged_AndIsCleared()
	{
		ECDsa key = _module.AddEcdsa(LABEL);
		PinDouble pin = new();
		using SshPkcs11Signer signer = await OpenAsync(pin);
		await using SignerHost host = await SignerHost.StartAsync(Token, ModuleDouble.PublicKeyOf(key));

		await using ISshConnection connection = await host.ConnectAsync(signer, Token);

		char[] given = Assert.Single(pin.Given);
		Assert.All(given, part => Assert.Equal('\0', part));
		Assert.Equal(System.Text.Encoding.UTF8.GetBytes(ModuleDouble.PIN), Assert.Single(_module.Logins));
		Assert.NotEmpty(host.Log.Entries);
		Assert.DoesNotContain(host.Log.Entries, entry => entry.Contains(ModuleDouble.PIN, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-013")]
	public async Task WrongPin_IsItsOwnError_AndIsTriedOnce()
	{
		_module.AddEcdsa(LABEL);
		PinDouble pin = new("000000");
		using SshPkcs11Signer signer = await OpenAsync(pin);

		SshKeyException failure = await SignFailsAsync(signer, "ecdsa-sha2-nistp256");

		Assert.Equal(SshKeyFailure.WrongPin, failure.Failure);
		Assert.True(
			failure.Message.Contains(LABEL, StringComparison.Ordinal) || failure.Message.Contains(ModuleDouble.PATH, StringComparison.Ordinal),
			failure.Message);
		Assert.Single(_module.Logins);
		Assert.Single(pin.Given);
		Assert.Equal(0, _module.Signs);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-014")]
	public async Task RemovedToken_IsItsOwnError_AndThePinIsAskedAgain()
	{
		_module.AddEcdsa(LABEL);
		PinDouble pin = new();
		using SshPkcs11Signer signer = await OpenAsync(pin);
		_module.Removed = true;

		SshKeyException failure = await SignFailsAsync(signer, "ecdsa-sha2-nistp256");
		_module.Removed = false;
		ReadOnlyMemory<byte> signature = await signer.SignAsync("ecdsa-sha2-nistp256", new byte[32], Token);

		Assert.Equal(SshKeyFailure.DeviceRemoved, failure.Failure);
		Assert.False(signature.IsEmpty);
		Assert.Equal(2, pin.Given.Count);
		Assert.Equal(2, _module.Logins.Count);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-015")]
	public async Task LabelWithoutAKey_IsAMissingKey()
	{
		_module.AddEcdsa(LABEL);

		SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(
			async () => await SshPkcs11Signer.OpenAsync(Options(new PinDouble(), "absent key"), Token));

		Assert.Equal(SshKeyFailure.KeyNotFound, failure.Failure);
		Assert.Contains("absent key", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-016")]
	public async Task ConcurrentSignatures_UseTheSessionOneAtATime()
	{
		_module.AddEcdsa(LABEL);
		using SshPkcs11Signer signer = await OpenAsync(new PinDouble());

		ReadOnlyMemory<byte>[] signatures = await Task.WhenAll(Enumerable.Range(0, 20)
			.Select(_ => Task.Run(async () => await signer.SignAsync("ecdsa-sha2-nistp256", new byte[32], Token), Token)));

		Assert.All(signatures, signature => Assert.False(signature.IsEmpty));
		Assert.False(_module.Overlapped);
		Assert.Equal(20, _module.Signs);
		Assert.Single(_module.Logins);
	}

	[Theory]
	[InlineData(256)]
	[InlineData(384)]
	[InlineData(521)]
	[Trait("Case", "TC-SIGNER-017")]
	public async Task EcdsaSignature_IsWrittenAsTwoMinimalMpints(int bits)
	{
		ECCurve curve = bits switch { 256 => ECCurve.NamedCurves.nistP256, 384 => ECCurve.NamedCurves.nistP384, _ => ECCurve.NamedCurves.nistP521 };
		HashAlgorithmName hash = bits switch { 256 => HashAlgorithmName.SHA256, 384 => HashAlgorithmName.SHA384, _ => HashAlgorithmName.SHA512 };
		string algorithm = $"ecdsa-sha2-nistp{bits}";
		ECDsa key = _module.AddEcdsa(LABEL, curve);
		_module.AwkwardSignature = true;
		using SshPkcs11Signer signer = await OpenAsync(new PinDouble());
		byte[] data = RandomNumberGenerator.GetBytes(64);

		ReadOnlyMemory<byte> signature = await signer.SignAsync(algorithm, data, Token);

		PeerDataReader blob = new(signature);
		Assert.Equal(algorithm, blob.ReadText());
		PeerDataReader integers = new(blob.ReadString());
		int width = (bits + 7) / 8;
		byte[] pair = new byte[width * 2];

		for (int half = 0; half < 2; half++)
		{
			ReadOnlySpan<byte> value = integers.ReadString().Span;
			Assert.True(value[0] < 0x80, "A negative mpint.");
			Assert.False(value[0] == 0 && value[1] < 0x80, "A leading byte that is not needed.");
			ReadOnlySpan<byte> magnitude = value.TrimStart((byte)0);
			magnitude.CopyTo(pair.AsSpan((half * width) + width - magnitude.Length));
		}

		Assert.Equal(0, integers.Remaining);
		Assert.Equal(0, blob.Remaining);
		Assert.True(key.VerifyData(data, pair, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-018")]
	public async Task SignatureOfAnOddLength_Fails_AndNothingIsSent()
	{
		ECDsa key = _module.AddEcdsa(LABEL);
		_module.OddSignature = true;
		using SshPkcs11Signer signer = await OpenAsync(new PinDouble());

		SshKeyException failure = await SignFailsAsync(signer, "ecdsa-sha2-nistp256");

		Assert.Equal(SshKeyFailure.Malformed, failure.Failure);
		SignerHost host = await SignerHost.StartAsync(Token, ModuleDouble.PublicKeyOf(key));
		Task<ISshConnection> connecting;

		await using (host)
		{
			connecting = host.ConnectAsync(signer, Token);
			await ((Task)connecting).ContinueWith(static _ => { }, TaskScheduler.Default);
		}

		Assert.True(connecting.IsFaulted);
		Assert.DoesNotContain(host.Attempts, attempt => !attempt.IsQuery);
	}

	[Theory]
	[InlineData("SSH_PKCS11_TESTS_RSA_KEY")]
	[InlineData("SSH_PKCS11_TESTS_ECDSA_KEY")]
	[Trait("Case", "TC-SIGNER-019")]
	public async Task SoftwareToken_Authenticates(string labelVariable)
	{
		string? module = Environment.GetEnvironmentVariable(MODULE_VARIABLE);
		Assert.SkipWhen(string.IsNullOrEmpty(module), $"No PKCS#11 module: {MODULE_VARIABLE} is not set.");
		SshPkcs11SignerOptions options = new()
		{
			ModulePath = module!,
			TokenLabel = Environment.GetEnvironmentVariable("SSH_PKCS11_TESTS_TOKEN"),
			KeyLabel = Required(labelVariable),
			PinProvider = new PinDouble(Required("SSH_PKCS11_TESTS_PIN")),
		};
		using SshPkcs11Signer signer = await SshPkcs11Signer.OpenAsync(options, Token);
		await using SignerHost host = await SignerHost.StartAsync(Token, signer.PublicKey);

		await using ISshConnection connection = await host.ConnectAsync(signer, Token);

		Assert.Contains(host.Attempts, attempt => !attempt.IsQuery);
	}

	// A few wrong tries lock a token, so a PIN it refused is not sent to it again.
	[Fact]
	[Trait("Case", "TC-SIGNER-025")]
	public async Task RefusedPin_IsNotSentAgain_AndAnotherStillIs()
	{
		_module.AddEcdsa(LABEL);
		ChangingPin pin = new("000000", "000000", ModuleDouble.PIN);
		using SshPkcs11Signer signer = await SshPkcs11Signer.OpenAsync(
			new SshPkcs11SignerOptions { ModulePath = ModuleDouble.PATH, KeyLabel = LABEL, PinProvider = pin, ModuleLoader = _module },
			Token);

		Assert.Equal(SshKeyFailure.WrongPin, (await SignFailsAsync(signer, "ecdsa-sha2-nistp256")).Failure);
		Assert.Equal(SshKeyFailure.WrongPin, (await SignFailsAsync(signer, "ecdsa-sha2-nistp256")).Failure);
		Assert.Single(_module.Logins);
		ReadOnlyMemory<byte> signature = await signer.SignAsync("ecdsa-sha2-nistp256", new byte[32], Token);

		Assert.False(signature.IsEmpty);
		Assert.Equal(2, _module.Logins.Count);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-026")]
	public async Task NoPin_FailsWithoutALogin()
	{
		_module.AddEcdsa(LABEL);
		using SshPkcs11Signer signer = await SshPkcs11Signer.OpenAsync(
			new SshPkcs11SignerOptions { ModulePath = ModuleDouble.PATH, KeyLabel = LABEL, PinProvider = new ChangingPin([null]), ModuleLoader = _module },
			Token);

		SshKeyException failure = await SignFailsAsync(signer, "ecdsa-sha2-nistp256");

		Assert.Equal(SshKeyFailure.Passphrase, failure.Failure);
		Assert.Empty(_module.Logins);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-027")]
	public async Task RsaKey_SignsWithBothSha2Algorithms()
	{
		RSA key = _module.AddRsa(LABEL);
		using SshPkcs11Signer signer = await OpenAsync(new PinDouble());
		byte[] data = RandomNumberGenerator.GetBytes(64);

		foreach ((string algorithm, HashAlgorithmName hash) in new[] { ("rsa-sha2-512", HashAlgorithmName.SHA512), ("rsa-sha2-256", HashAlgorithmName.SHA256) })
		{
			PeerDataReader blob = new(await signer.SignAsync(algorithm, data, Token));

			Assert.Equal(algorithm, blob.ReadText());
			Assert.True(key.VerifyData(data, blob.ReadString().ToArray(), hash, RSASignaturePadding.Pkcs1));
		}

		Assert.Equal(["rsa-sha2-512", "rsa-sha2-256"], signer.Algorithms);
		Assert.Equal(ModuleDouble.PublicKeyOf(key).Blob.ToArray(), signer.PublicKey.Blob.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-028")]
	public async Task OtherKeyUnderTheLabel_AfterRemoval_IsRefused()
	{
		_module.AddEcdsa(LABEL);
		using SshPkcs11Signer signer = await OpenAsync(new PinDouble());
		_module.Removed = true;
		await SignFailsAsync(signer, "ecdsa-sha2-nistp256");
		_module.Removed = false;
		_module.ReplaceEcdsa(LABEL);

		SshKeyException failure = await SignFailsAsync(signer, "ecdsa-sha2-nistp256");

		Assert.Equal(SshKeyFailure.KeyNotFound, failure.Failure);
		Assert.Equal(1, _module.Signs);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-029")]
	public async Task DisposedSigner_HasClosedItsSessionAndModule()
	{
		_module.AddEcdsa(LABEL);
		SshPkcs11Signer signer = await OpenAsync(new PinDouble());
		await signer.SignAsync("ecdsa-sha2-nistp256", new byte[32], Token);

		signer.Dispose();
		signer.Dispose();

		Assert.Equal(0, _module.Open);
		await Assert.ThrowsAsync<ObjectDisposedException>(async () => await signer.SignAsync("ecdsa-sha2-nistp256", new byte[32], Token));
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-030")]
	public async Task ModuleNameThatIsNoFullPath_IsNotSearchedFor()
	{
		SshPkcs11SignerOptions options = new() { ModulePath = "libc.so.6", KeyLabel = LABEL, PinProvider = new PinDouble() };

		SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(async () => await SshPkcs11Signer.OpenAsync(options, Token));

		Assert.Equal(SshKeyFailure.DeviceUnavailable, failure.Failure);
		Assert.Contains("full path", failure.Message, StringComparison.Ordinal);
	}

	public void Dispose()
	{
		_module.Dispose();
		_timeout.Dispose();
	}

	private static string Required(string variable)
	{
		string? value = Environment.GetEnvironmentVariable(variable);
		Assert.False(string.IsNullOrEmpty(value), $"{variable} must be set when {MODULE_VARIABLE} is.");

		return value!;
	}

	private SshPkcs11SignerOptions Options(PinDouble pin, string label = LABEL) =>
		new() { ModulePath = ModuleDouble.PATH, KeyLabel = label, PinProvider = pin, ModuleLoader = _module };

	private ValueTask<SshPkcs11Signer> OpenAsync(PinDouble pin) => SshPkcs11Signer.OpenAsync(Options(pin), Token);

	private Task<SshKeyException> SignFailsAsync(SshPkcs11Signer signer, string algorithm) =>
		Assert.ThrowsAsync<SshKeyException>(async () => await signer.SignAsync(algorithm, new byte[32], Token));

	/// <summary>Gives the PINs in turn.</summary>
	private sealed class ChangingPin(params string?[] pins) : ISshPkcs11PinProvider
	{
		private int _next;

		public ValueTask<char[]?> GetPinAsync(SshPkcs11PinRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(pins[_next++]?.ToCharArray());
	}
}
