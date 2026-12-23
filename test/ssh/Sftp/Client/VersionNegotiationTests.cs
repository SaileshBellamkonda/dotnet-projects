// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

/// <summary>
/// What the client offers, what it takes from the answer and what the server's extensions change.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class VersionNegotiationTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public VersionNegotiationTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SFTP3-004")]
	public async Task UnknownExtensionOfTheServer_IsKeptAndIgnored()
	{
		await using FakeSftpServer server = new();
		server.Extensions.Add(("made-up@example.com", [1]));

		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		Assert.Equal(3, client.Version);
		Assert.Equal("made-up@example.com", Assert.Single(client.ServerExtensions).Name);
		await client.RemoveFileAsync("/a", Token);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-002")]
	public async Task ClientOfVersion6_SendsNoVersionSelect()
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Extensions.Add(("versions", Encoding.UTF8.GetBytes("3,4,5,6")));

		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		await client.RemoveFileAsync("/a", Token);

		Assert.Equal(6U, Assert.Single(server.Received(INIT)).Id);
		Assert.Equal(6, client.Version);
		Assert.Empty(server.ReceivedExtension("version-select"));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-003")]
	public async Task ServerWithALowerVersion_DecidesIt()
	{
		await using FakeSftpServer server = new() { Version = 4 };

		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		Assert.Equal(6U, Assert.Single(server.Received(INIT)).Id);
		Assert.Equal(4, client.Version);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-007")]
	public async Task AnswerBelowTheMinimum_Closes()
	{
		await using FakeSftpServer server = new() { AnswerVersion = 3 };
		SshSftpClientOptions options = new() { Enabled = true, MinimumVersion = 6 };

		SshSftpException failed = await Assert.ThrowsAsync<SshSftpException>(async () => await server.OpenClientAsync(Token, options));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failed.Status);
		Assert.True(await server.ClientClosedAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-008")]
	public async Task InitOfVersion4_HoldsOnlyTheVersion()
	{
		await using FakeSftpServer server = new() { Version = 4 };
		SshSftpClientOptions options = new() { Enabled = true, MaximumVersion = 4 };

		await using ISshSftpClient client = await server.OpenClientAsync(Token, options);

		FakeRequest init = Assert.Single(server.Received(INIT));
		Assert.Equal(4U, init.Id);
		Assert.Empty(init.Body);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-010")]
	public async Task NewlineExtension_ConvertsTextFromIt()
	{
		await using FakeSftpServer server = new() { Version = 4 };
		server.Extensions.Add(("newline", "\n"u8.ToArray()));
		server.Files["/a"] = new MemoryStream("one\ntwo\n"u8.ToArray());
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		SshSftpOpenRequest request = new()
		{
			Access = SshSftpAccessModes.Read,
			Disposition = SshSftpOpenDisposition.OpenExisting,
			Options = SshSftpOpenOptions.Text,
		};
		byte[] buffer = new byte[64];

		await using ISshSftpFile file = await client.OpenFileAsync("/a", request, Token);
		int read = await file.ReadAsync(0, buffer, Token);

		Assert.Equal("one\ntwo\n".ReplaceLineEndings(), Encoding.UTF8.GetString(buffer, 0, read));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-029")]
	public async Task NoSupported2_MeansNoOptionalFeature()
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Files["/a"] = new MemoryStream();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		SshSftpOpenRequest locked = new()
		{
			Access = SshSftpAccessModes.Write,
			Disposition = SshSftpOpenDisposition.OpenExisting,
			Options = SshSftpOpenOptions.BlockWrite,
		};

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await client.OpenFileAsync("/a", locked, Token));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
		Assert.Empty(server.Received(OPEN));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-012")]
	public async Task RefusedReadOfText_IsReportedAsUnsupported()
	{
		await using FakeSftpServer server = new() { Version = 4 };
		server.Files["/a"] = new MemoryStream("one\ntwo\n"u8.ToArray());
		server.Override = request => request.Type == READ ? [Status(request.Id, OP_UNSUPPORTED)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		await using ISshSftpFile file = await client.OpenFileAsync("/a", new SshSftpOpenRequest { Access = SshSftpAccessModes.Read, Disposition = SshSftpOpenDisposition.OpenExisting, Options = SshSftpOpenOptions.Text }, Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await file.ReadAsync(0, new byte[16], Token));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-040")]
	public async Task UnknownStatusCode_IsAFailure()
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Override = request => request.Type == REMOVE ? [Status(request.Id, 200)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await client.RemoveFileAsync("/a", Token));

		Assert.Equal(SshSftpStatusCode.Failure, failure.Status);
	}
}
