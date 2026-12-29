// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// The ledger, the file systems and extensions of a consumer, and sessions that act at once.
public sealed partial class QuotaTests
{
	private const string TOUCH = "touch@example.com";

	private static SftpHostSettings Held(MemoryFiles files, long limit, ISshSftpQuotaLedger? ledger = null, ISshSftpExtensionHandler? extension = null) => new()
	{
		Files = files,
		Options = options => options.MaximumBytesPerUser = limit,
		Channels = channels =>
		{
			if (ledger is not null)
			{
				channels.UseSftpQuotaLedger(SftpHost.OWNER, ledger);
			}

			if (extension is not null)
			{
				channels.AddSftpExtension(SftpHost.OWNER, extension);
			}
		},
	};

	private static SshSftpUsage Unlimited => new(long.MaxValue, long.MaxValue);

	[Fact]
	[Trait("Case", "TC-SFTPSRV-021")]
	public async Task FileSystemOfAConsumer_IsCounted()
	{
		await using MemoryFiles files = new();
		files.Files["/a"] = new byte[60];
		await using SftpHost host = await SftpHost.StartAsync(Token, Held(files, 100));
		SftpClient client = await host.OpenAsync(Token, 6);
		byte[] handle = await client.CreateAsync("n", Token);

		Assert.Equal(QUOTA_EXCEEDED, await client.WriteAsync(handle, 0, new byte[41], Token));
		Assert.Empty(files.Files["/n"]);
		Assert.Equal(OK, await client.WriteAsync(handle, 0, new byte[40], Token));
	}

	// What an extension of a consumer does with the files it is given counts like a request of the client.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-021")]
	[InlineData("open", 41)]
	[InlineData("handle", 41)]
	[InlineData("size", 101)]
	public async Task ExtensionOfAConsumer_IsCounted(string how, int length)
	{
		await using MemoryFiles files = new();
		files.Files["/a"] = new byte[60];
		Touch touch = new(how, length);
		await using SftpHost host = await SftpHost.StartAsync(Token, Held(files, 100, extension: touch));
		SftpClient client = await host.OpenAsync(Token, 6);
		byte[] handle = await client.CreateAsync("n", Token);

		SftpReply reply = await client.ExtendedAsync(TOUCH, Token, fields => fields.WriteString(handle));

		Assert.Equal(QUOTA_EXCEEDED, reply.Status);
		Assert.Equal(60, files.Files.Values.Sum(static content => content.Length));
	}

	// A ledger of a consumer is asked even where the settings set no quota, since it can have limits of its own.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-021")]
	public async Task LedgerOfAConsumer_Decides()
	{
		SftpHostSettings settings = new() { Channels = channels => channels.UseSftpQuotaLedger(SftpHost.OWNER, new Full()) };
		(SftpHost host, SftpClient client) = await StartAsync(settings, 6);
		await using SftpHost owned = host;
		byte[] handle = await client.CreateAsync("n", Token);

		Assert.Equal(QUOTA_EXCEEDED, await client.WriteAsync(handle, 0, new byte[1], Token));
	}

	// Both sessions truncate the same file while the ledger is slow. Its bytes are freed once: freeing them twice would
	// make room for what the other file holds.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-023")]
	public async Task TwoSessionsThatTruncateOneFile_FreeItOnce()
	{
		await using MemoryFiles files = new();
		files.Files["/a"] = new byte[100];
		files.Files["/b"] = new byte[50];
		await using SftpHost host = await SftpHost.StartAsync(Token, Held(files, 200, new Slow()));
		SftpClient first = await host.OpenAsync(Token, 6);
		SftpClient second = await host.OpenAsync(Token, 6);

		uint[] statuses = await Task.WhenAll(
			first.SetAttributesAsync("a", Token, size: 0),
			second.SetAttributesAsync("a", Token, size: 0));

		Assert.Equal([OK, OK], statuses);
		byte[] handle = await first.CreateAsync("n", Token);
		Assert.Equal(QUOTA_EXCEEDED, await first.WriteAsync(handle, 0, new byte[151], Token));
		Assert.Equal(OK, await first.WriteAsync(handle, 0, new byte[150], Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-023")]
	public async Task ChangesAtOnce_NeverPassTheLimit()
	{
		SshSftpQuotaLedger ledger = new();
		await using MemoryFiles files = new();
		SshSftpUsage limit = new(1000, long.MaxValue);

		bool[] taken = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ =>
			Task.Run(async () => await ledger.TryChangeAsync("u", files, new SshSftpUsage(30, 0), limit, Token), Token)));

		Assert.Equal(33, taken.Count(static held => held));
		Assert.Equal(990, (await ledger.GetUsageAsync("u", files, Token)).Bytes);
	}

	// What is counted for users without a session is bounded: the oldest is dropped and counted anew when it comes back.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-021")]
	public async Task UsersWithoutASession_AreNotKeptForever()
	{
		SshSftpQuotaLedger ledger = new();
		await using MemoryFiles files = new();
		files.Files["/a"] = new byte[10];
		int Counted() => files.Calls.Count(static call => call.StartsWith("OpenDirectoryAsync ", StringComparison.Ordinal));

		await ledger.TryChangeAsync("first", files, new SshSftpUsage(5, 0), Unlimited, Token);
		await ledger.TryChangeAsync("first", files, new SshSftpUsage(5, 0), Unlimited, Token);
		Assert.Equal(1, Counted());

		for (int user = 0; user < 2000; user++)
		{
			await ledger.TryChangeAsync($"user{user}", files, default, Unlimited, Token);
		}

		Assert.Equal(10, (await ledger.GetUsageAsync("first", files, Token)).Bytes);
		Assert.Equal(2002, Counted());
	}

	// A count that was given up, as with the end of a session, is nobody's count.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-021")]
	public async Task CountThatIsCancelled_IsTriedAgain()
	{
		SshSftpQuotaLedger ledger = new();
		using CancellationTokenSource session = CancellationTokenSource.CreateLinkedTokenSource(Token);
		await using MemoryFiles files = new();
		files.Files["/a"] = new byte[10];
		files.Fail = call =>
		{
			if (call != "OpenDirectoryAsync")
			{
				return null;
			}

			session.Cancel();

			return new OperationCanceledException(session.Token);
		};

		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await ledger.TryChangeAsync("u", files, default, Unlimited, session.Token));
		files.Fail = static _ => null;

		Assert.Equal(new SshSftpUsage(10, 1), await ledger.GetUsageAsync("u", files, Token));
	}

	// What cannot be read below the home folder is left out, and the count is kept: a count that failed would be made
	// at every change.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-021")]
	[InlineData("folder", 70, 3, 2)]
	[InlineData("entry", 60, 2, 1)]
	public async Task CountWithAFailureBelowTheHomeFolder_IsKept(string failing, long bytes, long entries, int listings)
	{
		SshSftpQuotaLedger ledger = new();
		await using MemoryFiles files = new();
		files.Files["/a"] = new byte[10];
		files.Files["/b"] = new byte[60];

		if (failing == "folder")
		{
			files.Unlistable["/d"] = true;
		}
		else
		{
			files.Broken["/a"] = true;
		}

		Assert.Equal(new SshSftpUsage(bytes, entries), await ledger.GetUsageAsync("u", files, Token));
		Assert.True(await ledger.TryChangeAsync("u", files, new SshSftpUsage(1, 0), Unlimited, Token));

		Assert.Equal(listings, files.Calls.Count(static call => call.StartsWith("OpenDirectoryAsync ", StringComparison.Ordinal)));
	}

	// A home folder that cannot be listed says nothing of what the user holds, which is not the same as nothing.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-021")]
	[InlineData("OpenDirectoryAsync", false)]
	[InlineData("ReadEntriesAsync", false)]
	[InlineData("OpenDirectoryAsync", true)]
	public async Task HomeFolderThatCannotBeListed_LeavesTheUserUncounted(string failing, bool denied)
	{
		SshSftpQuotaLedger ledger = new();
		Exception failure = denied
			? new SshSftpException("Denied.") { Status = SshSftpStatusCode.PermissionDenied }
			: new IOException("broken");
		await using MemoryFiles files = new() { Fail = call => call == failing ? failure : null };
		files.Files["/a"] = new byte[10];

		Assert.Same(failure, await Record.ExceptionAsync(async () => await ledger.TryChangeAsync("u", files, default, Unlimited, Token)));
		Assert.Same(failure, await Record.ExceptionAsync(async () => await ledger.GetUsageAsync("u", files, Token)));
		files.Fail = static _ => null;

		Assert.Equal(new SshSftpUsage(10, 1), await ledger.GetUsageAsync("u", files, Token));
	}

	// Nothing is written while the user is not counted, and what is open is still closed.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-021")]
	public async Task UserWhoCannotBeCounted_WritesNothing()
	{
		await using MemoryFiles files = new() { Fail = static call => call == "OpenDirectoryAsync" ? new IOException("broken") : null };
		files.Files["/a"] = new byte[10];
		await using SftpHost host = await SftpHost.StartAsync(Token, Held(files, 100));
		SftpClient client = await host.OpenAsync(Token, 6);
		byte[] writing = (await client.OpenFileAsync("a", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		byte[] leaving = (await client.OpenFileAsync("a", ACE_WRITE_DATA | ACE_DELETE, OPEN_EXISTING | DELETE_ON_CLOSE, Token)).Handle;

		Assert.NotEqual(OK, await client.WriteAsync(writing, 10, new byte[1], Token));
		Assert.Equal(10, files.Files["/a"].Length);
		_ = await client.HandleAsync(CLOSE, leaving, Token);
		Assert.Equal(1, files.OpenHandles);

		files.Fail = static _ => null;
		files.Files["/a"] = new byte[10];
		Assert.Equal(OK, await client.WriteAsync(writing, 10, new byte[1], Token));
	}

	/// <summary>A ledger that refuses every growth.</summary>
	private sealed class Full : ISshSftpQuotaLedger
	{
		public ValueTask<bool> TryChangeAsync(string userName, ISshSftpFileSystem files, SshSftpUsage change, SshSftpUsage limit, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(change.Bytes <= 0);

		public ValueTask<SshSftpUsage> GetUsageAsync(string userName, ISshSftpFileSystem files, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(default(SshSftpUsage));
	}

	/// <summary>The built-in ledger, slow enough that requests of two sessions meet.</summary>
	private sealed class Slow : ISshSftpQuotaLedger
	{
		private readonly SshSftpQuotaLedger _ledger = new();

		public async ValueTask<bool> TryChangeAsync(string userName, ISshSftpFileSystem files, SshSftpUsage change, SshSftpUsage limit, CancellationToken cancellationToken = default)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);

			return await _ledger.TryChangeAsync(userName, files, change, limit, cancellationToken);
		}

		public ValueTask<SshSftpUsage> GetUsageAsync(string userName, ISshSftpFileSystem files, CancellationToken cancellationToken = default) =>
			_ledger.GetUsageAsync(userName, files, cancellationToken);
	}

	/// <summary>Grows a file in one of the ways an extension can.</summary>
	private sealed class Touch(string how, int length) : ISshSftpExtensionHandler
	{
		public SshSftpExtension Announcement => new(TOUCH, Encoding.ASCII.GetBytes("1"));

		public IReadOnlyList<byte> PacketTypes => [];

		public async ValueTask<SshSftpExtensionReply> HandleAsync(ISshSftpExtensionRequest request, CancellationToken cancellationToken = default)
		{
			if (how == "size")
			{
				await request.FileSystem.SetAttributesAsync("/n", new SshSftpAttributes { Size = (ulong)length }, cancellationToken);
			}
			else
			{
				SshSftpOpenRequest open = new() { Disposition = SshSftpOpenDisposition.OpenExisting, Access = SshSftpAccessModes.Write };
				await using ISshSftpFile file = how == "open"
					? await request.FileSystem.OpenFileAsync("/n", open, cancellationToken)
					: request.GetFile(request.Data.Span[4..], SshSftpAccessModes.Write);
				await file.WriteAsync(0, new byte[length], cancellationToken);
			}

			return new SshSftpExtensionReply();
		}
	}
}
