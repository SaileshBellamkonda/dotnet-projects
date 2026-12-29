// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

/// <summary>
/// What a request whose caller stopped waiting costs: no place among the outstanding ones, and no more than a bounded
/// memory of its identifier.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CancelledRequestTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public CancelledRequestTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static bool IsSlow(FakeRequest request) => request.Type == STAT && request.Read().ReadText() == "/slow";

	private static async Task CancelOneAsync(FakeSftpServer server, ISshSftpClient client, CancellationToken cancellationToken)
	{
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task call = client.GetAttributesAsync("/slow", true, cancel.Token).AsTask();
		_ = await server.NextAsync(STAT, cancellationToken);
		await cancel.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-008")]
	public async Task CancelledRequests_FreeTheirPlaces()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream();
		server.Override = request => IsSlow(request) ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, MaximumOutstandingRequests = 2 });
		await CancelOneAsync(server, client, Token);
		await CancelOneAsync(server, client, Token);

		_ = await client.GetAttributesAsync("/a", true, Token).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Token);
	}

	[Theory]
	[InlineData(4, false)]
	[InlineData(5, true)]
	[Trait("Case", "TC-SFTP3-008")]
	public async Task RequestsNeverAnswered_EndTheSessionPastTheBound(int cancelled, bool ended)
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream();
		server.Override = request => IsSlow(request) ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, MaximumOutstandingRequests = 1 });

		for (int i = 0; i < cancelled; i++)
		{
			await CancelOneAsync(server, client, Token);
		}

		Exception? failure = await Record.ExceptionAsync(
			() => client.GetAttributesAsync("/a", true, Token).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Token));

		if (ended)
		{
			Assert.Equal(SshSftpStatusCode.ConnectionLost, Assert.IsType<SshSftpException>(failure).Status);
		}
		else
		{
			Assert.Null(failure);
		}
	}

	// What is not yet written stays queued until the writer passes over it, so it keeps its place: a caller that gives up
	// and asks again cannot make the queue of a server that reads nothing grow.
	[Fact]
	[Trait("Case", "TC-SFTP3-008")]
	public async Task RequestsGivenUpBeforeTheyWereSent_KeepTheirPlacesUntilTheWriterReachesThem()
	{
		using ManualResetEventSlim reading = new();
		await using FakeSftpServer server = new();
		server.Override = request =>
		{
			if (request.Type == REMOVE && request.Read().ReadText() == "/hold")
			{
				reading.Wait(Token);
			}

			return null;
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, MaximumOutstandingRequests = 3 });
		Task hold = client.RemoveFileAsync("/hold", Token).AsTask();
		_ = await server.NextAsync(REMOVE, Token);

		// More than the channel takes without being read.
		Task large = client.RemoveFileAsync("/" + new string('a', 4 * 1024 * 1024), Token).AsTask();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task queued = client.RemoveFileAsync("/queued", cancel.Token).AsTask();
		await cancel.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await queued);
		int free = ((SshSftpClient)client).FreeRequests;
		reading.Set();
		await Task.WhenAll(hold, large);
		await client.RemoveFileAsync("/last", Token);

		Assert.Equal(0, free);
		Assert.Equal(3, ((SshSftpClient)client).FreeRequests);
	}

	// A reply that arrives after all is taken, and its request is forgotten.
	[Fact]
	[Trait("Case", "TC-SFTP3-008")]
	public async Task LateReplies_AreNotCountedForEver()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream();
		uint? held = null;
		server.Override = request =>
		{
			if (IsSlow(request))
			{
				held = request.Id;

				return [];
			}

			if (request.Type == STAT && held is uint late)
			{
				held = null;

				return [Attributes(late, 3, REGULAR, 0), Attributes(request.Id, 3, REGULAR, 0)];
			}

			return null;
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, MaximumOutstandingRequests = 1 });

		for (int i = 0; i < 12; i++)
		{
			await CancelOneAsync(server, client, Token);
			_ = await client.GetAttributesAsync("/a", true, Token).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Token);
			_ = await server.NextAsync(STAT, Token);
		}
	}
}
