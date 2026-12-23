// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// Specification: none (GoldBull design). What the path policies are asked, and that nothing reaches the file system
// without their leave.
public sealed partial class DispatchTests
{
	private Task<SftpHost> StartAsync(MemoryFiles files, RecordingPathPolicy policy) =>
		SftpHost.StartAsync(Token, new SftpHostSettings { Files = files, Policy = policy });

	private static MemoryFiles SomeFiles()
	{
		MemoryFiles files = new();
		files.Files["/a"] = "content"u8.ToArray();
		files.Folders["/d"] = true;

		return files;
	}

	// A call that only says what a path names changes and reveals nothing by itself.
	private static IEnumerable<string> Effects(MemoryFiles files) =>
		files.Calls.Where(static call => !call.StartsWith("ResolvePathAsync ", StringComparison.Ordinal));

	[Fact]
	[Trait("Case", "TC-SFTPSRV-016")]
	public async Task EveryPathRequest_AsksThePolicyAboutTheResolvedPath()
	{
		RecordingPathPolicy policy = new();
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files, policy);
		SftpClient client = await host.OpenAsync(Token);

		async Task AsksAsync(Func<Task> request, params string[] expected)
		{
			policy.Asked.Clear();
			await request();
			Assert.Equal(expected, policy.Asked);
		}

		await AsksAsync(() => client.OpenFileAsync("d/../a", FXF_READ, Token), "Read /a");
		await AsksAsync(() => client.OpenFileAsync("a", FXF_WRITE, Token), "Write /a");
		await AsksAsync(() => client.OpenFileAsync("a", 0, Token), "ReadAttributes /a");
		await AsksAsync(() => client.OpenFileAsync("b", FXF_WRITE | FXF_CREAT, Token), "Write /b", "Create /b");
		await AsksAsync(() => client.OpenFileAsync("c", FXF_READ | FXF_CREAT | FXF_TRUNC, Token), "Read /c", "Write /c", "Create /c");
		await AsksAsync(() => client.PathAsync(STAT, "a", Token), "ReadAttributes /a");
		await AsksAsync(() => client.PathAsync(LSTAT, "a", Token), "ReadAttributes /a");
		await AsksAsync(() => client.SetAttributesAsync("a", Token, permissions: 420), "ChangeAttributes /a");
		await AsksAsync(() => client.SetAttributesAsync("a", Token, size: 1), "ChangeAttributes /a", "Write /a");
		await AsksAsync(() => client.RequestAsync(MKDIR, Token, fields => fields.WriteString("e").WriteUInt32(0)), "Create /e");
		await AsksAsync(() => client.PathAsync(RMDIR, "e", Token), "Delete /e");
		await AsksAsync(() => client.PathAsync(OPENDIR, "d", Token), "List /d");
		await AsksAsync(() => client.PathAsync(REALPATH, "d/..", Token), "ReadAttributes /");
		await AsksAsync(() => client.PathAsync(READLINK, "a", Token), "Read /a");
		await AsksAsync(() => client.RequestAsync(SYMLINK, Token, fields => fields.WriteString("l").WriteString("a")), "Create /l");
		await AsksAsync(() => client.RequestAsync(RENAME, Token, fields => fields.WriteString("a").WriteString("f")), "Delete /a", "Create /f");
		await AsksAsync(() => client.PathAsync(REMOVE, "f", Token), "Delete /f");
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData(SshPathOperation.Read)]
	[InlineData(SshPathOperation.Write)]
	[InlineData(SshPathOperation.Create)]
	[InlineData(SshPathOperation.Delete)]
	[InlineData(SshPathOperation.List)]
	[InlineData(SshPathOperation.ReadAttributes)]
	[InlineData(SshPathOperation.ChangeAttributes)]
	public async Task DeniedOperation_ReachesNothing(SshPathOperation denied)
	{
		RecordingPathPolicy policy = new() { Denies = request => request.Operation == denied };
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files, policy);
		SftpClient client = await host.OpenAsync(Token);

		Func<Task<uint>> request = denied switch
		{
			SshPathOperation.Read => async () => (await client.OpenFileAsync("a", FXF_READ, Token)).Status,
			SshPathOperation.Write => async () => (await client.OpenFileAsync("a", FXF_WRITE, Token)).Status,
			SshPathOperation.Create => async () => (await client.RequestAsync(MKDIR, Token, fields => fields.WriteString("e").WriteUInt32(0))).Status,
			SshPathOperation.Delete => async () => (await client.PathAsync(REMOVE, "a", Token)).Status,
			SshPathOperation.List => async () => (await client.PathAsync(OPENDIR, "d", Token)).Status,
			SshPathOperation.ReadAttributes => async () => (await client.PathAsync(STAT, "a", Token)).Status,
			_ => () => client.SetAttributesAsync("a", Token, permissions: 420),
		};

		Assert.Equal(PERMISSION_DENIED, await request());
		Assert.Empty(Effects(files));
	}

	// Both paths of a rename or a hard link are asked about, and a refusal of either stops it.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData(RENAME, "Delete /a")]
	[InlineData(RENAME, "Create /f")]
	[InlineData(LINK, "Read /a")]
	[InlineData(LINK, "Write /a")]
	[InlineData(LINK, "Create /f")]
	public async Task OperationOnTwoPaths_NeedsLeaveForBoth(byte type, string denied)
	{
		RecordingPathPolicy policy = new() { Denies = request => $"{request.Operation} {request.Path}" == denied };
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files, policy);
		SftpClient client = await host.OpenAsync(Token, type == LINK ? 6U : 3U);

		SftpReply reply = await client.RequestAsync(type, Token, fields =>
		{
			if (type == LINK)
			{
				fields.WriteString("f").WriteString("a").WriteBoolean(false);
			}
			else
			{
				fields.WriteString("a").WriteString("f");
			}
		});

		Assert.Equal(PERMISSION_DENIED, reply.Status);
		Assert.Empty(Effects(files));
	}

	// A handle allows what it was opened for, whatever a file system would let through.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-016")]
	public async Task Handle_AllowsOnlyWhatItWasOpenedFor()
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);
		byte[] reading = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
		byte[] writing = (await client.OpenFileAsync("a", FXF_WRITE, Token)).Handle;
		files.Calls.Clear();

		Assert.Equal(PERMISSION_DENIED, await client.WriteAsync(reading, 0, "x"u8.ToArray(), Token));
		Assert.Equal(PERMISSION_DENIED, (await client.ReadAsync(writing, 0, 16, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.RequestAsync(FSETSTAT, Token, fields => fields.WriteString(reading).WriteUInt32(0x1).WriteUInt64(0))).Status);
		Assert.Empty(files.Calls);
		Assert.Equal("content"u8.ToArray(), files.Files["/a"]);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-016")]
	public async Task PolicyIsAskedAgain_WhenAHandleChangesAttributes()
	{
		RecordingPathPolicy policy = new();
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files, policy);
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = (await client.OpenFileAsync("a", FXF_WRITE, Token)).Handle;
		policy.Denies = request => request.Operation == SshPathOperation.ChangeAttributes;

		SftpReply reply = await client.RequestAsync(FSETSTAT, Token, fields => fields.WriteString(handle).WriteUInt32(0x1).WriteUInt64(0));

		Assert.Equal(PERMISSION_DENIED, reply.Status);
		Assert.Equal("content"u8.ToArray(), files.Files["/a"]);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-016")]
	public async Task PolicyThatFails_Denies()
	{
		RecordingPathPolicy policy = new() { Denies = _ => throw new InvalidOperationException("The policy store is down.") };
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files, policy);
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(REMOVE, "a", Token)).Status);
		Assert.Empty(Effects(files));
	}

	// A link that is the last part is followed only where the operation is on what it leads to. A new file that must not
	// exist is not made through a link either.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-001")]
	public async Task LastLink_IsFollowedOnlyWhereTheOperationIsOnItsTarget()
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token, 6);

		async Task FollowsAsync(byte type, Action<PeerDataWriter> fields, params bool[] expected)
		{
			files.Resolved.Clear();
			_ = await client.RequestAsync(type, Token, fields);
			Assert.Equal(expected, files.Resolved.Select(static resolved => resolved.Follow));
		}

		void Open(PeerDataWriter fields, uint flags) => fields.WriteString("a").WriteUInt32(ACE_READ_DATA).WriteUInt32(flags).WriteUInt32(0).WriteByte(1);

		await FollowsAsync(OPEN, fields => Open(fields, OPEN_EXISTING), true);
		await FollowsAsync(OPEN, fields => Open(fields, CREATE_NEW), false);
		await FollowsAsync(OPEN, fields => Open(fields, OPEN_EXISTING | NOFOLLOW), false);
		await FollowsAsync(STAT, fields => fields.WriteString("a").WriteUInt32(0x1), true);
		await FollowsAsync(LSTAT, fields => fields.WriteString("a").WriteUInt32(0x1), false);
		await FollowsAsync(SETSTAT, fields => fields.WriteString("a").WriteUInt32(0).WriteByte(1), true);
		await FollowsAsync(OPENDIR, fields => fields.WriteString("d"), true);
		await FollowsAsync(REALPATH, fields => fields.WriteString("a"), true);
		await FollowsAsync(READLINK, fields => fields.WriteString("a"), false);
		await FollowsAsync(MKDIR, fields => fields.WriteString("e").WriteUInt32(0).WriteByte(1), false);
		await FollowsAsync(RMDIR, fields => fields.WriteString("e"), false);
		await FollowsAsync(LINK, fields => fields.WriteString("l").WriteString("a").WriteBoolean(true), false);
		await FollowsAsync(LINK, fields => fields.WriteString("h").WriteString("a").WriteBoolean(false), true, false);
		await FollowsAsync(RENAME, fields => fields.WriteString("a").WriteString("f").WriteUInt32(0), false, false);
		await FollowsAsync(REMOVE, fields => fields.WriteString("f"), false);
	}

	// Every option of a rename can let it take the place of what is there.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData(SshSftpRenameOptions.Overwrite)]
	[InlineData(SshSftpRenameOptions.Atomic)]
	[InlineData(SshSftpRenameOptions.Native)]
	public async Task RenameThatMayReplace_NeedsLeaveToDeleteTheTarget(SshSftpRenameOptions options)
	{
		RecordingPathPolicy policy = new() { Denies = request => $"{request.Operation} {request.Path}" == "Delete /f" };
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files, policy);
		SftpClient client = await host.OpenAsync(Token, 6);

		SftpReply reply = await client.RequestAsync(RENAME, Token, fields => fields.WriteString("a").WriteString("f").WriteUInt32((uint)options));

		Assert.Equal(PERMISSION_DENIED, reply.Status);
		Assert.Empty(Effects(files));
	}

	// The paths a REALPATH puts together are bounded in number and in what they make.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-018")]
	[InlineData(65, 1)]
	[InlineData(2, 3000)]
	public async Task RealPathOfTooMuch_DoesNotReachTheFileSystem(int parts, int length)
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token, 6);

		SftpReply reply = await client.RequestAsync(REALPATH, Token, fields =>
		{
			fields.WriteString("d").WriteByte(1);

			for (int part = 0; part < parts; part++)
			{
				fields.WriteString(new string('p', length));
			}
		});

		Assert.Equal(STATUS, reply.Type);
		Assert.Empty(files.Calls);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-001")]
	public async Task LinkTargetLongerThan4096Characters_DoesNotReachTheFileSystem()
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);

		SftpReply reply = await client.RequestAsync(SYMLINK, Token, fields => fields.WriteString("l").WriteString(new string('x', 4097)));

		Assert.Equal(FAILURE, reply.Status);
		Assert.Empty(files.Calls);
	}

	// What no policy allows is denied, and there is nobody to ask for an approval.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData(SshAuthorizationDecision.Abstain)]
	[InlineData(SshAuthorizationDecision.RequireApproval)]
	public async Task DecisionThatIsNoLeave_Denies(SshAuthorizationDecision decision)
	{
		RecordingPathPolicy policy = new() { Otherwise = decision };
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files, policy);
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(REMOVE, "a", Token)).Status);
		Assert.Empty(Effects(files));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-016")]
	public async Task WithoutAPathPolicy_EveryPathIsDenied()
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = files, WithoutPathPolicy = true });
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(PERMISSION_DENIED, (await client.OpenFileAsync("a", FXF_READ, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(STAT, "a", Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(OPENDIR, "d", Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(REALPATH, ".", Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(REMOVE, "a", Token)).Status);
		Assert.Empty(Effects(files));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-016")]
	public async Task TwoNamedServers_EachAsksItsOwnPathPolicy()
	{
		RecordingPathPolicy first = new();
		RecordingPathPolicy second = new() { Denies = static _ => true };
		await using SftpHost host = await SftpHost.StartAsync(
			Token,
			new SftpHostSettings { Files = SomeFiles(), Policy = first, SecondPolicy = second });
		SftpClient one = await host.OpenAsync(Token);
		SftpClient other = await host.OpenSecondAsync(Token);

		Assert.Equal(ATTRS, (await one.PathAsync(STAT, "a", Token)).Type);
		Assert.Equal(PERMISSION_DENIED, (await other.PathAsync(STAT, "a", Token)).Status);
		Assert.Equal(["ReadAttributes /a"], first.Asked);
		Assert.Equal(["ReadAttributes /a"], second.Asked);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-003")]
	public async Task PolicyIsTold_TheUserAsTheServerKnowsThem()
	{
		RecordingPathPolicy policy = new();
		await using SftpHost host = await StartAsync(SomeFiles(), policy);
		SftpClient client = await host.OpenAsync(Token);

		await client.PathAsync(STAT, "a", Token);

		SshAuthenticatedUser user = Assert.Single(policy.Users);
		Assert.Equal(SftpHost.USER, user.UserName);
		Assert.Equal(["password"], user.Methods);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-010")]
	public async Task NullByteInAPath_IsABadMessage()
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(BAD_MESSAGE, (await client.PathAsync(REMOVE, "a\0b", Token)).Status);
		Assert.Equal(BAD_MESSAGE, (await client.RequestAsync(RENAME, Token, fields => fields.WriteString("a").WriteString("b\0"))).Status);
		Assert.Equal(BAD_MESSAGE, (await client.RequestAsync(SYMLINK, Token, fields => fields.WriteString("l").WriteString("a\0"))).Status);
		Assert.Empty(files.Calls);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-001")]
	public async Task PathLongerThan4096Characters_DoesNotReachTheFileSystem()
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(FAILURE, (await client.PathAsync(STAT, new string('x', 4096), Token)).Status);
		Assert.Empty(files.Calls);
	}

	// Privileged options go around the access control lists of a file system.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData(SshSftpOpenOptions.None, false)]
	[InlineData(SshSftpOpenOptions.Backup, true)]
	public async Task PrivilegedOpenOption_NeedsTheSettingThatNamesIt(SshSftpOpenOptions allowed, bool opened)
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Files = files,
			Options = options => options.AllowedPrivilegedOpenOptions = allowed,
		});
		SftpClient client = await host.OpenAsync(Token, 6);

		SftpReply reply = await client.OpenFileAsync("a", ACE_READ_DATA, OPEN_EXISTING | (uint)SshSftpOpenOptions.Backup, Token);

		if (opened)
		{
			Assert.Equal(HANDLE, reply.Type);
		}
		else
		{
			Assert.Equal(PERMISSION_DENIED, reply.Status);
			Assert.Empty(Effects(files));
		}
	}

	// Line ends are not converted yet, so text is not taken as if they were.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-001")]
	public async Task TextMode_IsUnsupported()
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token, 4);

		Assert.Equal(OP_UNSUPPORTED, (await client.OpenFileAsync("a", FXF_READ | FXF_TEXT, Token)).Status);
		Assert.Empty(Effects(files));
	}
}
