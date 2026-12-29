// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;
using GoldBull.Ssh.Sftp.Extensions;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

/// <summary>
/// How the client uses the extensions a server announces.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-extensions-00 sections 4 to 6 and 8; draft-ietf-secsh-filexfer-02 sections 4
/// and 8; draft-ietf-secsh-filexfer-05 section 4.4; draft-ietf-secsh-filexfer-13 section 5.4.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ExtensionTests : IDisposable
{
	private const string HOME = "home-directory";
	private const string TEMPORARY = "make-temp-folder";
	private const string SPACE = "space-available";
	private const string COPY = "copy-file";
	private const string PING = "ping@example.com";

	private static readonly string[] Operations = [HOME, TEMPORARY, SPACE, COPY, PING];

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ExtensionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	// A server of the version that announces the extensions in its answer to INIT and replies as told.
	private static FakeSftpServer Server(int version, Func<FakeRequest, byte[]> reply, params string[] offered)
	{
		FakeSftpServer server = new() { Version = version };

		foreach (string name in offered.Length == 0 ? Operations : offered)
		{
			server.Extensions.Add((name, "1"u8.ToArray()));
		}

		server.Override = request => request.Type == EXTENDED ? [reply(request)] : null;

		return server;
	}

	private static async Task CallAsync(ISshSftpClient client, string operation, CancellationToken cancellationToken)
	{
		switch (operation)
		{
			case HOME:
				_ = await client.GetHomeDirectoryAsync("ann", cancellationToken);
				break;

			case TEMPORARY:
				_ = await client.CreateTemporaryDirectoryAsync(cancellationToken);
				break;

			case SPACE:
				_ = await client.GetSpaceAsync("/a", cancellationToken);
				break;

			case COPY:
				await client.CopyFileAsync("/a", "/b", cancellationToken: cancellationToken);
				break;

			default:
				_ = await client.SendExtensionRequestAsync(operation, "data"u8.ToArray(), cancellationToken);
				break;
		}
	}

	private static byte[] Name(uint id, int version, params string[] names) =>
		Names(id, version, [.. names.Select(name => (name, DIRECTORY, 0UL))]);

	private static byte[] Room(uint id, params ulong[] values)
	{
		PeerDataWriter data = new();

		foreach (ulong value in values.Take(4))
		{
			data.WriteUInt64(value);
		}

		foreach (ulong value in values.Skip(4))
		{
			data.WriteUInt32((uint)value);
		}

		return ExtendedReply(id, data.ToArray());
	}

	private static byte[] Usual(FakeRequest request, int version) => request.Read().ReadText() switch
	{
		HOME or TEMPORARY => Name(request.Id, version, "/users/ann"),
		SPACE => Room(request.Id, 1, 2, 3, 4, 5),
		COPY => Status(request.Id, OK),
		_ => ExtendedReply(request.Id, "pong"u8),
	};

	[Theory]
	[InlineData(HOME)]
	[InlineData(TEMPORARY)]
	[InlineData(SPACE)]
	[InlineData(COPY)]
	[InlineData(PING)]
	[Trait("Case", "TC-SFTPEXT-002")]
	public async Task ExtensionTheServerDoesNotOffer_IsUnsupportedAndSendsNothing(string operation)
	{
		// A server that offers another one only.
		await using FakeSftpServer server = Server(3, request => Usual(request, 3), "other@example.com");
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await CallAsync(client, operation, Token));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
		Assert.Contains(operation, failure.Message, StringComparison.Ordinal);
		Assert.Empty(server.Received(EXTENDED));
	}

	// Version 5 and 6 list extended requests in what they say they support.
	[Theory]
	[InlineData(5)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTPEXT-002")]
	public async Task ExtensionListedAsSupported_IsOffered(int version)
	{
		await using FakeSftpServer server = new() { Version = version };
		PeerDataWriter supported = new PeerDataWriter().WriteUInt32(0).WriteUInt32(0).WriteUInt32(0).WriteUInt32(0).WriteUInt32(0);

		if (version == 6)
		{
			// Block vectors, one attribute extension and one extended request.
			supported.WriteByte(0).WriteByte(1).WriteByte(0).WriteByte(1).WriteUInt32(1).WriteString("acl@example.com").WriteUInt32(1);
		}

		server.Extensions.Add((version == 6 ? "supported2" : "supported", supported.WriteString(COPY).ToArray()));
		server.Override = request => request.Type == EXTENDED ? [Status(request.Id, OK)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await client.CopyFileAsync("/a", "/b", cancellationToken: Token);
		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await CallAsync(client, "acl@example.com", Token));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
		Assert.Single(server.Received(EXTENDED));
	}

	[Theory]
	[InlineData(5)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTPEXT-002")]
	public async Task ListOfSupportedExtensionsThatIsCutShort_OpensNothing(int version)
	{
		await using FakeSftpServer server = new() { Version = version };
		PeerDataWriter supported = new PeerDataWriter().WriteUInt32(0).WriteUInt32(0).WriteUInt32(0).WriteUInt32(0).WriteUInt32(0);

		if (version == 6)
		{
			supported.WriteByte(0).WriteByte(1).WriteByte(0).WriteByte(1).WriteUInt32(0).WriteUInt32(uint.MaxValue);
		}
		else
		{
			supported.WriteUInt32(200);
		}

		server.Extensions.Add((version == 6 ? "supported2" : "supported", supported.ToArray()));

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await server.OpenClientAsync(Token));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}

	[Theory]
	[InlineData(HOME)]
	[InlineData(TEMPORARY)]
	[InlineData(SPACE)]
	[InlineData(COPY)]
	[InlineData(PING)]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task Request_HoldsTheNameAndTheFieldsOfTheExtension(string operation)
	{
		await using FakeSftpServer server = Server(3, request => Usual(request, 3));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await CallAsync(client, operation, Token);

		PeerDataWriter expected = new PeerDataWriter().WriteString(operation);
		_ = operation switch
		{
			HOME => expected.WriteString("ann"),
			SPACE => expected.WriteString("/a"),
			COPY => expected.WriteString("/a").WriteString("/b").WriteByte(0),
			PING => expected.WriteRaw("data"u8),
			_ => expected,
		};
		Assert.Equal(expected.ToArray(), Assert.Single(server.Received(EXTENDED)).Body);
	}

	[Theory]
	[InlineData(3)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTPEXT-016")]
	public async Task HomeAndTemporaryFolder_AreTheOneNameOfTheReply(int version)
	{
		await using FakeSftpServer server = Server(version, request => Name(request.Id, version, "/users/ann"));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		Assert.Equal("/users/ann", await client.GetHomeDirectoryAsync(string.Empty, Token));
		Assert.Equal("/users/ann", await client.CreateTemporaryDirectoryAsync(Token));
	}

	[Theory]
	[InlineData(HOME, 0)]
	[InlineData(HOME, 2)]
	[InlineData(TEMPORARY, 0)]
	[InlineData(SPACE, 1)]
	[InlineData(COPY, 1)]
	[Trait("Case", "TC-SFTPEXT-016")]
	public async Task ReplyOfAnotherKind_EndsTheSession(string operation, int names)
	{
		await using FakeSftpServer server = Server(3, request => Name(request.Id, 3, [.. Enumerable.Repeat("/x", names)]));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await CallAsync(client, operation, Token));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
		Assert.True(await server.ClientClosedAsync(Token));
	}

	// A status of OK is no path and no room.
	[Theory]
	[InlineData(HOME)]
	[InlineData(TEMPORARY)]
	[InlineData(SPACE)]
	[Trait("Case", "TC-SFTPEXT-016")]
	public async Task StatusOkWhereAValueIsDue_EndsTheSession(string operation)
	{
		await using FakeSftpServer server = Server(3, request => Status(request.Id, OK));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await CallAsync(client, operation, Token));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}

	[Theory]
	[InlineData(HOME, 3U, SshSftpStatusCode.PermissionDenied)]
	[InlineData(SPACE, 2U, SshSftpStatusCode.NoSuchFile)]
	[InlineData(COPY, 4U, SshSftpStatusCode.Failure)]
	[InlineData(PING, 8U, SshSftpStatusCode.OperationUnsupported)]
	[Trait("Case", "TC-SFTPEXT-001")]
	public async Task StatusOfTheServer_IsTheFailureOfTheCall(string operation, uint code, SshSftpStatusCode status)
	{
		await using FakeSftpServer server = Server(3, request => Status(request.Id, code));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await CallAsync(client, operation, Token));

		Assert.Equal(status, failure.Status);
		await client.RemoveFileAsync("/a", Token);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-016")]
	public async Task NameThatIsNotUtf8_IsNotReturnedAsAPath()
	{
		await using FakeSftpServer server = Server(3, request => new PeerDataWriter().WriteByte(NAME).WriteUInt32(request.Id).WriteUInt32(1)
			.WriteString([0x2F, 0xFF]).WriteString("x").WriteUInt32(0).ToArray());
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await client.GetHomeDirectoryAsync("ann", Token));

		Assert.Equal(SshSftpStatusCode.InvalidFilename, failure.Status);
	}

	[Theory]
	[InlineData(false, 0)]
	[InlineData(true, 1)]
	[Trait("Case", "TC-SFTPEXT-019")]
	public async Task Copy_SaysWhetherItOverwrites(bool overwrite, byte sent)
	{
		await using FakeSftpServer server = Server(3, request => Status(request.Id, OK));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await client.CopyFileAsync("/a", "/b", overwrite, Token);

		Assert.Equal(sent, Assert.Single(server.Received(EXTENDED)).Body[^1]);
	}

	[Theory]
	[InlineData(3)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTPEXT-015")]
	public async Task Room_IsReadWithZeroAsUnknown(int version)
	{
		ulong[] values = [ulong.MaxValue, 0, 3, 0, 4096];
		await using FakeSftpServer server = Server(version, request => Room(request.Id, values));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpSpace space = await client.GetSpaceAsync("/a", Token);
		values = [0, 2, 0, 4, 0];
		SshSftpSpace other = await client.GetSpaceAsync("/a", Token);

		Assert.Equal((ulong.MaxValue, null, 3UL, null, 4096U), Values(space));
		Assert.Equal((null, 2UL, null, 4UL, null), Values(other));

		static (ulong?, ulong?, ulong?, ulong?, uint?) Values(SshSftpSpace room) => (room.BytesOnDevice, room.UnusedBytesOnDevice,
			room.BytesAvailableToUser, room.UnusedBytesAvailableToUser, room.BytesPerAllocationUnit);
	}

	// Version 6 passes over what follows the fields; an earlier one does not.
	[Theory]
	[InlineData(3, 35, false)]
	[InlineData(3, 36, true)]
	[InlineData(3, 37, false)]
	[InlineData(6, 35, false)]
	[InlineData(6, 37, true)]
	[Trait("Case", "TC-SFTPEXT-015")]
	public async Task RoomOfAnotherLength_IsABadMessage(int version, int length, bool read)
	{
		await using FakeSftpServer server = Server(version, request => ExtendedReply(request.Id, new byte[length]));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		Exception? failure = await Record.ExceptionAsync(async () => await client.GetSpaceAsync("/a", Token));

		Assert.Equal(read ? null : SshSftpStatusCode.BadMessage, ((SshSftpException?)failure)?.Status);

		// The reply was one to the request, so the session goes on.
		await client.RemoveFileAsync("/a", Token);
	}

	[Theory]
	[InlineData(3, (byte)201)]
	[InlineData(3, (byte)102)]
	[InlineData(3, (byte)103)]
	[InlineData(3, (byte)104)]
	[InlineData(6, (byte)105)]
	[InlineData(4, (byte)210)]
	[InlineData(6, (byte)255)]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task ReplyToAConsumersRequest_IsHandedOverAsItIs(int version, byte type)
	{
		// Nothing a packet of its type would have to hold: what follows the identifier is the extension's.
		byte[] content = [1, 2, 3];
		await using FakeSftpServer server = Server(version, request => new PeerDataWriter().WriteByte(type).WriteUInt32(request.Id).WriteRaw(content).ToArray());
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpExtensionReply reply = await client.SendExtensionRequestAsync(PING, ReadOnlyMemory<byte>.Empty, Token);

		Assert.Equal(type, reply.PacketType);
		Assert.Equal(content, reply.Data.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task StatusOkToAConsumersRequest_IsItsReply()
	{
		await using FakeSftpServer server = Server(3, request => Status(request.Id, OK));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpExtensionReply reply = await client.SendExtensionRequestAsync(PING, ReadOnlyMemory<byte>.Empty, Token);

		Assert.Equal(STATUS, reply.PacketType);
		Assert.Equal(new PeerDataWriter().WriteUInt32(OK).WriteString("text").WriteString("").ToArray(), reply.Data.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task LateReplyToACancelledRequestOfAConsumer_IsPassedOver()
	{
		await using FakeSftpServer server = Server(3, request => Status(request.Id, OK));
		server.Override = request => request.Type == EXTENDED ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using CancellationTokenSource impatient = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task<SshSftpExtensionReply> waiting = client.SendExtensionRequestAsync(PING, ReadOnlyMemory<byte>.Empty, impatient.Token).AsTask();
		FakeRequest asked = await server.NextAsync(EXTENDED, Token);
		await impatient.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
		await server.SendAsync(ExtendedReply(asked.Id, "late"u8), Token);

		await client.RemoveFileAsync("/a", Token);
	}

	// A packet that only a client sends is no reply, and version 3 has no packet types of an extension's own.
	[Theory]
	[InlineData(3, OPEN)]
	[InlineData(6, EXTENDED)]
	[InlineData(3, (byte)210)]
	[InlineData(6, (byte)99)]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task ReplyOfATypeThatIsNone_EndsTheSession(int version, byte type)
	{
		await using FakeSftpServer server = Server(version, request => new PeerDataWriter().WriteByte(type).WriteUInt32(request.Id).WriteString("a").ToArray());
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await CallAsync(client, PING, Token));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
		Assert.True(await server.ClientClosedAsync(Token));
	}

	[Theory]
	[InlineData("ping")]
	[InlineData(COPY)]
	[InlineData("version-select")]
	[Trait("Case", "TC-SFTPEXT-029")]
	public async Task NameWithoutADomain_IsNotTheConsumers(string name)
	{
		await using FakeSftpServer server = Server(3, request => Status(request.Id, OK), name);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await Assert.ThrowsAsync<ArgumentException>(async () => await client.SendExtensionRequestAsync(name, ReadOnlyMemory<byte>.Empty, Token));

		Assert.Empty(server.Received(EXTENDED));
	}
}
