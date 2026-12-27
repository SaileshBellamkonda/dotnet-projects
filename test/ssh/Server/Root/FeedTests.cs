// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Root;

/// <summary>The feed takes the front end's account and nobody else.</summary>
/// <remarks>Specification: none (GoldBull design); unix(7).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class FeedTests : IDisposable
{
	private readonly string _folder = RootSupport.FolderOfRoot();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc />
	public void Dispose()
	{
		if (Directory.Exists(_folder))
		{
			Directory.Delete(_folder, recursive: true);
		}
	}

	/// <summary>TC-FRONTEND-012: a peer of another account is refused, even one that may open any file.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-FRONTEND-012")]
	public async Task Feed_PeerOfAnotherAccount_IsRefused()
	{
		RootSupport.SkipUnlessRoot();
		string feed = Path.Combine(_folder, "feed");
		await using ServerHost host = await FrontEndServer.StartAsync(feed, new MemoryKeyStore(), Token);

		Assert.Equal(2, await FrontEndServer.ConnectAsync(account: null, feed, Token));
		Assert.Equal(3, await FrontEndServer.ConnectAsync("goldbull-other", feed, Token));
		Assert.Equal(0, await FrontEndServer.ConnectAsync(FrontEndServer.FRONT, feed, Token));
	}

	/// <summary>TC-FRONTEND-017: the front end has no user id of the server or of the network processes, by any name.</summary>
	/// <param name="account">The name of the front end account.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData("goldbull-ssh")]
	[InlineData("goldbull-alias")]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-FRONTEND-017")]
	public async Task Feed_UserIdOfTheNetworkProcesses_StopsTheStart(string account)
	{
		RootSupport.SkipUnlessRoot();

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(
			() => FrontEndServer.StartAsync(Path.Combine(_folder, "feed"), new MemoryKeyStore(), Token, account));

		Assert.Contains("user id", refused.Message, StringComparison.Ordinal);
	}

	/// <summary>TC-FRONTEND-013: a front end does not run as root.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-FRONTEND-013")]
	public async Task Relay_AsRoot_IsRefused()
	{
		RootSupport.SkipUnlessRoot();
		SshFrontEndRelay relay = new(new SshFrontEndRelayOptions { SocketPath = Path.Combine(_folder, "feed") });
		await using QueueListener web = new();
		await using InMemoryCarrier client = web.Connect();

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(
			async () => await relay.RelayAsync(await web.AcceptAsync(Token), Token));

		Assert.Contains("root", refused.Message, StringComparison.Ordinal);
	}

	/// <summary>TC-FRONTEND-014: a folder that others can write holds no feed.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-FRONTEND-014")]
	public async Task Feed_InAFolderOfOthers_StopsTheStart()
	{
		RootSupport.SkipUnlessRoot();
		File.SetUnixFileMode(_folder, (UnixFileMode)0x1FF);

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(
			() => FrontEndServer.StartAsync(Path.Combine(_folder, "feed"), new MemoryKeyStore(), Token));

		Assert.Contains("front end feed", refused.Message, StringComparison.Ordinal);
	}
}
