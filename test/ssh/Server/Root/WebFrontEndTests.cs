// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;

using GoldBull.Ssh.Carriers.WebSocket;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Separation;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Root;

/// <summary>A web server of its own account takes SSH over WebSocket for a server in another process.</summary>
/// <remarks>Specification: none (GoldBull design); RFC 6455.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class WebFrontEndTests : IDisposable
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

	/// <summary>TC-FRONTEND-015: a client logs in through the web server, which is not root and runs apart.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-FRONTEND-015")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The signer owns the key it is given.")]
	public async Task WebFrontEnd_Login_RunsACommand()
	{
		RootSupport.SkipUnlessRoot();
		string feed = Path.Combine(_folder, "feed");
		using SshEcdsaPrivateKey userKey = FrontEndHarness.UserKey();
		await using ServerHost host = await FrontEndServer.StartAsync(feed, new MemoryKeyStore().With(FrontEndHarness.USER, userKey.PublicKey), Token);
		ProcessStartInfo start = new("setpriv", [.. FrontEndServer.As(FrontEndServer.FRONT), FrontEndServer.Program, "serve", feed])
		{
			RedirectStandardOutput = true,
			WorkingDirectory = "/",
		};
		start.Environment["DOTNET_EnableDiagnostics"] = "0";
		using Process front = Process.Start(start)!;

		try
		{
			int port = await PortAsync(front);
			Assert.DoesNotContain(
				"Uid:\t0\t",
				await File.ReadAllTextAsync(string.Create(CultureInfo.InvariantCulture, $"/proc/{front.Id}/status"), Token),
				StringComparison.Ordinal);
			ServiceCollection services = new();
			ISshClientBuilder builder = services.AddSshClient();
			builder.ConfigureTransport(transport => transport.UseCarrierConnector(
				ServerHost.OWNER,
				new SshWebSocketCarrierConnector(new SshWebSocketClientOptions
				{
					Address = new Uri(string.Create(CultureInfo.InvariantCulture, $"ws://127.0.0.1:{port}/ssh")),
				})));
			builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(ServerHost.OWNER, new MemoryKnownHosts(
				new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = host.HostKey })));
			await using ServiceProvider provider = services.BuildServiceProvider();

			await using ISshConnection connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(
				new SshConnectionIdentity
				{
					HostName = "server.example",
					Port = 22,
					UserName = FrontEndHarness.USER,
					Credentials = FrontEndHarness.Credentials(userKey),
				},
				Token);

			Assert.Equal(FrontEndHarness.COMMAND, await FrontEndHarness.RunAsync(connection, Token));
		}
		finally
		{
			front.Kill(entireProcessTree: true);
			await front.WaitForExitAsync(CancellationToken.None);
		}
	}

	private static async Task<int> PortAsync(Process front)
	{
		while (await front.StandardOutput.ReadLineAsync(Token) is { } line)
		{
			if (line.StartsWith("listening ", StringComparison.Ordinal))
			{
				return int.Parse(line.AsSpan("listening ".Length), CultureInfo.InvariantCulture);
			}
		}

		throw new InvalidOperationException("The front end ended without listening.");
	}
}
