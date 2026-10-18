// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>
/// Proves <see cref="SftpSteps"/> rejects a disallowed <c>LocalPath</c> before ever attempting a connection.
/// </summary>
/// <remarks>
/// Neither test configures a reachable <see cref="SshOptions.Host"/>: if the rejection happened after connecting
/// (or didn't happen at all), the call would instead fail — or hang — on connection resolution, not on the
/// LocalPath check this class exists to prove runs first.
/// </remarks>
public sealed class SftpStepsLocalPathTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UploadV1Async_DisallowedLocalPath_FailsBeforeConnecting()
	{
		// AllowedLocalRoots is empty by default -- every LocalPath is disallowed.
		SshOptions options = new();
		SftpSteps steps = new(options, logger: null, meterFactory: null);
		SftpUploadRequestV1 request = new("remote/path.txt", LocalPath: "/etc/passwd");

		StepFailureException exception = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.UploadV1Async(request, TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains("AllowedLocalRoots", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DownloadV1Async_NoAllowedRoots_Fails()
	{
		SshOptions options = new();
		SftpSteps steps = new(options, logger: null, meterFactory: null);
		SftpDownloadRequestV1 request = new("remote/path.txt", LocalPath: "/tmp/anywhere.txt");

		StepFailureException exception = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.DownloadV1Async(request, TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains("AllowedLocalRoots", exception.Message, StringComparison.Ordinal);
	}
}
