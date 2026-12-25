// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using Microsoft.Extensions.Options;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// The extensions of a consumer (draft-ietf-secsh-filexfer-02 section 8; draft-ietf-secsh-filexfer-13 section 4.3): what
// they are given never goes around the policies.
public sealed partial class ServerExtensionTests
{
	private const string PROBE = "probe@example.com";
	private const byte OWN_TYPE = 210;

	private static SftpHostSettings With(Probe probe, RecordingPathPolicy? policy = null) => new()
	{
		Policy = policy,
		Channels = channels => channels.AddSftpExtension(SftpHost.OWNER, probe),
	};

	// Runs a request whose handler gets the request and answers a text.
	private async Task<SftpReply> ProbeAsync(Func<ISshSftpExtensionRequest, CancellationToken, Task<string>> handle, RecordingPathPolicy? policy = null)
	{
		Probe probe = new(PROBE)
		{
			Handle = async (request, token) => new SshSftpExtensionReply { Data = Encoding.UTF8.GetBytes(await handle(request, token)) },
		};
		(SftpHost host, SftpClient client) = await StartAsync(With(probe, policy));
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("private"), "secret", Token);
		Directory.CreateDirectory(host.Local("folder"));

		return await client.ExtendedAsync(PROBE, Token);
	}

	private static string TextOf(SftpReply reply)
	{
		Assert.Equal(EXTENDED_REPLY, reply.Type);

		return Encoding.UTF8.GetString(reply.Body);
	}

	private static SshSftpOpenRequest Reading => new() { Disposition = SshSftpOpenDisposition.OpenExisting, Access = SshSftpAccessModes.Read };

	[Fact]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task ConsumersExtension_IsAnnouncedAndListed()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, With(new Probe(PROBE)));

		(string[] announced, string[] listed) = await NamesAsync(host);

		Assert.Contains(PROBE, announced);
		Assert.Contains(PROBE, listed);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task ExtensionOfAFactory_AnswersItsRequest()
	{
		SftpHostSettings settings = new()
		{
			Channels = channels => channels.AddSftpExtension(SftpHost.OWNER, PROBE, static _ => new Probe(PROBE)),
		};
		(SftpHost host, SftpClient client) = await StartAsync(settings);
		await using SftpHost owned = host;

		SftpReply reply = await client.ExtendedAsync(PROBE, Token, fields => fields.WriteString("hello"));

		Assert.Equal(EXTENDED_REPLY, reply.Type);
		Assert.Equal("hello", reply.Read().ReadText());
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-030")]
	public async Task FactoryThatMakesAnotherName_StopsTheHost()
	{
		SftpHostSettings settings = new()
		{
			Channels = channels => channels.AddSftpExtension(SftpHost.OWNER, PROBE, static _ => new Probe("other@example.com")),
		};

		await Assert.ThrowsAsync<OptionsValidationException>(async () => await SftpHost.StartAsync(Token, settings));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-031")]
	public async Task StandardNameStillBuiltIn_StopsTheHost()
	{
		SftpHostSettings settings = new() { Channels = channels => channels.AddSftpExtension(SftpHost.OWNER, new Probe("copy-data")) };

		await Assert.ThrowsAsync<OptionsValidationException>(async () => await SftpHost.StartAsync(Token, settings));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-031")]
	public async Task RemovedStandardExtension_CanBeReplaced()
	{
		SftpHostSettings settings = new()
		{
			Channels = channels => channels
				.RemoveSftpExtension(SftpHost.OWNER, "copy-data")
				.AddSftpExtension(SftpHost.OWNER, new Probe("copy-data")),
		};
		(SftpHost host, SftpClient client) = await StartAsync(settings);
		await using SftpHost owned = host;

		SftpReply reply = await client.ExtendedAsync("copy-data", Token, fields => fields.WriteString("mine"));

		Assert.Equal("mine", reply.Read().ReadText());
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-031")]
	public async Task RemovedConsumerExtension_IsNotAnswered()
	{
		SftpHostSettings settings = new()
		{
			Channels = channels => channels.AddSftpExtension(SftpHost.OWNER, new Probe(PROBE)).RemoveSftpExtension(SftpHost.OWNER, PROBE),
		};
		(SftpHost host, SftpClient client) = await StartAsync(settings);
		await using SftpHost owned = host;

		Assert.Equal(OP_UNSUPPORTED, (await client.ExtendedAsync(PROBE, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task PathsOfAnExtension_AreThoseOfTheClient()
	{
		SftpReply reply = await ProbeAsync(async (request, token) =>
			await request.ResolvePathAsync("private", followFinalLink: true, SshSftpAccessModes.Read, token));

		Assert.Equal("/private", TextOf(reply));
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData("private", SshSftpAccessModes.Read)]
	[InlineData("private", SshSftpAccessModes.Write)]
	[InlineData("../private", SshSftpAccessModes.None)]
	public async Task ResolvingAPath_AsksThePolicy(string path, SshSftpAccessModes access)
	{
		RecordingPathPolicy policy = new() { Denies = static request => request.Path.EndsWith("private", StringComparison.Ordinal) };

		SftpReply reply = await ProbeAsync(async (request, token) => await request.ResolvePathAsync(path, followFinalLink: true, access, token), policy);

		Assert.Equal(PERMISSION_DENIED, reply.Status);
	}

	// An extension that leaves the check out is checked all the same.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData("open")]
	[InlineData("open-around")]
	[InlineData("attributes")]
	[InlineData("remove")]
	[InlineData("rename")]
	[InlineData("symlink")]
	[InlineData("hardlink")]
	[InlineData("space")]
	public async Task FileSystemOfAnExtension_AsksThePolicy(string call)
	{
		RecordingPathPolicy policy = new() { Denies = static request => request.Path == "/private" };

		SftpReply reply = await ProbeAsync(
			async (request, token) =>
			{
				ISshSftpFileSystem files = request.FileSystem;

				switch (call)
				{
					case "open":
						await (await files.OpenFileAsync("/private", Reading, token)).DisposeAsync();
						break;

					case "open-around":
						await (await files.OpenFileAsync("/folder/../private", Reading, token)).DisposeAsync();
						break;

					case "attributes":
						_ = await files.GetAttributesAsync("/private", token);
						break;

					case "remove":
						await files.RemoveFileAsync("/private", token);
						break;

					case "rename":
						await files.RenameAsync("/private", "/public", SshSftpRenameOptions.None, token);
						break;

					case "symlink":
						await files.CreateSymbolicLinkAsync("/private", "a", token);
						break;

					case "hardlink":
						await files.CreateHardLinkAsync("/public", "/private", token);
						break;

					default:
						_ = await files.GetSpaceAsync("/private", token);
						break;
				}

				return "reached";
			},
			policy);

		Assert.Equal(PERMISSION_DENIED, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task FileSystemOfAnExtension_ReachesWhatPolicyAllows()
	{
		SftpReply reply = await ProbeAsync(async (request, token) =>
		{
			await using ISshSftpFile file = await request.FileSystem.OpenFileAsync("/private", Reading, token);
			byte[] data = new byte[16];
			int read = await file.ReadAsync(0, data, token);

			return Encoding.UTF8.GetString(data.AsSpan(0, read));
		});

		Assert.Equal("secret", TextOf(reply));
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-012")]
	[InlineData(SshSftpAccessModes.Read, SshSftpAccessModes.Write)]
	[InlineData(SshSftpAccessModes.Write, SshSftpAccessModes.Read)]
	public async Task FileOfAHandle_IsGivenOnlyForWhatItWasOpenedFor(SshSftpAccessModes opened, SshSftpAccessModes asked)
	{
		Probe probe = new(PROBE)
		{
			Handle = async (request, token) =>
			{
				_ = request.GetFile(request.Data.Span[4..], asked);
				await Task.CompletedTask;

				return new SshSftpExtensionReply();
			},
		};
		(SftpHost host, SftpClient client) = await StartAsync(With(probe));
		await using SftpHost owned = host;
		byte[] handle = await OpenAsync(client, "a", opened == SshSftpAccessModes.Read ? ACE_READ_DATA : ACE_WRITE_DATA);

		SftpReply reply = await client.ExtendedAsync(PROBE, Token, fields => fields.WriteString(handle));

		Assert.Equal(PERMISSION_DENIED, reply.Status);
	}

	// A file that was asked for to read is not written through, and closing it leaves the handle of the client open.
	[Theory]
	[Trait("Case", "TC-SFTPEXT-012")]
	[InlineData(true, PERMISSION_DENIED)]
	[InlineData(false, OK)]
	public async Task FileOfAHandle_DoesWhatItWasAskedFor(bool write, uint expected)
	{
		Probe probe = new(PROBE)
		{
			Handle = async (request, token) =>
			{
				await using (ISshSftpFile file = request.GetFile(request.Data.Span[4..], SshSftpAccessModes.Read))
				{
					if (write)
					{
						await file.WriteAsync(0, "x"u8.ToArray(), token);
					}
				}

				return new SshSftpExtensionReply { PacketType = 101, Data = new byte[12] };
			},
		};
		(SftpHost host, SftpClient client) = await StartAsync(With(probe));
		await using SftpHost owned = host;
		byte[] handle = await OpenAsync(client, "a");

		SftpReply reply = await client.ExtendedAsync(PROBE, Token, fields => fields.WriteString(handle));

		Assert.Equal(expected, reply.Status);
		Assert.Equal(Content(600)[..8], (await client.ReadAsync(handle, 0, 8, Token)).Read().ReadString().ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task PacketOfItsOwnType_ReachesTheExtension()
	{
		Probe probe = new(PROBE) { PacketTypes = [OWN_TYPE] };
		(SftpHost host, SftpClient client) = await StartAsync(With(probe));
		await using SftpHost owned = host;

		SftpReply reply = await client.RequestAsync(OWN_TYPE, Token, fields => fields.WriteString("own"));

		Assert.Equal(EXTENDED_REPLY, reply.Type);
		Assert.Equal("own", reply.Read().ReadText());
	}

	// 201 is the reply to an extended request, and 6 would have the client take it for a WRITE.
	[Fact]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task ReplyOfATypeThatIsNotItsOwn_Fails()
	{
		Probe probe = new(PROBE) { Handle = static (_, _) => ValueTask.FromResult(new SshSftpExtensionReply { PacketType = WRITE }) };
		(SftpHost host, SftpClient client) = await StartAsync(With(probe));
		await using SftpHost owned = host;

		Assert.Equal(FAILURE, (await client.ExtendedAsync(PROBE, Token)).Status);
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-029")]
	[InlineData(SshSftpStatusCode.PermissionDenied, PERMISSION_DENIED)]
	[InlineData(null, FAILURE)]
	public async Task FailureOfAnExtension_IsItsStatus(SshSftpStatusCode? status, uint expected)
	{
		Exception failure = status is { } code ? new SshSftpException("refused") { Status = code } : new InvalidOperationException("broken");
		Probe probe = new(PROBE) { Handle = (_, _) => ValueTask.FromException<SshSftpExtensionReply>(failure) };
		(SftpHost host, SftpClient client) = await StartAsync(With(probe));
		await using SftpHost owned = host;

		Assert.Equal(expected, (await client.ExtendedAsync(PROBE, Token)).Status);
		// The session goes on.
		Assert.Equal(16, (await client.PathAsync(OPENDIR, "/", Token)).Handle.Length);
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-029")]
	[InlineData(3)]
	[InlineData(209)]
	public async Task PacketTypeOutsideTheRange_StopsTheHost(byte type)
	{
		SftpHostSettings settings = With(new Probe(PROBE) { PacketTypes = [type] });

		await Assert.ThrowsAsync<OptionsValidationException>(async () => await SftpHost.StartAsync(Token, settings));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task PacketTypeOfTwoExtensions_StopsTheHost()
	{
		SftpHostSettings settings = new()
		{
			Channels = channels => channels
				.AddSftpExtension(SftpHost.OWNER, new Probe(PROBE) { PacketTypes = [OWN_TYPE] })
				.AddSftpExtension(SftpHost.OWNER, new Probe("other@example.com") { PacketTypes = [OWN_TYPE] }),
		};

		await Assert.ThrowsAsync<OptionsValidationException>(async () => await SftpHost.StartAsync(Token, settings));
	}

	/// <summary>An extension that does what a test gives it, and by itself sends the data back.</summary>
	private sealed class Probe(string name) : ISshSftpExtensionHandler
	{
		public SshSftpExtension Announcement => new(name, "1"u8.ToArray());

		public IReadOnlyList<byte> PacketTypes { get; init; } = [];

		public Func<ISshSftpExtensionRequest, CancellationToken, ValueTask<SshSftpExtensionReply>> Handle { get; init; } =
			static (request, _) => ValueTask.FromResult(new SshSftpExtensionReply { Data = request.Data.ToArray() });

		public ValueTask<SshSftpExtensionReply> HandleAsync(ISshSftpExtensionRequest request, CancellationToken cancellationToken = default) =>
			Handle(request, cancellationToken);
	}
}
