// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;
using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The text of a failure of a command-line call, wherever it leaves the process: the secrets of the call and of the credential domain are masked in it, while the exception that the caller gets is left as it was thrown.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientSecretMaskingTests
{
	// The password of the call, which a credential provider answers with, so that neither the options nor the target holds it.
	private const string CALL_SECRET = "call-secret-4c1d-fake";

	private const string DOMAIN_SECRET = "domain-secret-77b0-fake";

	private const string MESSAGE = "failure-fake ";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target { get; } = new("dev-9");

	/// <summary>
	/// Verifies that both logs of a command whose connect step fails, the one of the connect step and the one of the operation, mask the password of the call, and that the caller gets the exception as it was thrown.
	/// </summary>
	[Fact]
	public async Task SendCommand_ConnectFailureQuotesASecretOfTheCall_LogsItMasked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		DeviceConnectionException failure = new(MESSAGE + CALL_SECRET);
		INetTillerClient client = Client(rig, new FailingSessions(_ => failure));

		// Act
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(Target, "show version", cancellationToken: Ct));

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(MESSAGE + CALL_SECRET, thrown.Message);
		AssertMasked(rig, CALL_SECRET, expected: 2);
	}

	/// <summary>
	/// Verifies that the log of an open whose connect step fails masks the password of the call.
	/// </summary>
	[Fact]
	public async Task Open_ConnectFailureQuotesASecretOfTheCall_LogsItMasked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		INetTillerDeviceClient client = (INetTillerDeviceClient)Client(rig, new FailingSessions(static options => new DeviceConnectionException(MESSAGE + options.Password)));

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.OpenAsync(Target, cancellationToken: Ct));

		// Assert
		AssertMasked(rig, CALL_SECRET, expected: 1);
	}

	/// <summary>
	/// Verifies that a connection test masks the password of the call in its log and in the error of its result.
	/// </summary>
	[Fact]
	public async Task TestConnection_FailureQuotesASecretOfTheCall_GivesItMasked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		INetTillerClient client = Client(rig, new FailingSessions(static options => new DeviceConnectionException(MESSAGE + options.Password)));

		// Act
		DeviceProbeResult result = await client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(MESSAGE + "***", result.Error);
		AssertMasked(rig, CALL_SECRET, expected: 1);
	}

	/// <summary>
	/// Verifies that a secret of the credential domain that is not a credential of the call, here one of a contributor, is masked.
	/// </summary>
	[Fact]
	public async Task SendCommand_FailureQuotesASecretOfTheDomain_LogsItMasked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		INetTillerClient client = Client(
			rig,
			new FailingSessions(static _ => new DeviceConnectionException(MESSAGE + DOMAIN_SECRET)),
			services => services.AddSingleton<ISecretsContributor>(new SwitchableContributor()));

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(Target, "show version", cancellationToken: Ct));

		// Assert
		AssertMasked(rig, DOMAIN_SECRET, expected: 2);
	}

	/// <summary>
	/// Verifies that a message whose secrets cannot be asked for is left out of the log and of the error of a connection test, not written as it is.
	/// </summary>
	[Fact]
	public async Task TestConnection_SecretsCannotBeRead_GivesNoMessage()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		SwitchableContributor contributor = new();
		INetTillerClient client = Client(
			rig,
			new FailingSessions(options =>
			{
				contributor.Fails = true;
				return new DeviceConnectionException(MESSAGE + options.Password);
			}),
			services => services.AddSingleton<ISecretsContributor>(contributor));

		// Act
		DeviceProbeResult result = await client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.Equal("The connection failed (DeviceConnectionException).", result.Error);
		Assert.DoesNotContain(rig.Sinks.LogEntries, static entry => entry.Text.Contains(MESSAGE, StringComparison.Ordinal));
		Assert.DoesNotContain(rig.Sinks.LogEntries, static entry => entry.Text.Contains(CALL_SECRET, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the error entry of a session transcript masks the password of the session and a secret of the credential domain.
	/// </summary>
	[Fact]
	public async Task TranscriptError_FailureQuotesSecrets_RecordsThemMasked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		INetTillerClient client = Client(
			rig,
			new FailingSessions(static options => new DeviceConnectionException($"{MESSAGE}{options.Password} {DOMAIN_SECRET}"), records: true),
			services => services.AddSingleton(rig.Sinks.Transcripts).AddSingleton<ISecretsContributor>(new SwitchableContributor()));

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(Target, "show version", cancellationToken: Ct));

		// Assert
		string error = Assert.Single(rig.Sinks.TranscriptEntries, static entry => entry.Direction == TranscriptDirection.Error).Text!;
		Assert.Contains(MESSAGE, error, StringComparison.Ordinal);
		Assert.DoesNotContain(CALL_SECRET, error, StringComparison.Ordinal);
		Assert.DoesNotContain(DOMAIN_SECRET, error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a secret that stands where a long message is cut off is masked before the message is cut, so that no part of it is left in the transcript or in the log.
	/// </summary>
	[Fact]
	public async Task SendCommand_SecretWhereTheMessageIsCut_LeavesNoPartOfIt()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		INetTillerClient client = Client(
			rig,
			new FailingSessions(static options => new DeviceConnectionException(MESSAGE + new string('x', 227) + " " + options.Password), records: true),
			services => services.AddSingleton(rig.Sinks.Transcripts));

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(Target, "show version", cancellationToken: Ct));

		// Assert
		string part = CALL_SECRET[..8];
		Assert.Contains(rig.Sinks.LogEntries, static entry => entry.Text.Contains(MESSAGE, StringComparison.Ordinal));
		Assert.DoesNotContain(rig.Sinks.LogEntries, entry => entry.Text.Contains(part, StringComparison.Ordinal));
		Assert.Contains(rig.Sinks.TranscriptEntries, static entry => entry.Text?.Contains(MESSAGE, StringComparison.Ordinal) == true);
		Assert.DoesNotContain(rig.Sinks.TranscriptEntries, entry => entry.Text?.Contains(part, StringComparison.Ordinal) == true);
	}

	/// <summary>
	/// Verifies that a text about the failure of a call is masked with the secrets of that call, also for an exception that wraps the failure, and is left as it is for an exception of no call.
	/// </summary>
	[Fact]
	public async Task MaskForFailure_TheFailureOfACallOrAWrapperOfIt_MasksItsSecrets()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		INetTillerClient client = Client(rig, new FailingSessions(static options => new DeviceConnectionException(MESSAGE + options.Password)));
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(Target, "show version", cancellationToken: Ct));

		// Act and Assert
		Assert.Equal("***", SecretMasker.MaskForFailure(failure, CALL_SECRET));
		Assert.Equal("***", SecretMasker.MaskForFailure(new InvalidOperationException("outer", failure), CALL_SECRET));
		Assert.Equal("***", SecretMasker.MaskForFailure(new AggregateException(new InvalidOperationException("other"), failure), CALL_SECRET));
		Assert.Null(SecretMasker.MaskForFailure(failure, null));
		Assert.Equal(CALL_SECRET, SecretMasker.MaskForFailure(new InvalidOperationException("of no call"), CALL_SECRET));
	}

	/// <summary>
	/// Verifies that a text is left out when the secrets of the call cannot be read, and when the chain of the exception is too long to be walked to its end.
	/// </summary>
	[Fact]
	public async Task MaskForFailure_SecretsThatCannotBeKnown_GivesNoText()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		SwitchableContributor contributor = new();
		INetTillerClient client = Client(
			rig,
			new FailingSessions(static options => new DeviceConnectionException(MESSAGE + options.Password)),
			services => services.AddSingleton<ISecretsContributor>(contributor));
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(Target, "show version", cancellationToken: Ct));
		Exception deep = new InvalidOperationException("innermost");
		for (int depth = 0; depth < 70; depth++)
		{
			deep = new InvalidOperationException("outer", deep);
		}

		contributor.Fails = true;

		// Act and Assert
		Assert.Null(SecretMasker.MaskForFailure(failure, CALL_SECRET));
		Assert.Null(SecretMasker.MaskForFailure(deep, CALL_SECRET));
	}

	// A client over the given sessions, whose calls sign in with a password that a credential provider answers with.
	private static INetTillerClient Client(OperationRunnerRig rig, IDeviceSessionFactory sessions, Action<IServiceCollection>? services = null) =>
		rig.Build(
			collection =>
			{
				_ = collection.AddSingleton(sessions)
					.AddSingleton(TransportDescriptor.ForSshLike())
					.AddSingleton<IDeviceCredentialProvider>(new FixedCredentials());
				services?.Invoke(collection);
			},
			static options => options.DeviceType = "generic").GetRequiredService<INetTillerClient>();

	private static void AssertMasked(OperationRunnerRig rig, string secret, int expected)
	{
		Assert.DoesNotContain(rig.Sinks.LogEntries, entry => entry.Text.Contains(secret, StringComparison.Ordinal));
		string[] quoting = [.. rig.Sinks.LogEntries.Select(static entry => entry.Text).Where(static text => text.Contains(MESSAGE, StringComparison.Ordinal))];
		Assert.Equal(expected, quoting.Length);
		Assert.All(quoting, static text => Assert.EndsWith(MESSAGE + "***", text, StringComparison.Ordinal));
	}

	private sealed class FixedCredentials : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<DeviceCredentials?>(new DeviceCredentials("admin", CALL_SECRET));
	}

	// Connects no session: it fails as the test says, after recording the failure as the built-in session does when it records.
	private sealed class FailingSessions(Func<DeviceConnectionOptions, Exception> failure, bool records = false) : IDeviceSessionFactory
	{
		public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			Exception thrown = failure(options);
			if (records)
			{
				SessionTranscriptRecorder recorder = (await SessionTranscriptRecorder.OpenAsync(options, new SecretSet(options.Password, enableSecret: null), cancellationToken))!;
				await recorder.ErrorAsync(thrown);
				await recorder.DisposeAsync();
			}

			throw thrown;
		}
	}

	private sealed class SwitchableContributor : ISecretsContributor
	{
		internal bool Fails { get; set; }

		public IEnumerable<string?> GetSecrets() => Fails ? throw new InvalidOperationException("No secrets.") : [DOMAIN_SECRET];
	}
}
