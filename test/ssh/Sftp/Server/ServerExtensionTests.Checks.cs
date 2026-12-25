// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// What the extensions may reach (draft-ietf-secsh-filexfer-extensions-00 sections 3 to 9) and what is announced
// (draft-ietf-secsh-filexfer-05 section 4.4; draft-ietf-secsh-filexfer-13 section 5.4).
public sealed partial class ServerExtensionTests
{
	private static string Asked(SshPathRequest request) => $"{request.Operation} {request.Path}";

	// The names VERSION carries, and those version 6 lists as the extended requests it serves.
	private async Task<(string[] Announced, string[] Listed)> NamesAsync(SftpHost host)
	{
		SftpClient client = await host.LogInAsync(Token);
		Assert.True(await client.RequestSubsystemAsync(Token));
		SftpReply version = await client.InitializeAsync(6, Token);
		PeerDataReader body = new(version.Body);
		List<string> announced = [];
		List<string> listed = [];

		while (body.Remaining > 0)
		{
			string name = body.ReadText();
			byte[] data = body.ReadString().ToArray();
			announced.Add(name);

			if (name == "supported2")
			{
				PeerDataReader supported = new(data);
				// Five words, the two lock vectors and the count of attribute extensions, of which there are none.
				for (int word = 0; word < 7; word++)
				{
					_ = supported.ReadUInt32();
				}


				for (uint left = supported.ReadUInt32(); left > 0; left--)
				{
					listed.Add(supported.ReadText());
				}
			}
		}

		return ([.. announced], [.. listed]);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-005")]
	public async Task ServedExtensions_AreAnnouncedAndListed()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);

		(string[] announced, string[] listed) = await NamesAsync(host);

		string[] served = ["check-file", "space-available", "home-directory", "copy-file", "copy-data", "make-temp-folder"];
		Assert.All(served, name => Assert.Contains(name, announced));
		Assert.All(served, name => Assert.Contains(name, listed));
		Assert.Contains("vendor-id", listed);
		Assert.DoesNotContain("vendor-id", announced);
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-031")]
	[InlineData("check-file", "check-file-name")]
	[InlineData("space-available", "space-available")]
	[InlineData("make-temp-folder", "make-temp-folder")]
	[InlineData("vendor-id", "vendor-id")]
	public async Task ExtensionSwitchedOffInTheSettings_IsNeitherListedNorAnswered(string name, string request)
	{
		SftpHostSettings settings = new() { Options = options => options.DisabledExtensions.Add(name) };
		await using SftpHost host = await SftpHost.StartAsync(Token, settings);

		(string[] announced, string[] listed) = await NamesAsync(host);
		SftpClient client = await host.OpenAsync(Token, 6);

		Assert.DoesNotContain(name, announced);
		Assert.DoesNotContain(name, listed);
		Assert.Equal(OP_UNSUPPORTED, (await client.ExtendedAsync(request, Token, fields => fields.WriteString("/"))).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-001")]
	public async Task FileSystemWithoutATemporaryFolder_OffersNone()
	{
		MemoryFiles files = new() { TemporaryDirectory = "" };
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = files });

		(string[] announced, string[] listed) = await NamesAsync(host);
		SftpClient client = await host.OpenAsync(Token, 6);

		Assert.DoesNotContain("make-temp-folder", announced);
		Assert.DoesNotContain("make-temp-folder", listed);
		Assert.Contains("copy-file", announced);
		Assert.Equal(OP_UNSUPPORTED, (await client.ExtendedAsync("make-temp-folder", Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-003")]
	public async Task VendorIdCutShort_IsABadMessage()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;

		SftpReply reply = await client.ExtendedAsync("vendor-id", Token, fields => fields.WriteString("Example"));

		Assert.Equal(BAD_MESSAGE, reply.Status);
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData("Read /a")]
	[InlineData("Write /b")]
	[InlineData("Create /b")]
	public async Task CopyFile_NeedsWhatReadingAndWritingWouldNeed(string denied)
	{
		RecordingPathPolicy policy = new() { Denies = request => Asked(request) == denied };
		(SftpHost host, SftpClient client) = await StartAsync(new SftpHostSettings { Policy = policy });
		await using SftpHost owned = host;

		Assert.Equal(PERMISSION_DENIED, (await CopyFileAsync(client, "a", "b")).Status);
		Assert.False(File.Exists(host.Local("b")));
		Assert.Contains(denied, policy.Asked);
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData("Read /a", "check-file-name", "a")]
	[InlineData("ReadAttributes /", "space-available", "/")]
	[InlineData("ReadAttributes /", "home-directory", "")]
	public async Task PathExtension_AsksThePolicy(string denied, string name, string path)
	{
		RecordingPathPolicy policy = new() { Denies = request => Asked(request) == denied };
		(SftpHost host, SftpClient client) = await StartAsync(new SftpHostSettings { Policy = policy });
		await using SftpHost owned = host;

		SftpReply reply = await client.ExtendedAsync(name, Token, fields =>
		{
			fields.WriteString(path);

			if (name == "check-file-name")
			{
				fields.WriteString("sha256").WriteUInt64(0).WriteUInt64(0).WriteUInt32(0);
			}
		});

		Assert.Equal(PERMISSION_DENIED, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-016")]
	public async Task MakeTempFolder_AsksThePolicy()
	{
		RecordingPathPolicy policy = new() { Denies = request => request.Operation == SshPathOperation.Create };
		(SftpHost host, SftpClient client) = await StartAsync(new SftpHostSettings { Policy = policy });
		await using SftpHost owned = host;

		Assert.Equal(PERMISSION_DENIED, (await client.ExtendedAsync("make-temp-folder", Token)).Status);
		Assert.Single(Directory.EnumerateFileSystemEntries(host.Root));
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-021")]
	[InlineData("out/secret", "b")]
	[InlineData("a", "out/b")]
	public async Task CopyFileThroughALinkOutOfTheRoot_Fails(string source, string target)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(Path.Combine(host.Outside, "secret"), "secret", Token);
		Directory.CreateSymbolicLink(host.Local("out"), host.Outside);

		Assert.Equal(PERMISSION_DENIED, (await CopyFileAsync(client, source, target)).Status);
		Assert.False(File.Exists(host.Local("b")));
		Assert.False(File.Exists(Path.Combine(host.Outside, "b")));
	}

	// The server says what a folder is, whatever the file system would do on opening one.
	[Theory]
	[Trait("Case", "TC-SFTPEXT-013")]
	[InlineData("check-file-name")]
	[InlineData("copy-file")]
	public async Task FolderNamedForItsContent_IsRefusedBeforeItIsOpened(string name)
	{
		MemoryFiles files = new();
		files.Folders["/d"] = true;
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = files });
		SftpClient client = await host.OpenAsync(Token, 6);

		SftpReply reply = name == "copy-file"
			? await CopyFileAsync(client, "d", "b")
			: await CheckAsync(client, name, fields => fields.WriteString("d"));

		Assert.Equal(FILE_IS_A_DIRECTORY, reply.Status);
		Assert.DoesNotContain(files.Calls, static call => call.StartsWith("OpenFileAsync ", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-019")]
	public async Task CopyFileOntoItself_KeepsTheContent()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;

		Assert.Equal(OK, (await CopyFileAsync(client, "a", "a", overwrite: true)).Status);
		Assert.Equal(Content(600), await File.ReadAllBytesAsync(host.Local("a"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-019")]
	public async Task CopyFileOverALongerFile_LeavesNothingOfIt()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("b"), Content(200_000), Token);

		Assert.Equal(OK, (await CopyFileAsync(client, "a", "b", overwrite: true)).Status);
		Assert.Equal(Content(600), await File.ReadAllBytesAsync(host.Local("b"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-019")]
	public async Task CopyOfALongFile_IsWhole()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("long"), Content(200_000), Token);

		Assert.Equal(OK, (await CopyFileAsync(client, "long", "b")).Status);
		Assert.Equal(Content(200_000), await File.ReadAllBytesAsync(host.Local("b"), Token));
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-022")]
	[InlineData(ACE_WRITE_DATA, ACE_WRITE_DATA)]
	[InlineData(ACE_READ_DATA, ACE_READ_DATA)]
	public async Task CopyDataOnAHandleNotOpenedForIt_IsPermissionDenied(uint from, uint to)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("b"), "kept", Token);
		byte[] source = await OpenAsync(client, "a", from);
		byte[] target = await OpenAsync(client, "b", to);

		Assert.Equal(PERMISSION_DENIED, (await CopyDataAsync(client, source, 0, 100, target, 0)).Status);
		// Windows does not let a file be read this way while it is open for writing.
		_ = await client.HandleAsync(CLOSE, target, Token);
		Assert.Equal("kept", await File.ReadAllTextAsync(host.Local("b"), Token));
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-023")]
	[InlineData(600UL, 1200)]
	[InlineData(900UL, 1500)]
	public async Task CopyDataToTheEndOfTheSameFile_Ends(ulong target, int length)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] handle = await OpenAsync(client, "a");

		Assert.Equal(OK, (await CopyDataAsync(client, handle, 0, 0, handle, target)).Status);
		Assert.Equal(length, new FileInfo(host.Local("a")).Length);
	}

	// The file is opened twice, so the handles differ and the ranges still meet.
	[Fact]
	[Trait("Case", "TC-SFTPEXT-024")]
	public async Task OverlappingCopyOnTwoHandlesOfOneFile_IsAnInvalidParameter()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] from = await OpenAsync(client, "a");
		byte[] to = await OpenAsync(client, "a");

		Assert.Equal(INVALID_PARAMETER, (await CopyDataAsync(client, from, 100, 0, to, 0)).Status);
		_ = await client.HandleAsync(CLOSE, from, Token);
		_ = await client.HandleAsync(CLOSE, to, Token);
		Assert.Equal(Content(600), await File.ReadAllBytesAsync(host.Local("a"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-028")]
	public async Task TempFolderRemoval_LeavesWhatPolicyKeeps()
	{
		RecordingPathPolicy policy = new()
		{
			Denies = request => request.Operation == SshPathOperation.Delete && request.Path.EndsWith("/kept", StringComparison.Ordinal),
		};
		SftpHostSettings settings = new() { Policy = policy, Options = options => options.RemoveTemporaryDirectoriesOnClose = true };
		(SftpHost host, SftpClient client) = await StartAsync(settings);
		await using SftpHost owned = host;
		string folder = host.Local((await client.ExtendedAsync("make-temp-folder", Token)).Name.TrimStart('/'));
		Directory.CreateDirectory(Path.Combine(folder, "inner"));
		await File.WriteAllTextAsync(Path.Combine(folder, "inner", "gone"), "x", Token);
		await File.WriteAllTextAsync(Path.Combine(folder, "kept"), "x", Token);
		Directory.CreateSymbolicLink(Path.Combine(folder, "link"), host.Outside);
		await File.WriteAllTextAsync(Path.Combine(host.Outside, "secret"), "x", Token);

		await client.DisposeAsync();

		// The folder itself cannot go while it holds a file, so what is inside tells when the removal is done.
		while (Directory.Exists(Path.Combine(folder, "inner")) || Path.Exists(Path.Combine(folder, "link")))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}

		Assert.True(File.Exists(Path.Combine(folder, "kept")));
		Assert.True(File.Exists(Path.Combine(host.Outside, "secret")));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-009")]
	public async Task BlocksTooManyForAReply_Fail()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("long"), new byte[4 * 1024 * 1024], Token);

		SftpReply reply = await CheckAsync(client, "check-file-name", fields => fields.WriteString("long"), block: 256);

		Assert.Equal(FAILURE, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-006")]
	public async Task CheckByName_HashesTheFile()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;

		SftpReply reply = await CheckAsync(client, "check-file-name", fields => fields.WriteString("a"), "sha384");

		(string algorithm, byte[] hashes) = Hashes(reply);
		Assert.Equal("sha384", algorithm);
		Assert.Equal(System.Security.Cryptography.SHA384.HashData(Content(600)), hashes);
	}
}
