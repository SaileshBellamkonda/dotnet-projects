// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>What the server's process and the process of an account do for a network process that is not trusted.</summary>
/// <remarks>Specification: draft-ietf-secsh-filexfer-02 sections 6 and 7.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sessions own nothing but what the test makes.")]
[SupportedOSPlatform("linux")]
public sealed class AccountServiceTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-ACCOUNTS-126")]
	public async Task Operation_OfAServerThatDoesNotServeSftp_IsRefused()
	{
		await using ServiceProvider services = new ServiceCollection().AddOptions().BuildServiceProvider();
		SshSftpAccountFileService service = new(services, name: null);
		SshAccountServiceContext context = new(
			null!, null!, [], null!, null!, static (_, _) => throw new InvalidOperationException("The account must not be asked."));
		await using ISshAccountServiceSession session = service.OpenForMonitor(context);

		ReadOnlyMemory<byte> reply = await session.HandleAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.RemoveFile, Path = "/a" }.Encode(), Token);

		Assert.Equal(SshSftpStatusCode.PermissionDenied, SshSftpAccountReply.Decode(reply).Status);
	}

	[Theory]
	[Trait("Case", "TC-ACCOUNTS-127")]
	[InlineData("/denied/missing/../x")]
	[InlineData("/denied/file/../x")]
	public async Task Resolve_ThatFails_StillTellsTheFoldersPassed(string path)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The account process is a Linux one.");
		using Folder folder = new();
		await using SshSftpFileOperations account = Account(folder);
		SshSftpRemoteFileSystem files = await ForwardAsync(account, locks: null);
		HashSet<string> passed = new(StringComparer.Ordinal);

		_ = await Assert.ThrowsAsync<SshSftpException>(async () => await files.ResolvePathAsync(path, followFinalLink: false, passed, Token));

		Assert.Contains("/denied", passed);
	}

	// Whether something is there must not decide which rules are asked, so more folders than a reply holds are a denial.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-127")]
	public async Task Resolve_BackingOutOfTooManyFolders_IsDenied()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The account process is a Linux one.");
		using Folder folder = new();
		string path = string.Concat(Enumerable.Range(0, SshSftpAccountReply.ENTRIES).Select(index =>
		{
			_ = Directory.CreateDirectory(Path.Combine(folder.Root, $"d{index}"));

			return $"/d{index}/..";
		}));
		await using SshSftpFileOperations account = Account(folder);
		SshSftpRemoteFileSystem files = await ForwardAsync(account, locks: null);

		SshSftpException refused = await Assert.ThrowsAsync<SshSftpException>(
			async () => await files.ResolvePathAsync(path, followFinalLink: false, Token));

		Assert.Equal(SshSftpStatusCode.PermissionDenied, refused.Status);
	}

	// A process of the account that names another place for every lock leaves nothing behind in the table.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-128")]
	public async Task Lock_WithAPlaceThatChanges_IsReleasedWithItsHandle()
	{
		SshSftpLockTable locks = new();
		ulong said = 0;
		SshSftpRemoteFileSystem first = await ForwardAsync(Places(() => ++said), locks);
		SshSftpRemoteFileSystem second = await ForwardAsync(Places(() => 2), locks);
		SshSftpOpenRequest request = new() { Access = SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.OpenOrCreate };
		SshSftpLockModes modes = SshSftpLockModes.Write | SshSftpLockModes.Advisory;
		ISshSftpFile held = await first.OpenFileAsync("/a", request, Token);
		await held.LockAsync(0, 1, modes, Token);
		await held.LockAsync(10, 1, modes, Token);

		await held.DisposeAsync();

		await using ISshSftpFile other = await second.OpenFileAsync("/a", request, Token);
		await other.LockAsync(10, 1, modes, Token);
	}

	[Fact]
	[Trait("Case", "TC-ACCOUNTS-129")]
	public async Task OperationThatMustNotFollow_IsCarriedOutByWhatFollowsNone()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The account process is a Linux one.");
		using Folder follows = new();
		using Folder exact = new();
		await File.WriteAllTextAsync(Path.Combine(follows.Root, "followed"), "", Token);
		await File.WriteAllTextAsync(Path.Combine(exact.Root, "exact"), "", Token);
		await using SshSftpFileOperations one = Account(follows);
		await using SshSftpFileOperations other = Account(exact);
		await using SshSftpFileOperations monitor = new(
			await ForwardAsync(one, locks: null), 8, bandwidth: null, NullLogger.Instance, unfollowing: await ForwardAsync(other, locks: null));
		SshSftpRemoteFileSystem files = await ForwardAsync(monitor, locks: null);

		Assert.Equal("followed", await OnlyEntryAsync(files));
		Assert.Equal("exact", await OnlyEntryAsync(files.Unfollowing()));
	}

	// What resolves the two paths decides, without any rule being asked.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-139")]
	public async Task SameFile_IsSaidByWhatResolves()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The account process is a Linux one.");
		using Folder folder = new();
		await File.WriteAllTextAsync(Path.Combine(folder.Root, "a"), "", Token);
		await File.WriteAllTextAsync(Path.Combine(folder.Root, "b"), "", Token);
		await using SshSftpFileOperations account = Account(folder);
		await using SshSftpFileOperations plain = new(await ForwardAsync(account, locks: null), 8, bandwidth: null, NullLogger.Instance);
		await using SshSftpFileOperations linking = new(
			await ForwardAsync(account, locks: null),
			8,
			bandwidth: null,
			NullLogger.Instance,
			resolving: await ForwardAsync(new FakeAccount(static () => 1), locks: null));

		Assert.False(await SameAsync(plain));
		Assert.True(await SameAsync(linking));

		static async Task<bool> SameAsync(SshSftpFileOperations monitor)
		{
			SshSftpRemoteFileSystem files = await ForwardAsync(monitor, locks: null);
			SshSftpOpenRequest reading = new() { Access = SshSftpAccessModes.Read, Disposition = SshSftpOpenDisposition.OpenExisting };
			await using ISshSftpFile first = await files.OpenFileAsync("/a", reading, Token);
			await using ISshSftpFile second = await files.OpenFileAsync("/b", reading, Token);

			return await files.IsSameFileAsync(first, second, Token);
		}
	}

	private static async Task<string> OnlyEntryAsync(SshSftpRemoteFileSystem files)
	{
		await using ISshSftpDirectory folder = await files.OpenDirectoryAsync("/", Token);
		List<string> names = [];

		await foreach (SshSftpEntry entry in folder.ReadEntriesAsync(Token))
		{
			names.Add(entry.Name);
		}

		return Assert.Single(names, static name => name is not ("." or ".."));
	}

	private static SshSftpFileOperations Account(Folder folder) =>
		new(new SshSftpLocalFileSystem(new SshSftpLinuxDisk(folder.Root), new SshSftpLockTable(), "anna"), 8, bandwidth: null, NullLogger.Instance);

	private static ValueTask<SshSftpRemoteFileSystem> ForwardAsync(ISshAccountServiceSession to, SshSftpLockTable? locks) =>
		SshSftpRemoteFileSystem.CreateAsync(
			async (request, token) => await to.HandleAsync(request, token), locks, "anna", Token);

	private static FakeAccount Places(Func<ulong> place) => new(place);

	// An account process that opens anything and says of each file where it likes.
	private sealed class FakeAccount(Func<ulong> place) : ISshAccountServiceSession
	{
		public ValueTask<ReadOnlyMemory<byte>> HandleAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default)
		{
			SshSftpAccountRequest asked = SshSftpAccountRequest.Decode(request);
			SshSftpAccountReply reply = new() { Handle = 1 };

			if (asked.Operation == SshSftpAccountOperation.Folders)
			{
				reply = reply with
				{
					Entries = [new SshSftpAccountEntry("/"), new SshSftpAccountEntry("/")],
					Data = SshSftpAccountCoding.Support(new SshSftpSupport(0, 0, SshSftpOpenOptions.None, 0, 0)),
				};
			}
			else if (asked.Operation == SshSftpAccountOperation.ResolvePath)
			{
				reply = reply with { Entries = [new SshSftpAccountEntry("/one")] };
			}
			else if (asked.Operation == SshSftpAccountOperation.IdentifyFile)
			{
				byte[] data = new byte[24];
				BinaryPrimitives.WriteUInt64BigEndian(data.AsSpan(8), place());
				reply = reply with { Data = data };
			}

			return ValueTask.FromResult<ReadOnlyMemory<byte>>(reply.Encode());
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class Folder : IDisposable
	{
		public string Root { get; } = Directory.CreateTempSubdirectory("sftp-account-").FullName;

		public void Dispose() => Directory.Delete(Root, recursive: true);
	}
}
