// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// What VERSION carries (draft-ietf-secsh-filexfer-05 section 4.4; draft-ietf-secsh-filexfer-13 sections 5.3 to 5.5)
// and the request that changes the version.
public sealed partial class ServerVersionTests
{
	// Appending, atomic appending, text, NOFOLLOW and delete on close, with the three bits of the disposition.
	private const uint BUILT_IN_OPEN_FLAGS = 0xC3F;

	// Bit n stands for the four lock flags that read as n: no lock at all, and the advisory locks.
	private const ushort BUILT_IN_LOCKS = 0xFE01;

	private sealed record Supported(uint Attributes, uint AttributeBits, uint OpenFlags, uint Access, uint LongestRead, ushort OpenLocks, ushort Locks, uint AttributeExtensions);

	private static Supported ReadSupported2(byte[] data)
	{
		PeerDataReader body = new(data);
		uint attributes = body.ReadUInt32();
		uint bits = body.ReadUInt32();
		uint open = body.ReadUInt32();
		uint access = body.ReadUInt32();
		uint longest = body.ReadUInt32();
		ushort openLocks = (ushort)((body.ReadByte() << 8) | body.ReadByte());
		ushort locks = (ushort)((body.ReadByte() << 8) | body.ReadByte());
		uint attributeExtensions = body.ReadUInt32();
		uint extensions = body.ReadUInt32();

		for (uint left = extensions; left > 0; left--)
		{
			_ = body.ReadString();
		}

		Assert.Equal(0, body.Remaining);

		return new Supported(attributes, bits, open, access, longest, openLocks, locks, attributeExtensions);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-028")]
	public async Task Supported2_SaysWhatTheBuiltInFilesDo()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);

		(_, SftpReply version) = await InitializeAsync(host, 6);
		Supported supported = ReadSupported2(Extensions(version)["supported2"]);

		// The size and the permissions can be set; no owner can be named and no extension is known.
		Assert.Equal(0x5U, supported.Attributes & 0x8000_0085);
		Assert.Equal(0U, supported.AttributeBits);
		Assert.Equal(BUILT_IN_OPEN_FLAGS, supported.OpenFlags);
		Assert.Equal((ushort)1, supported.OpenLocks);
		Assert.Equal(BUILT_IN_LOCKS, supported.Locks);
		Assert.Equal(0U, supported.AttributeExtensions);
		Assert.NotEqual(0U, supported.LongestRead);
	}

	// The server cannot know what a consumer's file system does, which answers for itself when it is asked.
	[Fact]
	[Trait("Case", "TC-SFTP6-028")]
	public async Task Supported2_LeavesAConsumersFilesToAnswer()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = new MemoryFiles() });

		(_, SftpReply version) = await InitializeAsync(host, 6);
		Supported supported = ReadSupported2(Extensions(version)["supported2"]);

		Assert.Equal((ushort)0xFFFF, supported.OpenLocks);
		Assert.Equal((ushort)0xFFFF, supported.Locks);
		// Going around access lists stays off unless the settings name it.
		Assert.Equal(BUILT_IN_OPEN_FLAGS, supported.OpenFlags);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-027")]
	public async Task SupportedOfVersion5_HasTheFlagsOfThatVersion()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);

		(_, SftpReply version) = await InitializeAsync(host, 5);
		PeerDataReader body = new(Extensions(version)["supported"]);

		Assert.Equal(0x5U, body.ReadUInt32() & 0x8000_0085);
		Assert.Equal(0U, body.ReadUInt32());
		// Without what only version 6 has.
		Assert.Equal(0x3FU, body.ReadUInt32());
		Assert.NotEqual(0U, body.ReadUInt32());
		Assert.NotEqual(0U, body.ReadUInt32());

		// The names of the extended requests end the list, without a count.
		List<string> names = [];

		while (body.Remaining > 0)
		{
			names.Add(body.ReadText());
		}

		Assert.Contains("copy-file", names);
	}

	[Theory]
	[Trait("Case", "TC-SFTP6-004")]
	[InlineData(3, 6, "3,4,5,6")]
	[InlineData(3, 4, "3,4")]
	[InlineData(4, 4, null)]
	public async Task Versions_ListWhatIsServed(int oldest, int newest, string? expected)
	{
		SftpHostSettings settings = new()
		{
			Options = options =>
			{
				options.MinimumVersion = oldest;
				options.MaximumVersion = newest;
			},
		};
		await using SftpHost host = await SftpHost.StartAsync(Token, settings);

		(_, SftpReply version) = await InitializeAsync(host, 6);
		Dictionary<string, byte[]> extensions = Extensions(version);

		Assert.Equal(expected, extensions.TryGetValue("versions", out byte[]? listed) ? Encoding.UTF8.GetString(listed) : null);
		Assert.Equal(newest >= 6, extensions.ContainsKey("supported2"));
	}

	// Text passes as it is, so the line end is that of the system the server runs on.
	[Fact]
	[Trait("Case", "TC-SFTP6-011")]
	public async Task Newline_IsThatOfTheServer()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);

		(_, SftpReply version) = await InitializeAsync(host, 4);

		Assert.Equal(Environment.NewLine, Encoding.UTF8.GetString(Extensions(version)["newline"]));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-004")]
	public async Task SelectSentWithTheFirstRequests_ChangesHowTheyAreRead()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		(SftpClient client, _) = await InitializeAsync(host, 3);

		uint select = await client.SendAsync(EXTENDED, Token, fields => fields.WriteString("version-select").WriteString("6"));
		uint stat = await client.SendAsync(STAT, Token, fields => fields.WriteString("a").WriteUInt32(0));

		SftpReply selected = await client.ReceiveAsync(Token);
		SftpReply described = await client.ReceiveAsync(Token);
		Assert.Equal((select, OK), (selected.Id, selected.Status));
		Assert.Equal((stat, ATTRS), (described.Id, described.Type));
		Assert.Equal(1, SftpFileAttributes.Read(described.Read(), 6).Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-006")]
	public async Task SecondSelect_FailsAndCloses()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);
		(SftpClient client, _) = await InitializeAsync(host, 3);
		Assert.Equal(OK, (await SelectAsync(client, "6")).Status);

		Assert.Equal(FAILURE, (await SelectAsync(client, "3")).Status);
		Assert.Equal(0, await client.ReadToCloseAsync(Token));
	}

	// Switched off, the list is not sent, and a select is one of a version that was not listed.
	[Fact]
	[Trait("Case", "TC-SFTP6-005")]
	public async Task DisabledVersionSelect_IsNotListedAndCloses()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Options = options => options.DisabledExtensions.Add("version-select") });
		(SftpClient client, SftpReply version) = await InitializeAsync(host, 3);
		Assert.DoesNotContain("versions", Extensions(version).Keys);

		Assert.NotEqual(OK, (await SelectAsync(client, "6")).Status);
		Assert.Equal(0, await client.ReadToCloseAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-005")]
	public async Task DisabledVendorId_IsNotAnnounced()
	{
		SshSftpVendorId vendor = new() { VendorName = "Example", ProductName = "Files", ProductVersion = "1.2", BuildNumber = 42 };
		SftpHostSettings settings = new()
		{
			Options = options =>
			{
				options.VendorId = vendor;
				options.DisabledExtensions.Add("vendor-id");
			},
		};
		await using SftpHost host = await SftpHost.StartAsync(Token, settings);

		(_, SftpReply version) = await InitializeAsync(host, 6);

		Assert.DoesNotContain("vendor-id", Extensions(version).Keys);
	}
}
