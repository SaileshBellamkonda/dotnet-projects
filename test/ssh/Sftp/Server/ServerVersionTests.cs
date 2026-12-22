// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>
/// Whether the subsystem starts, which version both sides use and what <c>VERSION</c> announces.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class ServerVersionTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ServerVersionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	/// <summary>Gets the extensions of a <c>VERSION</c>.</summary>
	private static Dictionary<string, byte[]> Extensions(SftpReply version)
	{
		PeerDataReader body = version.Read();
		Dictionary<string, byte[]> extensions = [];

		while (body.Remaining > 0)
		{
			string name = body.ReadText();
			extensions[name] = body.ReadString().ToArray();
		}

		return extensions;
	}

	/// <summary>Logs in, starts the subsystem and sends <c>INIT</c>.</summary>
	private async Task<(SftpClient Client, SftpReply Version)> InitializeAsync(SftpHost host, uint version)
	{
		SftpClient client = await host.LogInAsync(Token);
		Assert.True(await client.RequestSubsystemAsync(Token));

		return (client, await client.InitializeAsync(version, Token));
	}

	private Task<SftpReply> SelectAsync(SftpClient client, string version) =>
		client.ExtendedAsync("version-select", Token, fields => fields.WriteString(version));

	[Fact]
	[Trait("Case", "TC-SFTP3-001")]
	public async Task Version3_IsAnsweredWith3()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);

		(_, SftpReply version) = await InitializeAsync(host, 3);

		Assert.Equal(3U, version.Id);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-002")]
	public async Task DefaultSettings_RefuseTheSubsystem()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { DefaultOptions = true });
		SftpClient client = await host.LogInAsync(Token);

		Assert.False(await client.RequestSubsystemAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-005")]
	public async Task LowerVersionOfTheClient_Wins()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);

		(_, SftpReply version) = await InitializeAsync(host, 4);

		Assert.Equal(4U, version.Id);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-006")]
	public async Task RequestBeforeInit_ClosesTheSubsystem()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);
		SftpClient client = await host.LogInAsync(Token);
		Assert.True(await client.RequestSubsystemAsync(Token));

		await client.SendAsync(OPEN, Token, fields => fields.WriteString("a").WriteUInt32(FXF_READ).WriteUInt32(0));

		Assert.Equal(0, await client.ReadToCloseAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-007")]
	public async Task VersionBelow3_ClosesTheSubsystem()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);
		SftpClient client = await host.LogInAsync(Token);
		Assert.True(await client.RequestSubsystemAsync(Token));

		await client.SendPacketAsync(new PeerDataWriter().WriteByte(1).WriteUInt32(2).ToArray(), Token);

		Assert.Equal(0, await client.ReadToCloseAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-001")]
	public async Task Version4_UsesItsLayouts()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		(SftpClient client, SftpReply version) = await InitializeAsync(host, 4);

		Assert.Equal(4U, version.Id);
		Assert.Equal(1, (await client.StatAsync("a", Token)).Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-003")]
	public async Task ClientAboveTheHighestVersion_IsAnsweredWithIt()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Options = options => options.MaximumVersion = 4 });

		(_, SftpReply version) = await InitializeAsync(host, 6);

		Assert.Equal(4U, version.Id);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-004")]
	public async Task SelectOfAListedVersion_ChangesTheLayouts()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		(SftpClient client, SftpReply version) = await InitializeAsync(host, 3);
		Assert.Contains("6", Encoding.UTF8.GetString(Extensions(version)["versions"]).Split(','));

		Assert.Equal(OK, (await SelectAsync(client, "6")).Status);
		client.Version = 6;

		Assert.Equal(1, (await client.StatAsync("a", Token)).Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-005")]
	public async Task SelectOfAnUnlistedVersion_ClosesTheChannel()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);
		(SftpClient client, _) = await InitializeAsync(host, 3);

		await client.SendAsync(EXTENDED, Token, fields => fields.WriteString("version-select").WriteString("7"));

		// A status may still arrive; the channel then ends.
		_ = await client.ReadToCloseAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-006")]
	public async Task SelectAfterARequest_FailsAndCloses()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);
		(SftpClient client, _) = await InitializeAsync(host, 3);
		_ = await client.PathAsync(STAT, "/", Token);

		Assert.Equal(FAILURE, (await SelectAsync(client, "6")).Status);
		Assert.Equal(0, await client.ReadToCloseAsync(Token));
	}

	[Theory]
	[Trait("Case", "TC-SFTP6-027")]
	[Trait("Case", "TC-SFTP6-028")]
	[InlineData(5U, "supported")]
	[InlineData(6U, "supported2")]
	public async Task Version_CarriesWhatIsSupported(uint offered, string name)
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);

		(_, SftpReply version) = await InitializeAsync(host, offered);

		PeerDataReader supported = new(Extensions(version)[name]);
		Assert.NotEqual(0U, supported.ReadUInt32());
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-005")]
	public async Task VendorId_IsAnnounced()
	{
		SshSftpVendorId vendor = new() { VendorName = "Example", ProductName = "Files", ProductVersion = "1.2", BuildNumber = 42 };
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Options = options => options.VendorId = vendor });

		(_, SftpReply version) = await InitializeAsync(host, 6);

		PeerDataReader announced = new(Extensions(version)["vendor-id"]);
		Assert.Equal("Example", announced.ReadText());
		Assert.Equal("Files", announced.ReadText());
		Assert.Equal("1.2", announced.ReadText());
		Assert.Equal(42UL, announced.ReadUInt64());
	}
}
