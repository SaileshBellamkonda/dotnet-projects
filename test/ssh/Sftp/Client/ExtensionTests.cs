// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

/// <summary>
/// How the client uses the extensions a server announces.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class ExtensionTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ExtensionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SFTPEXT-002")]
	public async Task CopyWithoutTheExtension_IsUnsupportedAndSendsNothing()
	{
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(
			async () => await client.CopyFileAsync("/a", "/b", cancellationToken: Token));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
		Assert.Empty(server.Received(EXTENDED));
	}
}
