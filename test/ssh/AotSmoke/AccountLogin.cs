// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Server.Separation;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Ssh.AotSmoke;

/// <summary>
/// A login of an operating system account through every process of a server: it needs root, PAM and the accounts of a
/// test container, or SYSTEM and a test account on Windows, so it is not part of the usual run. A separated server starts
/// this program again for each of them.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("windows")]
internal static class AccountLogin
{
	/// <summary>The first argument of this run: "account-login", the account and its password.</summary>
	public const string VERB = "account-login";

	/// <summary>Registers what the server and its child processes have alike.</summary>
	/// <param name="builder">The server.</param>
	public static void Configure(ISshServerBuilder builder) =>
		builder.UseOperatingSystemAccounts(SmokeServer.OWNER).UseTerminalHandler(SmokeServer.OWNER);

	/// <summary>Makes the services of a child process.</summary>
	/// <returns>The provider.</returns>
	public static IServiceProvider ChildServices()
	{
		ServiceCollection services = new();
		Configure(services.AddSshServer());

		return services.BuildServiceProvider();
	}

	/// <summary>Logs in with the password, runs a command that names the user and writes what it says.</summary>
	/// <param name="userName">The account.</param>
	/// <param name="password">Its password.</param>
	/// <param name="cancellationToken">A token that cancels the run.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit status of the command.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the key it is given.")]
	public static async Task<int> RunAsync(string userName, string password, CancellationToken cancellationToken)
	{
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		SmokeServer.Listener listener = new();
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		Configure(builder);
		builder.UseListener(SmokeServer.OWNER, listener);
		builder.AddHostKey(SmokeServer.OWNER, "test", hostKey);
		builder.AddAuthorizationPolicy(SmokeServer.OWNER, "smoke", new Allowing());
		await using ServiceProvider server = services.BuildServiceProvider();

		foreach (IHostedService service in server.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		await listener.Listening.WaitAsync(cancellationToken);

		try
		{
			return await RunCommandAsync(listener.Port, hostKey, userName, password, cancellationToken);
		}
		finally
		{
			foreach (IHostedService service in server.GetServices<IHostedService>())
			{
				await service.StopAsync(cancellationToken);
			}
		}
	}

	private static async Task<int> RunCommandAsync(
		int port,
		ISshPrivateKey hostKey,
		string userName,
		string password,
		CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		_ = services.AddSshClient();
		await using ServiceProvider provider = services.BuildServiceProvider();
		Client client = new(hostKey, password);
		await using ISshConnection connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = IPAddress.Loopback.ToString(),
				Port = port,
				UserName = userName,
				HostTrust = new SshHostTrust { Verifier = client },
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(client)] },
			},
			cancellationToken);
		await using ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, cancellationToken);
		await using ISshRemoteProgram program = await new SshSessionClient().StartCommandAsync(
			channel, OperatingSystem.IsWindows() ? "whoami" : "id", cancellationToken: cancellationToken);
		using MemoryStream said = new();
		await channel.Stream.CopyToAsync(said, cancellationToken);
		SshSessionExit exit = await program.Completion.WaitAsync(cancellationToken);
		await Console.Out.WriteLineAsync(Encoding.UTF8.GetString(said.ToArray()).TrimEnd());

		return exit.ExitStatus == 0 ? 0 : 1;
	}

	private sealed class Allowing : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	private sealed class Client(ISshPrivateKey hostKey, string password) : ISshHostKeyVerifier, ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(password.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);

		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification
			{
				Decision = hostKey.PublicKey.Blob.Span.SequenceEqual(context.HostKey.Blob.Span)
					? SshHostKeyDecision.Trusted
					: SshHostKeyDecision.Unknown,
			});
	}
}
