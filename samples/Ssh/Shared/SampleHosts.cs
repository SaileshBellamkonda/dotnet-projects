// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Security.Cryptography;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Keys;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Samples;

/// <summary>
/// The keys, the client and the folders a sample needs.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
internal static class SampleHosts
{
	/// <summary>The owner that the verbs of a sample record.</summary>
	public const string OWNER = "sample";

	/// <summary>The address of the servers of a sample.</summary>
	public const string ADDRESS = "127.0.0.1";

	/// <summary>Makes a new ECDSA key pair on nistp256, which lives as long as the program.</summary>
	/// <returns>The private key, which the caller disposes.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The private key owns the key it is given.")]
	public static SshEcdsaPrivateKey NewKey() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	/// <summary>Writes a known-hosts store that trusts the host key of each server.</summary>
	/// <param name="path">The file of the store.</param>
	/// <param name="hosts">The port and the host key of each server.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the store.</returns>
	public static async Task<SshKnownHostsFile> TrustAsync(
		string path,
		IReadOnlyList<(int Port, ISshSigner Key)> hosts,
		CancellationToken cancellationToken = default)
	{
		SshKnownHostsFile knownHosts = new(path);

		foreach ((int port, ISshSigner key) in hosts)
		{
			await knownHosts.AddAsync(new SshKnownHost { HostName = ADDRESS, Port = port, Kind = SshKnownHostKind.Trusted, Key = key.PublicKey }, cancellationToken).ConfigureAwait(false);
		}

		return knownHosts;
	}

	/// <summary>Builds a client.</summary>
	/// <param name="configure">Says how host keys are trusted and adds what else the sample needs.</param>
	/// <returns>The services of the client, which the caller disposes; the client is <see cref="ISshClient"/>.</returns>
	public static ServiceProvider BuildClient(Action<ISshClientBuilder> configure)
	{
		ServiceCollection services = new();
		configure(services.AddSshClient());
		ServiceProvider provider = services.BuildServiceProvider();
		provider.GetService<IStartupValidator>()?.Validate();

		return provider;
	}

	/// <summary>Describes a public key login at a server of the sample.</summary>
	/// <param name="port">The port of the server.</param>
	/// <param name="userName">The user.</param>
	/// <param name="key">The key the user logs in with.</param>
	/// <returns>The identity.</returns>
	public static SshConnectionIdentity Identity(int port, string userName, ISshSigner key) => new()
	{
		HostName = ADDRESS,
		Port = port,
		UserName = userName,
		Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(key)] },
	};

	/// <summary>Runs a command on a session channel of its own and reads what it writes.</summary>
	/// <param name="sessions">The session client.</param>
	/// <param name="connection">The connection.</param>
	/// <param name="command">The command line.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the output and the exit status.</returns>
	public static async Task<(string Output, uint? ExitStatus)> RunAsync(
		ISshSessionClient sessions,
		ISshConnection connection,
		string command,
		CancellationToken cancellationToken = default)
	{
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable channelRelease = channel.ConfigureAwait(false);
		ISshRemoteProgram program = await sessions.StartCommandAsync(channel, command, cancellationToken: cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable programRelease = program.ConfigureAwait(false);
		using StreamReader reader = new(channel.Stream);
		string output = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
		SshSessionExit exit = await program.Completion.WaitAsync(cancellationToken).ConfigureAwait(false);

		return (output.TrimEnd(), exit.ExitStatus);
	}

	/// <summary>Stops the sample when what it shows does not hold.</summary>
	/// <param name="condition">What has to hold.</param>
	/// <param name="message">What was expected.</param>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="condition"/> is <see langword="false"/>.</exception>
	public static void Expect([DoesNotReturnIf(false)] bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException($"The sample failed: {message}");
		}
	}
}
