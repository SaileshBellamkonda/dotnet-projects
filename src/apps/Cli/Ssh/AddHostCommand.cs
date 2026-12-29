// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>The <c>add-host</c> command: records the host key of a server that has the fingerprint given.</summary>
internal static class AddHostCommand
{
	/// <summary>Runs the command.</summary>
	/// <param name="commandLine">The command line.</param>
	/// <param name="terminal">Where the output goes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code.</returns>
	public static async Task<int> RunAsync(CommandLine commandLine, ICliTerminal terminal, CancellationToken cancellationToken)
	{
		if (!Destination.TryParse(commandLine.Positionals[0], withUser: false, out Destination? destination))
		{
			return SshApplication.Usage(terminal, "The server is named as HOST[:PORT].");
		}

		CapturedKey captured = new();
		ServiceCollection services = new();
		services.AddSshClient();
		ServiceProvider provider = services.BuildServiceProvider();

		await using (provider.ConfigureAwait(false))
		{
			try
			{
				// The key is judged before any authentication, and this verifier trusts none, so the connection ends there.
				ISshConnection connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(
					new SshConnectionIdentity
					{
						HostName = destination.HostName,
						Port = destination.Port,
						UserName = "add-host",
						HostTrust = new SshHostTrust { Verifier = captured },
						Credentials = new SshCredentialSet { Methods = [] },
					},
					cancellationToken).ConfigureAwait(false);
				await connection.DisposeAsync().ConfigureAwait(false);
			}
			catch (SshHostKeyException) when (captured.Key is not null)
			{
				// Expected: the key is here now.
			}
		}

		if (captured.Key is not { } key)
		{
			await terminal.Error.WriteLineAsync("error: the server presented no host key.").ConfigureAwait(false);

			return ExitCodes.CONNECTION_FAILED;
		}

		string fingerprint = SshFingerprint.Sha256(key.Blob.Span);

		if (!string.Equals(fingerprint, commandLine.Value("--fingerprint"), StringComparison.Ordinal))
		{
			await terminal.Error.WriteLineAsync($"error: the server has the fingerprint {fingerprint}; nothing is stored.").ConfigureAwait(false);

			return ExitCodes.CONNECTION_FAILED;
		}

		return await StoreAsync(commandLine.Value("--known-hosts")!, destination, key, terminal, cancellationToken).ConfigureAwait(false);
	}

	private static async Task<int> StoreAsync(string path, Destination destination, SshPublicKey key, ICliTerminal terminal, CancellationToken cancellationToken)
	{
		SshKnownHostsFile file = new(Path.GetFullPath(path));
		IReadOnlyList<SshKnownHost> entries = await file.FindAsync(destination.HostName, destination.Port, cancellationToken).ConfigureAwait(false);

		if (entries.Any(entry => entry.Kind == SshKnownHostKind.Revoked && Holds(entry, key)))
		{
			await terminal.Error.WriteLineAsync("error: this key is recorded as revoked.").ConfigureAwait(false);

			return ExitCodes.CONNECTION_FAILED;
		}

		if (entries.Any(entry => entry.Kind == SshKnownHostKind.Trusted && Holds(entry, key)))
		{
			await terminal.Out.WriteLineAsync("The key is recorded already.").ConfigureAwait(false);

			return ExitCodes.SUCCESS;
		}

		SshKnownHost added = new() { HostName = destination.HostName, Port = destination.Port, Key = key, Kind = SshKnownHostKind.Trusted };

		// A server has one key of a type, so an earlier one of the same type is no longer to be trusted.
		if (entries.FirstOrDefault(entry => entry.Kind == SshKnownHostKind.Trusted && entry.Key.KeyType == key.KeyType) is { } earlier
			&& await file.ReplaceAsync(earlier, added, cancellationToken).ConfigureAwait(false))
		{
			await terminal.Out.WriteLineAsync("The recorded key of this server is replaced.").ConfigureAwait(false);
		}
		else
		{
			await file.AddAsync(added, cancellationToken).ConfigureAwait(false);
			await terminal.Out.WriteLineAsync("The key is recorded.").ConfigureAwait(false);
		}

		return ExitCodes.SUCCESS;
	}

	private static bool Holds(SshKnownHost entry, SshPublicKey key) => entry.Key.Blob.Span.SequenceEqual(key.Blob.Span);

	private sealed class CapturedKey : ISshHostKeyVerifier
	{
		public SshPublicKey? Key { get; private set; }

		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
		{
			Key = context.HostKey;

			return ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Unknown });
		}
	}
}
