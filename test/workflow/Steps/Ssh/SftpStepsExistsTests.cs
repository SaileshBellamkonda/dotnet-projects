// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Ssh.Internal;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Tests of <c>Sftp/Exists</c> against a fake server, and of what the listing and the existence test share: the connection rules, and
/// that no password or passphrase reaches a failure or a log, also when the server repeats one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpStepsExistsTests : IDisposable
{
	private readonly FakeSftpConnection _server = new();
	private readonly SshOptions _options = SftpStepsHost.Options();

	[Fact]
	public async Task ExistsV1Async_File_SaysSizeAndTime()
	{
		_server.Paths["in/a.csv"] = FakeSftpConnection.Entry("in", "a.csv", 12);

		SftpExistsResultV1 result = await ExistsAsync("in/a.csv").ConfigureAwait(true);

		Assert.Equal((true, false, 12, new DateTimeOffset(FakeSftpConnection.WRITTEN)), Values(result));
		Assert.True(_server.Disposed);
	}

	[Fact]
	public async Task ExistsV1Async_Folder_HasNoSize()
	{
		_server.Paths["in"] = FakeSftpConnection.Directory(".", "in");

		SftpExistsResultV1 result = await ExistsAsync("in").ConfigureAwait(true);

		Assert.Equal((true, true, 0, new DateTimeOffset(FakeSftpConnection.WRITTEN)), Values(result));
	}

	[Fact]
	public async Task ExistsV1Async_NothingThere_IsNotAFailure()
	{
		SftpExistsResultV1 result = await ExistsAsync("missing").ConfigureAwait(true);

		Assert.Equal((false, false, 0, null), Values(result));
	}

	[Fact]
	public async Task ExistsV1Async_ServerRefuses_Fails()
	{
		_server.Failure = new SftpPermissionDeniedException("Permission denied");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ExistsAsync("locked")).ConfigureAwait(true);

		Assert.Equal("Permission denied", failure.Message);
		Assert.True(_server.Disposed);
	}

	[Fact]
	public async Task ExistsV1Async_RemotePathTooLong_FailsBeforeConnecting()
	{
		SftpSteps steps = SftpStepsHost.NeverConnects(_options);

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.ExistsV1Async(new SftpExistsRequestV1(new string('p', 4_097)), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains("longer than 4096 characters", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	public async Task ExistsV1Async_BlankRemotePath_Throws(string path)
	{
		SftpSteps steps = SftpStepsHost.NeverConnects(_options);

		_ = await Assert
			.ThrowsAsync<ArgumentException>(() => steps.ExistsV1Async(new SftpExistsRequestV1(path), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);
	}

	// The same rules as upload and download: an override needs the configuration to allow it, and Strict needs a fingerprint
	[Theory]
	[InlineData(true, "AllowRequestConnectionOverride")]
	[InlineData(false, "No trusted host key fingerprint")]
	public async Task ReadingSteps_ConnectionNotAllowed_FailBeforeConnecting(bool overrides, string reason)
	{
		_options.HostKeyVerification = overrides ? SshHostKeyVerificationMode.AcceptAny : SshHostKeyVerificationMode.Strict;
		SshConnectionOverrideV1? connection = overrides ? new SshConnectionOverrideV1("other.example.test") : null;
		SftpSteps steps = SftpStepsHost.NeverConnects(_options);

		StepFailureException listed = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.ListV1Async(new SftpListRequestV1("in", Connection: connection), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);
		StepFailureException tested = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.ExistsV1Async(new SftpExistsRequestV1("in", connection), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains(reason, listed.Message, StringComparison.Ordinal);
		Assert.Contains(reason, tested.Message, StringComparison.Ordinal);
	}

	// A server knows the password it was sent and can put it into the text of an error
	[Theory]
	[InlineData(SftpStepsHost.PASSWORD)]
	[InlineData(SftpStepsHost.PASSPHRASE)]
	public async Task ExistsV1Async_ServerRepeatsASecret_FailureAndLogDoNotHoldIt(string secret)
	{
		_options.PrivateKeyPassphrase = SftpStepsHost.PASSPHRASE;
		_server.Failure = new SshException($"Refused for '{secret}'", new InvalidOperationException(secret));
		RecordingLogger logger = new();
		SftpSteps steps = SftpStepsHost.Over(_options, _server, logger);

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.ExistsV1Async(new SftpExistsRequestV1("in"), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Equal("Refused for '***'", failure.Message);
		Assert.DoesNotContain(secret, failure.ToString(), StringComparison.Ordinal);
		string logged = Assert.Single(logger.Entries);
		Assert.Contains("***", logged, StringComparison.Ordinal);
		Assert.DoesNotContain(secret, logged, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ExistsV1Async_HugeErrorText_IsCut()
	{
		_server.Failure = new SshException(new string('e', 100_000));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ExistsAsync("in")).ConfigureAwait(true);

		Assert.Equal(2_048, failure.Message.Length);
		Assert.True(failure.ToString().Length < 10_000);
	}

	public void Dispose() => _server.Dispose();

	// The records compare the extension data of their base by reference, so the values are compared
	private static (bool Exists, bool IsDirectory, long Size, DateTimeOffset? ModifiedAt) Values(SftpExistsResultV1 result)
		=> (result.Exists, result.IsDirectory, result.Size, result.ModifiedAt);

	private Task<SftpExistsResultV1> ExistsAsync(string path)
		=> SftpStepsHost.Over(_options, _server).ExistsV1Async(new SftpExistsRequestV1(path), TestContext.Current.CancellationToken);

	private sealed class RecordingLogger : ILogger<SftpSteps>
	{
		public List<string> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Entries.Add($"{formatter(state, exception)} {exception}");
	}
}
