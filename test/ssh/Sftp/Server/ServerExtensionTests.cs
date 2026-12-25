// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using Microsoft.Extensions.DependencyInjection;

using Microsoft.Extensions.Options;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>
/// The extensions of the server: the standard ones, a consumer's and their removal.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ServerExtensionTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ServerExtensionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static byte[] Content(int length) => [.. Enumerable.Range(0, length).Select(index => (byte)(index % 251))];

	private static SftpHostSettings Without(string name) => new()
	{
		Channels = channels => channels.RemoveSftpExtension(SftpHost.OWNER, name),
	};

	/// <summary>Starts a server in version 6 with a 600 byte file named <c>a</c>.</summary>
	private async Task<(SftpHost Host, SftpClient Client)> StartAsync(SftpHostSettings? settings = null)
	{
		SftpHost host = await SftpHost.StartAsync(Token, settings);
		await File.WriteAllBytesAsync(host.Local("a"), Content(600), Token);

		return (host, await host.OpenAsync(Token, 6));
	}

	private async Task<byte[]> OpenAsync(SftpClient client, string path, uint access = ACE_READ_DATA | ACE_WRITE_DATA) =>
		(await client.OpenFileAsync(path, access, OPEN_OR_CREATE, Token)).Handle;

	private Task<SftpReply> CheckAsync(SftpClient client, string name, Action<PeerDataWriter> target, string algorithms = "sha256", ulong start = 0, ulong length = 0, uint block = 0) =>
		client.ExtendedAsync(name, Token, fields =>
		{
			target(fields);
			fields.WriteString(algorithms).WriteUInt64(start).WriteUInt64(length).WriteUInt32(block);
		});

	private Task<SftpReply> CopyDataAsync(SftpClient client, byte[] from, ulong offset, ulong length, byte[] to, ulong target) =>
		client.ExtendedAsync("copy-data", Token, fields => fields.WriteString(from).WriteUInt64(offset).WriteUInt64(length).WriteString(to).WriteUInt64(target));

	private Task<SftpReply> CopyFileAsync(SftpClient client, string from, string to, bool overwrite = false) =>
		client.ExtendedAsync("copy-file", Token, fields => fields.WriteString(from).WriteString(to).WriteBoolean(overwrite));

	private Task<SftpReply> HomeAsync(SftpClient client, string user) =>
		client.ExtendedAsync("home-directory", Token, fields => fields.WriteString(user));

	/// <summary>Reads the algorithm and hashes of a <c>check-file</c> reply.</summary>
	private static (string Algorithm, byte[] Hashes) Hashes(SftpReply reply)
	{
		Assert.Equal(EXTENDED_REPLY, reply.Type);
		PeerDataReader body = reply.Read();
		string algorithm = body.ReadText();
		List<byte> hashes = [];

		while (body.Remaining > 0)
		{
			hashes.Add(body.ReadByte());
		}

		return (algorithm, [.. hashes]);
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-001")]
	[Trait("Case", "TC-SFTPEXT-031")]
	[Trait("Case", "TC-SFTPEXT-032")]
	[InlineData("copy-data")]
	[InlineData("copy-file")]
	[InlineData("home-directory")]
	public async Task RemovedExtension_IsNeitherListedNorAnswered(string name)
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, Without(name));
		SftpClient client = await host.LogInAsync(Token);
		Assert.True(await client.RequestSubsystemAsync(Token));
		SftpReply version = await client.InitializeAsync(6, Token);

		Assert.DoesNotContain(name, System.Text.Encoding.UTF8.GetString(version.Body), StringComparison.Ordinal);
		Assert.Equal(OP_UNSUPPORTED, (await client.ExtendedAsync(name, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-003")]
	public async Task TruncatedRequest_IsABadMessage()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] handle = await OpenAsync(client, "a");

		SftpReply reply = await client.ExtendedAsync("check-file-handle", Token, fields => fields.WriteString(handle));

		Assert.Equal(BAD_MESSAGE, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-004")]
	public async Task VendorIdOfTheClient_IsAccepted()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;

		SftpReply reply = await client.ExtendedAsync("vendor-id", Token, fields =>
			fields.WriteString("Example").WriteString("Client").WriteString("1.0").WriteUInt64(1));

		Assert.Equal(OK, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-006")]
	public async Task FirstHashTheServerHas_IsUsed()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] handle = await OpenAsync(client, "a");

		SftpReply reply = await CheckAsync(client, "check-file-handle", fields => fields.WriteString(handle), "md5,sha256,sha512");

		Assert.Equal("sha256", Hashes(reply).Algorithm);
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-007")]
	[Trait("Case", "TC-SFTPEXT-008")]
	[InlineData("md5,sha1,crc32", 0U)]
	[InlineData("sha256", 255U)]
	public async Task NoUsableHashOrABlockTooSmall_Fails(string algorithms, uint block)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] handle = await OpenAsync(client, "a");

		SftpReply reply = await CheckAsync(client, "check-file-handle", fields => fields.WriteString(handle), algorithms, block: block);

		Assert.Equal(FAILURE, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-009")]
	public async Task BlockSize_GivesAHashForEachBlock()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] handle = await OpenAsync(client, "a");

		SftpReply reply = await CheckAsync(client, "check-file-handle", fields => fields.WriteString(handle), block: 256);

		byte[] content = Content(600);
		Assert.Equal(
			[.. SHA256.HashData(content.AsSpan(0, 256)), .. SHA256.HashData(content.AsSpan(256, 256)), .. SHA256.HashData(content.AsSpan(512))],
			Hashes(reply).Hashes);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-010")]
	public async Task NoBlockSize_GivesOneHashOverTheRange()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] handle = await OpenAsync(client, "a");

		SftpReply reply = await CheckAsync(client, "check-file-handle", fields => fields.WriteString(handle), start: 100);

		Assert.Equal(SHA256.HashData(Content(600).AsSpan(100)), Hashes(reply).Hashes);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-011")]
	public async Task HandleOfAFolder_IsAnInvalidHandle()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] handle = (await client.PathAsync(OPENDIR, "/", Token)).Handle;

		SftpReply reply = await CheckAsync(client, "check-file-handle", fields => fields.WriteString(handle));

		Assert.Equal(INVALID_HANDLE, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-012")]
	public async Task HandleWithoutReadAccess_IsPermissionDenied()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] handle = await OpenAsync(client, "a", ACE_WRITE_DATA);

		SftpReply reply = await CheckAsync(client, "check-file-handle", fields => fields.WriteString(handle));

		Assert.Equal(PERMISSION_DENIED, reply.Status);
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-013")]
	[Trait("Case", "TC-SFTPEXT-014")]
	[InlineData("d", FILE_IS_A_DIRECTORY)]
	[InlineData("../secret", PERMISSION_DENIED)]
	public async Task CheckByName_RefusesFoldersAndTheWayOut(string path, uint expected)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Directory.CreateDirectory(host.Local("d"));

		SftpReply reply = await CheckAsync(client, "check-file-name", fields => fields.WriteString(path));

		Assert.Equal(expected, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-015")]
	public async Task SpaceAvailable_GivesFourCountsAndTheUnit()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;

		SftpReply reply = await client.ExtendedAsync("space-available", Token, fields => fields.WriteString("/"));

		Assert.Equal(EXTENDED_REPLY, reply.Type);
		Assert.Equal((4 * sizeof(ulong)) + sizeof(uint), reply.Body.Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-016")]
	public async Task HomeOfTheCurrentUser_IsAName()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;

		Assert.Equal("/", (await HomeAsync(client, "")).Name);
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-017")]
	[Trait("Case", "TC-SFTPEXT-018")]
	[InlineData("other")]
	[InlineData("no-such-user")]
	public async Task HomeOfAnotherUser_IsPermissionDenied(string user)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;

		Assert.Equal(PERMISSION_DENIED, (await HomeAsync(client, user)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-019")]
	public async Task CopyFile_CopiesTheContent()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;

		Assert.Equal(OK, (await CopyFileAsync(client, "a", "b")).Status);
		Assert.Equal(Content(600), await File.ReadAllBytesAsync(host.Local("b"), Token));
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-020")]
	[Trait("Case", "TC-SFTPEXT-021")]
	[InlineData("b", FILE_ALREADY_EXISTS)]
	[InlineData("../x", PERMISSION_DENIED)]
	public async Task CopyOntoAFileOrOutside_Fails(string target, uint expected)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("b"), "kept", Token);

		Assert.Equal(expected, (await CopyFileAsync(client, "a", target)).Status);
		Assert.Equal("kept", await File.ReadAllTextAsync(host.Local("b"), Token));
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-022")]
	[Trait("Case", "TC-SFTPEXT-023")]
	[InlineData(0UL, 100UL, 100)]
	[InlineData(100UL, 0UL, 500)]
	public async Task CopyData_CopiesBetweenHandles(ulong offset, ulong length, int copied)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] from = await OpenAsync(client, "a");
		byte[] to = await OpenAsync(client, "b");

		Assert.Equal(OK, (await CopyDataAsync(client, from, offset, length, to, 0)).Status);
		_ = await client.HandleAsync(CLOSE, to, Token);

		Assert.Equal(Content(600).AsSpan((int)offset, copied).ToArray(), await File.ReadAllBytesAsync(host.Local("b"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-024")]
	public async Task OverlappingCopyOnOneHandle_IsAnInvalidParameter()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] handle = await OpenAsync(client, "a");

		Assert.Equal(INVALID_PARAMETER, (await CopyDataAsync(client, handle, 0, 100, handle, 50)).Status);
		// Windows does not let a file be read this way while it is open for writing.
		_ = await client.HandleAsync(CLOSE, handle, Token);
		Assert.Equal(Content(600), await File.ReadAllBytesAsync(host.Local("a"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-026")]
	public async Task MakeTempFolder_GivesANewOneEachTime()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;

		string first = (await client.ExtendedAsync("make-temp-folder", Token)).Name;
		string second = (await client.ExtendedAsync("make-temp-folder", Token)).Name;

		Assert.NotEqual(first, second);
		Assert.True(Directory.Exists(host.Local(first.TrimStart('/'))));
		Assert.True(Directory.Exists(host.Local(second.TrimStart('/'))));
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-027")]
	[Trait("Case", "TC-SFTPEXT-028")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TempFolder_GoesWithTheSessionOnlyWhenConfigured(bool remove)
	{
		SftpHostSettings settings = new() { Options = options => options.RemoveTemporaryDirectoriesOnClose = remove };
		(SftpHost host, SftpClient client) = await StartAsync(remove ? settings : null);
		await using SftpHost owned = host;
		string folder = host.Local((await client.ExtendedAsync("make-temp-folder", Token)).Name.TrimStart('/'));
		await File.WriteAllTextAsync(Path.Combine(folder, "file"), "x", Token);

		await client.DisposeAsync();

		if (!remove)
		{
			// Nothing tells when the server has ended the session, so the folder is given a moment to go.
			await Task.Delay(TimeSpan.FromMilliseconds(500), Token);
			Assert.True(Directory.Exists(folder));
		}

		while (remove && Directory.Exists(folder))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-025")]
	public async Task CopyDataPastTheQuota_WritesNothing()
	{
		(SftpHost host, SftpClient client) = await StartAsync(new SftpHostSettings { Options = options => options.MaximumBytesPerUser = 610 });
		await using SftpHost owned = host;
		byte[] from = await OpenAsync(client, "a");
		byte[] to = await OpenAsync(client, "b");

		Assert.Equal(QUOTA_EXCEEDED, (await CopyDataAsync(client, from, 0, 100, to, 0)).Status);
		Assert.Equal(0, new FileInfo(host.Local("b")).Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task ConsumersExtension_AnswersItsRequest()
	{
		SftpHostSettings settings = new() { Channels = channels => channels.AddSftpExtension(SftpHost.OWNER, new Ping("ping@example.com")) };
		(SftpHost host, SftpClient client) = await StartAsync(settings);
		await using SftpHost owned = host;

		SftpReply reply = await client.ExtendedAsync("ping@example.com", Token, fields => fields.WriteString("hello"));

		Assert.Equal(EXTENDED_REPLY, reply.Type);
		Assert.Equal("hello", reply.Read().ReadText());
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-030")]
	public async Task ExtensionWithoutADomain_StopsTheHost()
	{
		SftpHostSettings settings = new() { Channels = channels => channels.AddSftpExtension(SftpHost.OWNER, new Ping("ping")) };

		await Assert.ThrowsAsync<OptionsValidationException>(async () => await SftpHost.StartAsync(Token, settings));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-053")]
	public void AnotherHandlerOfTheSameName_IsAProblem(bool again)
	{
		ServiceCollection services = new();
		Ping first = new("ping@example.com");
		services.AddSshServer().ConfigureChannels(channels => channels
			.AddSftpExtension(SftpHost.OWNER, first)
			.AddSftpExtension(SftpHost.OWNER, again ? new Ping("ping@example.com") : first));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(again, provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems.Count > 0);
	}

	/// <summary>Sends the data of a request back.</summary>
	private sealed class Ping(string name) : ISshSftpExtensionHandler
	{
		public SshSftpExtension Announcement => new(name, "1"u8.ToArray());

		public IReadOnlyList<byte> PacketTypes => [];

		public ValueTask<SshSftpExtensionReply> HandleAsync(ISshSftpExtensionRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshSftpExtensionReply { Data = request.Data });
	}
}
