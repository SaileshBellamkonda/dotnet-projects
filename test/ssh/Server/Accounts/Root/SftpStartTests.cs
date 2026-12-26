// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Sftp.Client;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>Where SFTP of an account starts.</summary>
/// <remarks>Specification: draft-ietf-secsh-filexfer-02 section 6.11.</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class SftpStartTests
{
	/// <summary>TC-ACCOUNTS-124: a relative path starts in the home folder, and the whole tree is above it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-124")]
	public async Task SftpStart_RelativePath_IsInTheHome()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		await using LoginServer server = await SftpSessions.StartAsync();
		await using ISshSftpClient client = await SftpSessions.OpenAsync(server);
		string name = "start-" + Guid.NewGuid().ToString("N");

		Assert.Equal(KeyHomes.Home("goldbull-pam"), await client.GetRealPathAsync(".", token));
		await SftpSessions.WriteAsync(client, name, "here");
		Assert.True(File.Exists(KeyHomes.Home("goldbull-pam") + "/" + name));
		Assert.Equal("/", await client.GetRealPathAsync("../..", token));
		await client.RemoveFileAsync(name, token);
	}

	/// <summary>TC-ACCOUNTS-125: an account whose home is missing starts at the root.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-125")]
	public async Task SftpStart_MissingHome_IsTheRoot()
	{
		KeyHomes.SkipUnlessContainer();
		Directory.Move(KeyHomes.Home("goldbull-late"), KeyHomes.Home("goldbull-late.gone"));

		try
		{
			await using LoginServer server = await SftpSessions.StartAsync();
			await using ISshSftpClient client = await SftpSessions.OpenAsync(server, "goldbull-late");

			Assert.Equal("/", await client.GetRealPathAsync(".", TestContext.Current.CancellationToken));
		}
		finally
		{
			Directory.Move(KeyHomes.Home("goldbull-late.gone"), KeyHomes.Home("goldbull-late"));
		}
	}
}
