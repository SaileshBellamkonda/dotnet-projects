// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.Workflow.Steps.Ssh.Internal;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Proves the SSH and SFTP steps take the token of the run and observe it: a canceled run surfaces as a cancellation, never
/// as a step failure or a connectivity result.
/// </summary>
/// <remarks>
/// The target host does not resolve, so a step that ignored its token would fail on the connection instead.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshStepsCancellationTests
{
	/// <summary>Verifies that every step method ends with an optional cancellation token, which the dispatcher fills.</summary>
	/// <param name="contract">The step interface.</param>
	[Theory]
	[InlineData(typeof(ISshSteps))]
	[InlineData(typeof(ISftpSteps))]
	public void EveryStepMethod_EndsWithAnOptionalCancellationToken(Type contract)
	{
		ArgumentNullException.ThrowIfNull(contract);

		Assert.All(contract.GetMethods(), static method =>
		{
			ParameterInfo last = method.GetParameters()[^1];

			Assert.Equal(typeof(CancellationToken), last.ParameterType);
			Assert.True(last.HasDefaultValue, method.Name);
		});
	}

	/// <summary>Verifies that a canceled token ends a command before any connection is made.</summary>
	[Fact]
	public async Task ExecuteCommandV1Async_WithACanceledToken_ThrowsACancellation()
		=> await AssertCanceledAsync(static token => Ssh().ExecuteCommandV1Async(new SshCommandRequestV1("uptime"), token)).ConfigureAwait(true);

	/// <summary>Verifies that a canceled token ends a script before any connection is made.</summary>
	[Fact]
	public async Task ExecuteScriptV1Async_WithACanceledToken_ThrowsACancellation()
		=> await AssertCanceledAsync(static token => Ssh().ExecuteScriptV1Async(new SshScriptRequestV1(["uptime"]), token)).ConfigureAwait(true);

	/// <summary>Verifies that a canceled connectivity probe is a cancellation, not a result that reports no connection.</summary>
	[Fact]
	public async Task TestConnectionV1Async_WithACanceledToken_ThrowsACancellation()
		=> await AssertCanceledAsync(static token => Ssh().TestConnectionV1Async(new SshConnectivityRequestV1(), token)).ConfigureAwait(true);

	/// <summary>Verifies that a canceled token ends an upload before any connection is made.</summary>
	[Fact]
	public async Task UploadV1Async_WithACanceledToken_ThrowsACancellation()
		=> await AssertCanceledAsync(static token => Sftp().UploadV1Async(new SftpUploadRequestV1("remote.txt", InlineContentBase64: "aGk="), token)).ConfigureAwait(true);

	/// <summary>Verifies that a canceled token ends a download before any connection is made.</summary>
	[Fact]
	public async Task DownloadV1Async_WithACanceledToken_ThrowsACancellation()
		=> await AssertCanceledAsync(static token => Sftp().DownloadV1Async(new SftpDownloadRequestV1("remote.txt", ReturnInlineContent: true), token)).ConfigureAwait(true);

	private static async Task AssertCanceledAsync(Func<CancellationToken, Task> step)
	{
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => step(canceled.Token)).ConfigureAwait(true);
	}

	private static SshSteps Ssh() => new(Options(), logger: null, meterFactory: null);

	private static SftpSteps Sftp() => new(Options(), logger: null, meterFactory: null);

	private static SshOptions Options()
		=> new() { Host = "ssh.invalid", Username = "user", Password = "password", HostKeyVerification = SshHostKeyVerificationMode.AcceptAny };
}
