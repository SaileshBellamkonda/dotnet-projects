// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Root;

/// <summary>A network process runs as the service account and not as root.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class IdentityDropTests
{
	private const string USER = "alice";
	private const string COMMAND = "carried by nobody in particular";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-SEPARATION-064: every thread of a network process has the ids of the service account and nothing else.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-064")]
	public async Task IdentityDrop_EveryThread_IsTheServiceAccount()
	{
		RootSupport.SkipUnlessRoot();
		SshLinuxAccount account = RootSupport.Account();
		await using SshNetworkProcess process = await RootSupport.StartNetworkProcessAsync(client: null, Token);

		IReadOnlyList<string> threads = RootSupport.ThreadStatuses(process.Id);

		// The runtime has several threads; a change of one of them alone would pass for the first and fail for the others.
		Assert.True(threads.Count > 1);
		Assert.All(threads, status => Assert.Null(SshLinuxIdentity.Difference(status, account)));
		string ids = string.Create(CultureInfo.InvariantCulture, $"Uid:\t{account.User}\t{account.User}\t{account.User}\t{account.User}");
		Assert.All(threads, status => Assert.Contains(ids, status, StringComparison.Ordinal));
	}

	/// <summary>TC-SEPARATION-065: a client logs in and runs a command while its connection faces the service account.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-065")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The signer owns the key it is given.")]
	public async Task IdentityDrop_SeparatedServer_ServesAsTheServiceAccount()
	{
		RootSupport.SkipUnlessRoot();
		string marker = "--test-" + Guid.NewGuid().ToString("N");
		using SshEcdsaPrivateKey userKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		MemoryKeyStore authorized = new MemoryKeyStore().With(USER, userKey.PublicKey);
		await using ServerHost host = await ServerHost.StartAsync(Token, builder =>
		{
			builder.WithKeys(authorized);
			_ = builder.Services.Configure<SshServerOptions>(static options => options.PumpInProcessCarriers = true);
			_ = builder.Services.PostConfigure<SshServerSeparationOptions>(options =>
			{
				options.Enabled = true;
				options.KeepsIdentity = false;
				options.Command = new SshNetworkCommand(RootSupport.HostPath, []) { Suffix = [marker] };
			});
		});
		await using StoreClient client = new(
			host.Listener,
			new MemoryKnownHosts(new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = host.HostKey }));
		await using ISshConnection connection = await client.ConnectAsync(
			USER,
			new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(userKey)] },
			Token);

		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command(COMMAND), Token));
		using MemoryStream output = new();
		await session.Stream.CopyToAsync(output, Token);

		Assert.Equal(COMMAND, Encoding.UTF8.GetString(output.ToArray()));
		int process = Assert.Single(Processes(marker));
		Assert.All(RootSupport.ThreadStatuses(process), status => Assert.Null(SshLinuxIdentity.Difference(status, RootSupport.Account())));
	}

	private static IEnumerable<int> Processes(string marker) => Directory.GetDirectories("/proc")
		.Where(folder => int.TryParse(Path.GetFileName(folder), out _) && CommandLine(folder).Contains(marker, StringComparison.Ordinal))
		.Select(static folder => int.Parse(Path.GetFileName(folder), CultureInfo.InvariantCulture));

	private static string CommandLine(string folder)
	{
		try
		{
			return File.ReadAllText(Path.Combine(folder, "cmdline"));
		}
		catch (IOException)
		{
			return "";
		}
	}
}
