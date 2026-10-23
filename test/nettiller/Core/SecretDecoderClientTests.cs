// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// End-to-end tests of the secret decoders through <see cref="NetTillerClient"/> over a scripted device: the decoded values reach the transport, they are scrubbed from the transcript and from exception text exactly like literals,
/// they appear in no log line, span tag or metric tag, and the decoders run once for each resolution and not for each command.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretDecoderClientTests
{
	private const string PASSWORD_REFERENCE = "secret:vault:pw-ref-fake";

	private const string KEY_REFERENCE = "secret:vault:key-ref-fake";

	private const string PASSPHRASE_REFERENCE = "secret:vault:pass-ref-fake";

	private const string DECODED_PASSWORD = "dec0ded-password-1";

	private const string DECODED_KEY = "dec0ded-key-body-fake-1";

	private const string DECODED_PASSPHRASE = "dec0ded-passphrase-1";

	private static readonly Dictionary<string, string> _table = new(StringComparer.Ordinal)
	{
		["pw-ref-fake"] = DECODED_PASSWORD,
		["key-ref-fake"] = DECODED_KEY,
		["pass-ref-fake"] = DECODED_PASSPHRASE,
	};

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string NewHost() => $"secdec-{Guid.NewGuid():N}.example.test";

	private static string Leak() => $"leaked {DECODED_PASSWORD} {DECODED_KEY} {DECODED_PASSPHRASE} end";

	private static void WithReferences(NetTillerOptions options)
	{
		options.Password = PASSWORD_REFERENCE;
		options.PrivateKey = KEY_REFERENCE;
		options.PrivateKeyPassphrase = PASSPHRASE_REFERENCE;
	}

	private static void WithLiterals(NetTillerOptions options)
	{
		options.Password = DECODED_PASSWORD;
		options.PrivateKey = DECODED_KEY;
		options.PrivateKeyPassphrase = DECODED_PASSPHRASE;
	}

	private static SecretDecoders Vault(RecordingSecretDecoder decoder) => SecretDecoders.Create([decoder]);

	private static void AssertClean(string text)
	{
		Assert.DoesNotContain("dec0ded", text, StringComparison.Ordinal);
		Assert.DoesNotContain("ref-fake", text, StringComparison.Ordinal);
		Assert.DoesNotContain("vault said no", text, StringComparison.Ordinal);
	}

	#region Reaching the transport

	/// <summary>
	/// Verifies that the decoded values, not the references, reach the transport, and that the references stay in the options of the domain.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithReferencesInTheOptions_ConnectsWithTheDecodedValues()
	{
		// Arrange
		RecordingSecretDecoder vault = RecordingSecretDecoder.Table("vault", _table);
		using ClientRig rig = new(WithReferences, secretDecoders: Vault(vault));

		// Act
		_ = await rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);

		// Assert
		DeviceTransportRequest request = Assert.Single(rig.Transports.Requests);
		Assert.Equal(DECODED_PASSWORD, request.Password);
		Assert.Equal(DECODED_KEY, request.PrivateKey);
		Assert.Equal(DECODED_PASSPHRASE, request.PrivateKeyPassphrase);
		Assert.Equal(PASSWORD_REFERENCE, rig.Options.Password);
		Assert.Equal(3, vault.Calls);
	}

	/// <summary>
	/// Verifies that a reference nobody serves fails the call before anything is opened: no lease is taken, no transport is created, and the failure is a credential failure with fixed text.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAnUnknownScheme_FailsBeforeAnythingIsOpened()
	{
		// Arrange
		using ClientRig rig = new(WithReferences, secretDecoders: Vault(RecordingSecretDecoder.Fixed("other", DECODED_PASSWORD)));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(SecretDecoders.UnavailableMessage("vault", SecretMember.Password), failure.Message);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(rig.Leases.Requests);
		AssertClean(failure.ToString());
	}

	/// <summary>
	/// Verifies that a lease decodes once, when it is opened, and not again for the commands that run on it.
	/// </summary>
	[Fact]
	public async Task OpenAsync_DecodesOncePerResolution_NotOncePerCommand()
	{
		// Arrange
		RecordingSecretDecoder vault = RecordingSecretDecoder.Table("vault", _table);
		using ClientRig rig = new(o =>
		{
			o.Password = PASSWORD_REFERENCE;
			o.PrivateKey = KEY_REFERENCE;
		}, secretDecoders: Vault(vault));
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(ClientRig.Target, cancellationToken: Ct);

		// Act
		for (int index = 0; index < 3; index++)
		{
			_ = await lease.Session.SendCommandAsync("uname -r", cancellationToken: Ct);
		}

		// Assert
		Assert.Equal(["pw-ref-fake", "key-ref-fake"], vault.References);
	}

	/// <summary>
	/// Verifies that each call resolves again, so a secret that was rotated in the vault is picked up by the next call.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_DecodesAgainForTheNextCall()
	{
		// Arrange
		string current = "dec0ded-rotation-1";
		RecordingSecretDecoder vault = new("vault", _ => current);
		using ClientRig rig = new(o => o.Password = PASSWORD_REFERENCE, secretDecoders: Vault(vault));

		// Act
		_ = await rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		current = "dec0ded-rotation-2";
		_ = await rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(["dec0ded-rotation-1", "dec0ded-rotation-2"], rig.Transports.Requests.Select(static request => request.Password));
		Assert.Equal(2, vault.Calls);
	}

	#endregion

	#region Scrubbing

	/// <summary>
	/// Verifies that the transcript masks the password, the private key and its passphrase, whether they were literal values or were decoded from references: the decoded ones are scrubbed exactly like the literal ones.
	/// </summary>
	/// <param name="viaDecoder">Whether the values come from references.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_WhenTheDevicePrintsTheSecrets_MasksTheSecretsInTheTranscript(bool viaDecoder)
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		using ClientRig rig = viaDecoder
			? new ClientRig(WithReferences, transcriptSink: sink, secretDecoders: Vault(RecordingSecretDecoder.Table("vault", _table)))
			: new ClientRig(WithLiterals, transcriptSink: sink);
		rig.Transports.ConfigureLinux = static shell => shell.Outputs["echo it"] = [Leak()];

		// Act
		_ = await rig.Client.SendCommandAsync(ClientRig.Target, "echo it", cancellationToken: Ct);

		// Assert
		string transcript = sink.Transcript.ReadText;
		Assert.Contains("leaked", transcript, StringComparison.Ordinal);
		Assert.Contains(SecretSet.MASK, transcript, StringComparison.Ordinal);
		AssertClean(transcript);
	}

	/// <summary>
	/// Verifies that the text of a failure that carries what the device printed (the partial output of a timeout) has the secrets masked, decoded ones as well as literal ones, in the message, in the partial output and in the printed exception.
	/// </summary>
	/// <param name="viaDecoder">Whether the values come from references.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_WhenTheReadTimesOut_TheExceptionHoldsNoSecret(bool viaDecoder)
	{
		// Arrange
		using ClientRig rig = viaDecoder
			? new ClientRig(WithReferences, secretDecoders: Vault(RecordingSecretDecoder.Table("vault", _table)))
			: new ClientRig(WithLiterals);
		rig.Transports.ConfigureLinux = static shell => shell.Outputs["echo it"] = [Leak()];
		CommandOptions options = new() { ReplyEndPattern = "never-matches-fake", RefreshPrompt = false, VerifyCommandEcho = false, ReadTimeout = TimeSpan.FromSeconds(2) };

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "echo it", options, Ct));

		// Assert
		Assert.Contains(SecretSet.MASK, failure.PartialOutput, StringComparison.Ordinal);
		AssertClean(failure.PartialOutput!);
		AssertClean(failure.Message);
		AssertClean(failure.ToString());
	}

	#endregion

	#region Logs, spans and metrics

	/// <summary>
	/// Verifies that no log line (message, structured values, scope or exception), no span tag and no metric tag holds a reference or a decoded value, for a call that succeeds, for one whose decoder throws with a message that quotes
	/// the reference and the value, and for one that times out while the device prints the values.
	/// </summary>
	[Fact]
	public async Task Calls_LeakNeitherReferencesNorDecodedValues_ToLogsSpansOrMetrics()
	{
		// Arrange
		string host = NewHost();
		EventLogger logger = new();
		using SpanCapture spans = SpanCapture.ForHost(host);
		RecordingSecretDecoder vault = new("vault", reference => reference switch
		{
			"pw-ref-fake" => DECODED_PASSWORD,
			"key-ref-fake" => DECODED_KEY,
			"pass-ref-fake" => DECODED_PASSPHRASE,
			_ => throw new InvalidOperationException($"vault said no for {reference} with {DECODED_PASSWORD}"),
		});
		using ClientRig rig = new(WithReferences, logger: logger, secretDecoders: Vault(vault));
		rig.Transports.ConfigureLinux = static shell => shell.Outputs["echo it"] = [Leak()];
		DeviceTarget broken = new(host, Credentials: new DeviceCredentials("netops", "secret:vault:unknown-ref-fake"));
		CommandOptions timesOut = new() { ReplyEndPattern = "never-matches-fake", RefreshPrompt = false, VerifyCommandEcho = false, ReadTimeout = TimeSpan.FromSeconds(2) };

		// Act
		_ = await rig.Client.SendCommandAsync(new DeviceTarget(host), "echo it", cancellationToken: Ct);
		DeviceAuthenticationException decoderFailure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => rig.Client.SendCommandAsync(broken, "echo it", cancellationToken: Ct));
		DeviceReadTimeoutException timeout = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => rig.Client.SendCommandAsync(new DeviceTarget(host), "echo it", timesOut, Ct));

		// Assert
		Assert.NotEmpty(logger.Events);
		AssertClean(logger.AllText);
		AssertClean(string.Join('\n', logger.Scopes.SelectMany(static scope => scope).Select(static pair => $"{pair.Key}={pair.Value}")));
		Assert.NotEmpty(spans.Spans);
		AssertClean(string.Join('\n', spans.Spans.SelectMany(static span => span.TagObjects).Select(static pair => $"{pair.Key}={pair.Value}")));
		AssertClean(string.Join('\n', spans.Spans.SelectMany(static span => span.Events).SelectMany(static activityEvent => activityEvent.Tags).Select(static pair => $"{pair.Key}={pair.Value}")));
		Assert.NotEmpty(rig.Observation.Measurements);
		AssertClean(string.Join('\n', rig.Observation.Measurements.SelectMany(static measurement => measurement.Tags).Select(static pair => $"{pair.Key}={pair.Value}")));
		AssertClean(decoderFailure.ToString());
		AssertClean(timeout.ToString());
	}

	#endregion
}
