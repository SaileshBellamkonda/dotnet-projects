// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Crypto.Internal;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>
/// What <c>Crypto/Hash</c>, <c>Crypto/Hmac</c> and <c>Crypto/VerifyHmac</c> do with hostile input, and what their failures and logs leave out.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CryptoHmacSafetyTests
{
	private const string KEY = "Jefe";

	[Theory]
	[InlineData(CryptoOutputEncoding.Base64)]
	[InlineData(CryptoOutputEncoding.Base64Url)]
	[InlineData(CryptoOutputEncoding.Hex)]
	public async Task VerifyHmac_TheCodeThatHmacMade_IsValid(CryptoOutputEncoding encoding)
	{
		using CryptoStepsHost host = new(keys: ("mac", CryptoKeyUsage.Mac, KEY));
		CryptoHmacResultV1 made = await host.Steps.HmacV1Async(new("mac", "data", OutputEncoding: encoding), CryptoStepsHost.Token).ConfigureAwait(true);

		CryptoVerifyResultV1 result = await host.Steps.VerifyHmacV1Async(new("mac", "data", made.Mac, MacEncoding: encoding), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.True(result.Valid);
	}

	// A code that cannot be decoded, or has more bytes than the hash, is a wrong code and not a failure
	[Theory]
	[InlineData("!!!!", CryptoOutputEncoding.Base64)]
	[InlineData("!!!!", CryptoOutputEncoding.Base64Url)]
	[InlineData("abc", CryptoOutputEncoding.Hex)]
	[InlineData(null, CryptoOutputEncoding.Base64)]
	[InlineData(null, CryptoOutputEncoding.Base64Url)]
	[InlineData(null, CryptoOutputEncoding.Hex)]
	[InlineData("5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec384300", CryptoOutputEncoding.Hex)]
	public async Task VerifyHmac_UnreadableCode_IsNotValid(string? mac, CryptoOutputEncoding encoding)
	{
		using CryptoStepsHost host = new(keys: ("mac", CryptoKeyUsage.Mac, KEY));

		CryptoVerifyResultV1 result = await host.Steps.VerifyHmacV1Async(new("mac", "data", mac!, MacEncoding: encoding), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.False(result.Valid);
	}

	// The default encoding would replace the lone surrogate, and "\ud800" would have the digest of "\ufffd"
	[Fact]
	public async Task Hash_TextThatIsNotUnicode_Fails()
	{
		using CryptoStepsHost host = new();
		string data = new('\ud800', 1);

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.HashV1Async(new(data), CryptoStepsHost.Token)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Hash_UnknownChoices_Fail()
	{
		using CryptoStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.HashV1Async(new("abc", (CryptoHashAlgorithm)9), CryptoStepsHost.Token)).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.HashV1Async(new("abc", DataEncoding: (CryptoDataEncoding)9), CryptoStepsHost.Token)).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.HashV1Async(new("abc", OutputEncoding: (CryptoOutputEncoding)9), CryptoStepsHost.Token)).ConfigureAwait(true);
	}

	// A key that was put where the name of a key belongs must not be kept
	[Fact]
	public async Task Hmac_UnknownKey_RepeatsNeitherTheNameNorTheData()
	{
		RecordingLogger logger = new();
		CryptoSteps steps = new(Options(), new FailingSecrets(), logger);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.HmacV1Async(new("key-typed-as-a-name", "private-data"), CryptoStepsHost.Token)).ConfigureAwait(true);

		(EventId id, string message) = Assert.Single(logger.Entries);
		Assert.Equal(1901, id.Id);
		Assert.All([failure.ToString(), message], static text =>
		{
			Assert.DoesNotContain("key-typed-as-a-name", text, StringComparison.Ordinal);
			Assert.DoesNotContain("private-data", text, StringComparison.Ordinal);
		});
	}

	// A reader of the host may quote the reference or the value in its exception
	[Fact]
	public async Task Hmac_ReaderThatThrows_KeepsNeitherItsMessageNorItsException()
	{
		RecordingLogger logger = new();
		CryptoSteps steps = new(Options(), new FailingSecrets(), logger);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.HmacV1Async(new("mac", "data"), CryptoStepsHost.Token)).ConfigureAwait(true);

		Assert.Null(failure.InnerException);
		Assert.All([failure.ToString(), Assert.Single(logger.Entries).Message], static text =>
		{
			Assert.DoesNotContain("quoted-value", text, StringComparison.Ordinal);
			Assert.DoesNotContain("quoted-reference", text, StringComparison.Ordinal);
		});
	}

	private static CryptoStepOptions Options()
	{
		CryptoStepOptions options = new();
		options.Keys.Add("mac", new CryptoKeyOptions { Secret = "secret:vault:quoted-reference", Usage = CryptoKeyUsage.Mac });
		return options;
	}

	private sealed class FailingSecrets : IConnectionSecrets
	{
		public ValueTask<string?> ReadAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
			=> throw new InvalidOperationException($"{connection.Settings[key]} gave quoted-value");

		public ValueTask<IReadOnlyList<string>> ReadRotatingAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
			=> throw new NotSupportedException();
	}

	private sealed class RecordingLogger : ILogger<CryptoSteps>
	{
		public List<(EventId Id, string Message)> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Entries.Add((eventId, formatter(state, exception)));
	}
}
