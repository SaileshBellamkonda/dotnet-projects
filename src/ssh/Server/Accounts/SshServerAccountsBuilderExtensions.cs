// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Server.Accounts.Linux;
using GoldBull.Ssh.Server.Accounts.Windows;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>The verb of operating system accounts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public static class SshServerAccountsBuilderExtensions
{
	private const string ACCOUNTS_SEAM = "operating-system-accounts";

	/// <summary>Makes the users of the server operating system accounts.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes its settings, or <see langword="null"/> to keep the defaults.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	/// <remarks>
	/// On Linux passwords are checked by PAM, whatever password verifier is registered, and every login is admitted by PAM's
	/// account check and session, with the service of the separated server. On Windows the system checks passwords and the
	/// account, and the process of the account runs under its token with its profile loaded; SFTP, where it is added, shows
	/// that profile folder. A
	/// program of such a server calls this both for the server and for the services of its child processes, and the accounts
	/// that log in have to be able to read the program's folder.
	/// <para>
	/// The server is separated, whatever its settings say, and needs root or, on Windows, to run as SYSTEM. Shells and commands run in a process of the
	/// logged-in account, with the handlers the services of that process hold: the program registers them in the callback
	/// it gives <c>SshServerProcess.TryRunChildAsync</c>. They never run in the server's process. A subsystem, channel or
	/// request handler or forwarding that does not work through the session of the user stops the start.
	/// </para>
	/// </remarks>
	public static ISshServerBuilder UseOperatingSystemAccounts(
		this ISshServerBuilder builder,
		string owner,
		Action<SshOperatingSystemAccountOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		IServiceCollection services = builder.Services;
		string? name = builder.Name;
		string optionsName = name ?? Options.DefaultName;
		OptionsBuilder<SshOperatingSystemAccountOptions> options = services.AddOptions<SshOperatingSystemAccountOptions>(optionsName);

		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		if (SshFeatureOperations.Add(builder, owner, ACCOUNTS_SEAM, "built-in", SshFeatureScope.Builder))
		{
			_ = services.AddOptions<SshServerOptions>(optionsName).ValidateOnStart();
			_ = services.AddSingleton<IValidateOptions<SshServerOptions>>(provider =>
				new SshAccountsStartCheck(optionsName, provider.GetRequiredService<IOptionsMonitor<SshOperatingSystemAccountOptions>>()));

			if (name is null)
			{
				_ = services.AddSingleton<ISshAuthorizedKeyStore>(provider => Keys(provider, name));
			}
			else
			{
				_ = services.AddKeyedSingleton<ISshAuthorizedKeyStore>(name, (provider, _) => Keys(provider, name));
			}

			if (name is null)
			{
				services.TryAddSingleton<ISshAccountProvider>(provider => Provider(provider, optionsName));
			}
			else
			{
				services.TryAddKeyedSingleton<ISshAccountProvider>(name, (provider, _) => Provider(provider, optionsName));
			}

			if (name is null)
			{
				services.TryAddSingleton<ISshAccountPolicy>(provider => Policy(provider, name));
			}
			else
			{
				services.TryAddKeyedSingleton<ISshAccountPolicy>(name, (provider, _) => Policy(provider, name));
			}
		}

		if (OperatingSystem.IsLinux())
		{
			services.TryAddEnumerable(ServiceDescriptor.Singleton<ISshHelperProcessRole, SshLinuxKeyReader>());
			services.TryAddEnumerable(ServiceDescriptor.Singleton<ISshHelperProcessRole, SshLinuxPamHelper>());
		}
		else if (OperatingSystem.IsWindows())
		{
			services.TryAddEnumerable(ServiceDescriptor.Singleton<ISshHelperProcessRole, SshWindowsKeyReaderRole>());
		}

		return builder;
	}

	private static ISshAuthorizedKeyStore Keys(IServiceProvider provider, string? name)
	{
		SshOperatingSystemAccountOptions options = Settings(provider, name);
		ISshAccountProvider accounts = Accounts(provider, name);
		ISshHelperProcessLauncher launcher = provider.GetRequiredService<ISshHelperProcessLauncher>();
		TimeProvider time = provider.GetService<TimeProvider>() ?? TimeProvider.System;

		return OperatingSystem.IsLinux()
			? new SshLinuxKeyReaderStore(accounts, launcher, options, name, provider.GetSshAuditRecorder(name), time)
			: OperatingSystem.IsWindows()
				? new SshWindowsKeyReader(accounts, options, launcher, name, provider.GetSshAuditRecorder(name), time)
				: throw Unsupported();
	}

	private static ISshAccountPolicy Policy(IServiceProvider provider, string? name)
	{
		SshOperatingSystemAccountOptions options = Settings(provider, name);
		ISshAccountProvider accounts = Accounts(provider, name);
		ISshHelperProcessLauncher launcher = provider.GetRequiredService<ISshHelperProcessLauncher>();

		return OperatingSystem.IsLinux()
			? new SshLinuxAccountPolicy(accounts, launcher, options, name)
			: OperatingSystem.IsWindows()
				? new SshWindowsAccountPolicy(
					accounts,
					options,
					launcher,
					name,
					provider.GetService<TimeProvider>(),
					provider.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.Server.Accounts"))
				: throw Unsupported();
	}

	private static ISshAccountProvider Provider(IServiceProvider provider, string optionsName)
	{
		SshOperatingSystemAccountOptions options = provider
			.GetRequiredService<IOptionsMonitor<SshOperatingSystemAccountOptions>>().Get(optionsName);

		return OperatingSystem.IsLinux()
			? new SshLinuxAccountProvider(options)
			: OperatingSystem.IsWindows() ? new SshWindowsAccountProvider(options) : throw Unsupported();
	}

	private static SshOperatingSystemAccountOptions Settings(IServiceProvider provider, string? name) =>
		provider.GetRequiredService<IOptionsMonitor<SshOperatingSystemAccountOptions>>().Get(name ?? Options.DefaultName);

	private static ISshAccountProvider Accounts(IServiceProvider provider, string? name) =>
		name is null ? provider.GetRequiredService<ISshAccountProvider>() : provider.GetRequiredKeyedService<ISshAccountProvider>(name);

	private static PlatformNotSupportedException Unsupported() => new("Operating system accounts are served on Linux and Windows.");
}
