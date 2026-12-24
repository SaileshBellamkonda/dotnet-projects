// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Net.Sockets;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>The <c>sftp get</c>, <c>sftp put</c> and <c>sftp ls</c> commands.</summary>
internal static class SftpCommand
{
	// The end of the name a file has until it is whole; folder transfers of the library pass such names over.
	private const string PARTIAL_SUFFIX = ".sftp-part";

	private static readonly SearchValues<char> _separators = SearchValues.Create("/\\\0");

	/// <summary>Runs one of the commands.</summary>
	/// <param name="commandLine">The command line.</param>
	/// <param name="terminal">Where secrets come from and the output goes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code.</returns>
	public static async Task<int> RunAsync(CommandLine commandLine, ICliTerminal terminal, CancellationToken cancellationToken)
	{
		if (!Destination.TryParse(commandLine.Positionals[0], withUser: true, out Destination? destination))
		{
			return SshApplication.Usage(terminal, "The server is named as USER@HOST[:PORT].");
		}

		if (commandLine.Positionals.Skip(1).Any(static path => path.Length == 0))
		{
			return SshApplication.Usage(terminal, "A path is empty.");
		}

		if (RefusedBeforeConnecting(commandLine) is { } refusal)
		{
			await terminal.Error.WriteLineAsync($"error: {refusal}").ConfigureAwait(false);

			return ExitCodes.OPERATION_FAILED;
		}

		ServiceCollection services = new();
		services.AddSshClient();
		ServiceProvider provider = services.BuildServiceProvider();

		await using (provider.ConfigureAwait(false))
		{
			ISshPrivateKey? identity = null;

			try
			{
				if (commandLine.Value("--identity") is { } path)
				{
					identity = await ReadIdentityAsync(path, provider.GetRequiredService<ISshRegistry>(), terminal, cancellationToken).ConfigureAwait(false);
				}

				return await ConnectAndRunAsync(provider, commandLine, destination, identity, terminal, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				(identity as IDisposable)?.Dispose();
			}
		}
	}

	private static string? RefusedBeforeConnecting(CommandLine commandLine)
	{
		if (commandLine.Command == "sftp put" && !File.Exists(commandLine.Positionals[1]))
		{
			return "there is no local file to upload.";
		}

		if (commandLine.Command == "sftp get"
			&& !commandLine.Has("--overwrite")
			&& Path.Exists(commandLine.Positionals[2]))
		{
			return "the local destination is there already; give --overwrite to replace it.";
		}

		return null;
	}

	private static async Task<ISshPrivateKey> ReadIdentityAsync(
		string path,
		ISshRegistry registry,
		ICliTerminal terminal,
		CancellationToken cancellationToken)
	{
		string text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
		char[] passphrase = text.Contains("ENCRYPTED", StringComparison.Ordinal)
			? await terminal.ReadSecretAsync("Passphrase of the key: ", cancellationToken).ConfigureAwait(false) ?? []
			: [];

		try
		{
			return SshPrivateKeyFile.Parse(text, registry, passphrase);
		}
		finally
		{
			Array.Clear(passphrase);
		}
	}

	private static async Task<int> ConnectAndRunAsync(
		ServiceProvider provider,
		CommandLine commandLine,
		Destination destination,
		ISshPrivateKey? identity,
		ICliTerminal terminal,
		CancellationToken cancellationToken)
	{
		SshConnectionIdentity server = new()
		{
			HostName = destination.HostName,
			Port = destination.Port,
			UserName = destination.UserName,
			HostTrust = new SshHostTrust
			{
				Verifier = new SshKnownHostVerifier(new SshKnownHostsFile(Path.GetFullPath(commandLine.Value("--known-hosts")!))),
			},
			Credentials = new SshCredentialSet
			{
				Methods = identity is null
					? [new SshPasswordAuthenticationMethod(new TerminalPassword(terminal))]
					: [new SshPublicKeyAuthenticationMethod(identity)],
			},
		};

		ISshConnection connection;

		try
		{
			connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(server, cancellationToken).ConfigureAwait(false);
		}
		catch (SshHostKeyChangedException exception)
		{
			await terminal.Error.WriteLineAsync(
				$"error: the host key of the server changed to {exception.Fingerprint}; the recorded one is {exception.KnownFingerprint}.").ConfigureAwait(false);

			return ExitCodes.CONNECTION_FAILED;
		}
		catch (SshHostKeyException exception)
		{
			await terminal.Error.WriteLineAsync(
				$"error: the host key is not trusted. Its fingerprint is {exception.Fingerprint}; compare it and record it with add-host.").ConfigureAwait(false);

			return ExitCodes.CONNECTION_FAILED;
		}
		catch (SshAuthenticationException exception)
		{
			await ReportAsync(terminal, commandLine, "authentication failed", exception).ConfigureAwait(false);

			return ExitCodes.AUTHENTICATION_FAILED;
		}
		catch (Exception exception) when (exception is SshException or SocketException or IOException or TimeoutException)
		{
			await ReportAsync(terminal, commandLine, "no connection", exception).ConfigureAwait(false);

			return ExitCodes.CONNECTION_FAILED;
		}

		await using (connection.ConfigureAwait(false))
		{
			try
			{
				SshSftpClientFactory factory = new(new SshSftpClientOptions { Enabled = true });
				ISshSftpClient client = await factory.OpenAsync(connection, cancellationToken).ConfigureAwait(false);

				await using (client.ConfigureAwait(false))
				{
					return commandLine.Command switch
					{
						"sftp ls" => await ListAsync(client, commandLine.Positionals[1], terminal, cancellationToken).ConfigureAwait(false),
						"sftp put" => await PutAsync(client, commandLine, terminal, cancellationToken).ConfigureAwait(false),
						_ => await GetAsync(client, commandLine, terminal, cancellationToken).ConfigureAwait(false),
					};
				}
			}
			catch (Exception exception) when (exception is SshException or IOException)
			{
				// The end of a connection shows as whatever was waiting at the time.
				bool lost = IsLost(exception) || connection.Closed.IsCompleted;

				await ReportAsync(terminal, commandLine, lost ? "the connection was lost" : Status(exception), exception).ConfigureAwait(false);

				return lost ? ExitCodes.CONNECTION_FAILED : ExitCodes.OPERATION_FAILED;
			}
		}
	}

	private static bool IsLost(Exception? exception)
	{
		for (; exception is not null; exception = exception.InnerException)
		{
			if (exception is SshDisconnectedException
				or SshSftpException { Status: SshSftpStatusCode.ConnectionLost or SshSftpStatusCode.NoConnection })
			{
				return true;
			}
		}

		return false;
	}

	// The name of the status code a request failed with.
	private static string Status(Exception? exception)
	{
		for (; exception is not null; exception = exception.InnerException)
		{
			if (exception is SshSftpException failure)
			{
				return failure.Status.ToString();
			}
		}

		return "the operation failed";
	}

	// Messages can hold text of the server, so all of them are escaped.
	private static async Task ReportAsync(ICliTerminal terminal, CommandLine commandLine, string what, Exception exception)
	{
		string path = exception is SshSftpTransferException { RemotePath.Length: > 0 } transfer ? $" ({transfer.RemotePath})" : string.Empty;

		await terminal.Error.WriteLineAsync($"error: {what}: {ServerText.Escape(exception.Message + path)}").ConfigureAwait(false);

		if (!commandLine.Has("--verbose"))
		{
			return;
		}

		for (Exception? cause = exception.InnerException; cause is not null; cause = cause.InnerException)
		{
			await terminal.Error.WriteLineAsync($"  {cause.GetType().Name}: {ServerText.Escape(cause.Message)}").ConfigureAwait(false);
		}
	}

	private static async Task<int> ListAsync(ISshSftpClient client, string remote, ICliTerminal terminal, CancellationToken cancellationToken)
	{
		await foreach (SshSftpEntry entry in client.ReadDirectoryAsync(remote, cancellationToken).ConfigureAwait(false))
		{
			if (entry.Name is "." or "..")
			{
				continue;
			}

			char type = entry.Attributes.Type switch
			{
				SshSftpFileType.Directory => 'd',
				SshSftpFileType.SymbolicLink => 'l',
				SshSftpFileType.Regular => '-',
				_ => '?',
			};
			string size = entry.Attributes.Size?.ToString(CultureInfo.InvariantCulture) ?? "?";

			await terminal.Out.WriteLineAsync($"{type} {size,12} {ServerText.Escape(entry.Name)}").ConfigureAwait(false);
		}

		return ExitCodes.SUCCESS;
	}

	private static async Task<int> GetAsync(ISshSftpClient client, CommandLine commandLine, ICliTerminal terminal, CancellationToken cancellationToken)
	{
		string remote = commandLine.Positionals[1];
		string local = Path.GetFullPath(commandLine.Positionals[2]);

		if (commandLine.Has("--recursive"))
		{
			if (await ReportUnsafeNamesAsync(client, remote, terminal, cancellationToken).ConfigureAwait(false))
			{
				return ExitCodes.OPERATION_FAILED;
			}

			await client.DownloadDirectoryAsync(remote, local, options: null, progress: null, cancellationToken).ConfigureAwait(false);

			return ExitCodes.SUCCESS;
		}

		string partial = $"{local}.{Path.GetRandomFileName()}{PARTIAL_SUFFIX}";

		try
		{
			FileStream destination = new(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1, useAsync: true);

			await using (destination.ConfigureAwait(false))
			{
				_ = await client.DownloadAsync(remote, destination, options: null, progress: null, cancellationToken).ConfigureAwait(false);
			}

			File.Move(partial, local, commandLine.Has("--overwrite"));
		}
		finally
		{
			// Gone after a successful move; File.Delete takes a missing file.
			File.Delete(partial);
		}

		return ExitCodes.SUCCESS;
	}

	// The library stops at the first name it cannot use; the names of the folder asked for are all reported.
	private static async Task<bool> ReportUnsafeNamesAsync(ISshSftpClient client, string remote, ICliTerminal terminal, CancellationToken cancellationToken)
	{
		bool found = false;

		await foreach (SshSftpEntry entry in client.ReadDirectoryAsync(remote, cancellationToken).ConfigureAwait(false))
		{
			string name = entry.Name;

			if (name.AsSpan().ContainsAny(_separators) || (name.Length > 1 && name[1] == ':' && char.IsAsciiLetter(name[0])))
			{
				await terminal.Error.WriteLineAsync(
					$"error: the server listed a name that cannot be used here: {ServerText.Escape(name)}").ConfigureAwait(false);
				found = true;
			}
		}

		return found;
	}

	private static async Task<int> PutAsync(ISshSftpClient client, CommandLine commandLine, ICliTerminal terminal, CancellationToken cancellationToken)
	{
		string local = commandLine.Positionals[1];
		string remote = commandLine.Positionals[2];
		bool overwrite = commandLine.Has("--overwrite");

		if (!overwrite && await IsThereAsync(client, remote, cancellationToken).ConfigureAwait(false))
		{
			await terminal.Error.WriteLineAsync("error: the remote destination is there already; give --overwrite to replace it.").ConfigureAwait(false);

			return ExitCodes.OPERATION_FAILED;
		}

		// Written beside the destination and renamed when whole. Without the overwrite option the rename refuses a file
		// that appeared in between.
		string partial = $"{remote}.{Path.GetRandomFileName()}{PARTIAL_SUFFIX}";
		bool renamed = false;
		FileStream source = new(local, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, useAsync: true);

		await using (source.ConfigureAwait(false))
		{
			try
			{
				_ = await client.UploadAsync(source, partial, options: null, progress: null, cancellationToken).ConfigureAwait(false);
				await client.RenameAsync(partial, remote, overwrite ? SshSftpRenameOptions.Overwrite : SshSftpRenameOptions.None, cancellationToken).ConfigureAwait(false);
				renamed = true;
			}
			finally
			{
				if (!renamed)
				{
					await TryRemoveAsync(client, partial).ConfigureAwait(false);
				}
			}
		}

		return ExitCodes.SUCCESS;
	}

	private static async Task<bool> IsThereAsync(ISshSftpClient client, string remote, CancellationToken cancellationToken)
	{
		try
		{
			_ = await client.GetAttributesAsync(remote, followFinalLink: false, cancellationToken).ConfigureAwait(false);

			return true;
		}
		catch (SshSftpException failure) when (failure.Status is SshSftpStatusCode.NoSuchFile or SshSftpStatusCode.NoSuchPath)
		{
			return false;
		}
	}

	// The failure that brought us here is the one to report, so one of the removal is not.
	private static async Task TryRemoveAsync(ISshSftpClient client, string remote)
	{
		try
		{
			using CancellationTokenSource limit = new(TimeSpan.FromSeconds(5));
			await client.RemoveFileAsync(remote, limit.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is SshException or IOException or OperationCanceledException)
		{
			// Nothing was made, or the connection is gone.
		}
	}

	private sealed class TerminalPassword(ICliTerminal terminal) : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			terminal.ReadSecretAsync("Password: ", cancellationToken);

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}
}
