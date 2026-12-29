// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>The <c>serve</c> command: hosts a server from a configuration file until it is canceled.</summary>
internal static class ServerCommand
{
	private const string OWNER = "GoldBull.Apps.Cli.Ssh";

	// How long connections have to end of their own accord.
	private static readonly TimeSpan _drainTime = TimeSpan.FromSeconds(5);

	/// <summary>Runs the command.</summary>
	/// <param name="commandLine">The command line.</param>
	/// <param name="terminal">Where secrets come from and the output goes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the server.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code.</returns>
	public static async Task<int> RunAsync(CommandLine commandLine, ICliTerminal terminal, CancellationToken cancellationToken)
	{
		if (commandLine.Positionals.Count > 0)
		{
			return SshApplication.Usage(terminal, "The command takes options only.");
		}

		List<ISshPrivateKey> hostKeys = [];
		// Kept with accounts, where the server reads the files again when it starts.
		List<char[]> passphrases = [];

		try
		{
			ServerConfiguration configuration;

			try
			{
				configuration = await ServerConfiguration.LoadAsync(commandLine.Value("--config")!, cancellationToken).ConfigureAwait(false);
				bool accepted = commandLine.Has("--accept-weak");

				foreach (string weak in configuration.WeakSettings)
				{
					await terminal.Error.WriteLineAsync($"{(accepted ? "warning" : "error")}: {ServerText.EscapeLocal(weak)}").ConfigureAwait(false);
				}

				if (!accepted && configuration.WeakSettings.Any())
				{
					await terminal.Error.WriteLineAsync("error: give --accept-weak to start with weak settings.").ConfigureAwait(false);

					return ExitCodes.USAGE_ERROR;
				}

				if (configuration.PrivilegeProblem(Environment.IsPrivilegedProcess) is { } problem)
				{
					throw new InvalidDataException(problem);
				}

				await ReadHostKeysAsync(configuration, hostKeys, passphrases, terminal, cancellationToken).ConfigureAwait(false);
				await CheckKeyStoresAsync(configuration, cancellationToken).ConfigureAwait(false);
			}
			catch (InvalidDataException exception)
			{
				await terminal.Error.WriteLineAsync($"error: {ServerText.EscapeLocal(exception.Message)}").ConfigureAwait(false);

				return ExitCodes.USAGE_ERROR;
			}

			try
			{
				return await ServeAsync(configuration, hostKeys, passphrases, terminal, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (configuration.UsesAccounts
				&& exception is InvalidOperationException or OptionsValidationException or AggregateException)
			{
				// What accounts need of this computer, such as root and the service account, is checked at the start.
				await terminal.Error.WriteLineAsync($"error: {ServerText.EscapeLocal(exception.Message)}").ConfigureAwait(false);

				return ExitCodes.USAGE_ERROR;
			}
		}
		finally
		{
			hostKeys.ForEach(static key => key.Dispose());
			passphrases.ForEach(static passphrase => Array.Clear(passphrase));
		}
	}

	private static async Task ReadHostKeysAsync(
		ServerConfiguration configuration,
		List<ISshPrivateKey> hostKeys,
		List<char[]> passphrases,
		ICliTerminal terminal,
		CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		services.AddSsh();
		ServiceProvider provider = services.BuildServiceProvider();

		await using (provider.ConfigureAwait(false))
		{
			ISshRegistry registry = provider.GetRequiredService<ISshRegistry>();

			foreach (string path in configuration.HostKeys)
			{
				try
				{
					(ISshPrivateKey key, char[] passphrase) =
						await IdentityFile.ReadWithPassphraseAsync(path, registry, terminal, cancellationToken).ConfigureAwait(false);
					hostKeys.Add(key);
					passphrases.Add(passphrase);
				}
				catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SshException)
				{
					throw new InvalidDataException($"The host key {path} cannot be read: {exception.Message}", exception);
				}
			}
		}
	}

	// A store that cannot be used stops the start, not the first login.
	private static async Task CheckKeyStoresAsync(ServerConfiguration configuration, CancellationToken cancellationToken)
	{
		foreach (ServerUser user in configuration.Users)
		{
			if (user.AuthorizedKeys is not { } path)
			{
				continue;
			}

			try
			{
				_ = await new SshAuthorizedKeysFile(path).FindAsync(user.Name, cancellationToken).ConfigureAwait(false);
			}
			catch (SshException exception)
			{
				throw new InvalidDataException($"The authorizedKeys file {path} cannot be used: {exception.Message}", exception);
			}
		}
	}

	private static async Task<int> ServeAsync(
		ServerConfiguration configuration,
		List<ISshPrivateKey> hostKeys,
		List<char[]> passphrases,
		ICliTerminal terminal,
		CancellationToken cancellationToken)
	{
		ServerListener listener = new(configuration.Addresses, configuration.Port);

		await using (listener.ConfigureAwait(false))
		{
			ServiceProvider provider = Services(configuration, hostKeys, passphrases, listener).BuildServiceProvider();

			await using (provider.ConfigureAwait(false))
			{
				provider.GetService<IStartupValidator>()?.Validate();
				IHostedService[] services = [.. provider.GetServices<IHostedService>()];

				foreach (IHostedLifecycleService check in services.OfType<IHostedLifecycleService>())
				{
					await check.StartingAsync(cancellationToken).ConfigureAwait(false);
				}

				foreach (IHostedService service in services)
				{
					await service.StartAsync(cancellationToken).ConfigureAwait(false);
				}

				foreach (System.Net.EndPoint endPoint in listener.EndPoints)
				{
					await terminal.Out.WriteLineAsync($"listening on {endPoint}").ConfigureAwait(false);
				}

				await terminal.Out.FlushAsync(CancellationToken.None).ConfigureAwait(false);
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

				using (CancellationTokenSource deadline = new(_drainTime))
				{
					await provider.GetRequiredService<ISshServerControl>().DrainAsync(deadline.Token).ConfigureAwait(false);
				}

				foreach (IHostedService service in services)
				{
					await service.StopAsync(CancellationToken.None).ConfigureAwait(false);
				}

				return ExitCodes.SUCCESS;
			}
		}
	}

	/// <summary>Builds the services of a process that a server with accounts starts for one of its connections.</summary>
	/// <returns>The services, with the same accounts, subsystem, handlers and forwarding as the server's own.</returns>
	public static IServiceProvider ChildServices()
	{
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();

		if (OperatingSystem.IsLinux())
		{
			AddAccounts(builder, rootAccounts: []);
		}

		return services.BuildServiceProvider();
	}

	// The same in the server and in its processes: what differs between them would stop the start. The files are those the
	// account reaches, from its home folder.
	[SupportedOSPlatform("linux")]
	private static void AddAccounts(ISshServerBuilder builder, IReadOnlyList<string> rootAccounts)
	{
		builder.UseOperatingSystemAccounts(OWNER, options =>
		{
			foreach (string name in rootAccounts)
			{
				options.PrivilegedAccounts.Add(name);
			}
		});
		builder.UseTerminalHandler(OWNER);
		builder.ConfigureChannels(static channels => channels.AddSftpServer(OWNER, static options => options.Enabled = true));
		builder.ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding(OWNER));
	}

	private static ServiceCollection Services(
		ServerConfiguration configuration,
		List<ISshPrivateKey> hostKeys,
		List<char[]> passphrases,
		ServerListener listener)
	{
		ServerAccess access = new(configuration);
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.UseListener(OWNER, listener);

		for (int i = 0; i < hostKeys.Count; i++)
		{
			// With accounts the server is given the file, so that its start check covers the owner and the folders.
			if (configuration.UsesAccounts)
			{
				builder.AddHostKeyFile(OWNER, $"host-key-{i}", configuration.HostKeys[i], passphrases[i]);
			}
			else
			{
				builder.AddHostKey(OWNER, $"host-key-{i}", hostKeys[i]);
			}
		}

		builder.AddAuthorizationPolicy(OWNER, OWNER, access);
		builder.AddPathPolicy(OWNER, OWNER, access);
		builder.UseAuthenticationPolicy(OWNER, access);
		builder.ConfigureForwarding(forwarding =>
		{
			if (configuration.UsesAccounts)
			{
				forwarding.AddForwardingPolicy(OWNER, OWNER, provider => access.ForAccounts(provider.GetRequiredService<ISshAccountProvider>()));
			}
			else
			{
				forwarding.AddForwardingPolicy(OWNER, OWNER, access);
			}
		});

		if (configuration.UsesAccounts && OperatingSystem.IsLinux())
		{
			AddAccounts(builder, [.. configuration.Users.Where(static rule => rule.Group is null).Select(static rule => rule.Name)]);

			// An account with user id 0 logs in only where a rule names it.
			services.Configure<SshServerOptions>(static options => options.AllowAdministratorLogin = true);

			return services;
		}

		builder.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(OWNER, access));

		// Without the protocol a forwarding would be an unknown channel type, not a refused one.
		builder.ConfigureForwarding(forwarding => forwarding.AddTcpForwarding(OWNER));

		if (configuration.LegacyAlgorithms)
		{
			builder.ConfigureAlgorithms(static algorithms => algorithms.AddLegacyAlgorithms(OWNER));
		}

		if (configuration.Users.Any(static user => user.SftpRoot is not null))
		{
			Dictionary<string, string> roots = configuration.Users
				.Where(static user => user.SftpRoot is not null)
				.ToDictionary(static user => user.Name, static user => user.SftpRoot!, StringComparer.Ordinal);
			builder.ConfigureChannels(channels =>
			{
				channels.AddSftpServer(OWNER, static options => options.Enabled = true);
				channels.UseSftpFileSystem(OWNER, new SshSftpLocalFileSystemProvider(user => roots[user]));
			});
		}

		if (configuration.Users.Any(static user => user.Shell || user.Exec))
		{
			builder.UseTerminalHandler(OWNER);
		}

		return services;
	}
}
