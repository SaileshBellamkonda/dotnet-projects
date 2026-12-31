// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// A server program in both modes. Started as a network process it does that work; started with "monitor" it ends with
// exit code 0. Specification: none (GoldBull design).

using GoldBull.Ssh.Agent;
using GoldBull.Ssh.PublicKeys;
using GoldBull.Ssh.Resume.Server;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Terminal;
using GoldBull.Ssh.Sftp.Server;
using GoldBull.Ssh.Tunnels.Tcp;
using GoldBull.Ssh.Tunnels.X11;

using Microsoft.Extensions.DependencyInjection;

// A test of a Windows network process that says nothing starts it with a file that is there by then.
if (Array.Find(args, static argument => argument.StartsWith(SeparationHostServices.SILENT_WHILE, StringComparison.Ordinal)) is { } silent
	&& File.Exists(silent[SeparationHostServices.SILENT_WHILE.Length..]))
{
	await Task.Delay(TimeSpan.FromSeconds(60)).ConfigureAwait(false);

	return 1;
}

// Else the first line of Main, as a server program has to have it.
if (await SshServerProcess.TryRunChildAsync(args, () => SeparationHostServices.Build(args)).ConfigureAwait(false))
{
	return Environment.ExitCode;
}

// A server that logs one account in and holds its session until it is killed.
if (args is ["session", var account])
{
	await SeparationHostSession.HoldAsync(account).ConfigureAwait(false);
}

// The exit code alone says which mode this was.
return args is ["monitor"] ? 0 : 1;

/// <summary>The services of the server that this program is.</summary>
internal static class SeparationHostServices
{
	/// <summary>A test starts the program with this to make its names differ from those of the monitor.</summary>
	public const string EXTRA_SUBSYSTEM = "--extra-subsystem";

	/// <summary>A test starts the program with this and a path to have it say nothing while a file is there.</summary>
	public const string SILENT_WHILE = "--silent-while=";

	/// <summary>A test starts the program with this to register a host key, which is never made.</summary>
	public const string HOST_KEY = "--host-key";

	/// <summary>A test starts the program with this for a server with operating system accounts.</summary>
	public const string ACCOUNTS = "--accounts";

	/// <summary>A test starts the program with this to have it make no services as root.</summary>
	public const string UNPRIVILEGED = "--unprivileged";

	/// <summary>A test starts the program with this to register a subsystem "own" that is not user-scoped.</summary>
	public const string OWN_SUBSYSTEM = "--own-subsystem";

	/// <summary>A test starts the program with this to register a user-scoped subsystem "own".</summary>
	public const string SCOPED_SUBSYSTEM = "--scoped-subsystem";

	/// <summary>A test starts the program with this to have it serve SFTP.</summary>
	public const string SFTP = "--sftp";

	/// <summary>A test starts the program with this to have it serve the public key subsystem.</summary>
	public const string PUBLIC_KEYS = "--publickeys";

	/// <summary>A test starts the program with this to have it resume sessions.</summary>
	public const string RESUME = "--resume";

	/// <summary>A test starts the program with this to have it forward TCP.</summary>
	public const string FORWARDING = "--forwarding";

	/// <summary>A test starts the program with this to have it forward agents and X11.</summary>
	public const string ENDPOINTS = "--endpoints";

	public static IServiceProvider Build(string[] args)
	{
		if (args.Contains(UNPRIVILEGED) && Environment.IsPrivilegedProcess)
		{
			throw new InvalidOperationException("The services were to be made without root.");
		}

		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		SeparationHostMirror.Apply(builder, args);

		if (args.Contains(EXTRA_SUBSYSTEM))
		{
			SeparationHostDifference.Apply(builder);
		}

		// The server that holds a session starts its helper without the option.
		if (args.Contains(ACCOUNTS) || args.Contains("helper:pam"))
		{
			builder.UseOperatingSystemAccounts("test");
		}

		// The process of an account, which runs the shells and commands of such a server.
		if (args.Contains("helper:user"))
		{
			builder.UseTerminalHandler("test");
		}

		// The network process parses the protocol; it has no path policy and no file system.
		// The process of an account is started by the PAM helper, without the options of the test.
		if (args.Contains(SFTP) || args.Contains("helper:user"))
		{
			builder.ConfigureChannels(channels => channels.AddSftpServer("test", static options => options.Enabled = true));
		}

		// The network process parses the requests; the server's process has the key store.
		if (args.Contains(PUBLIC_KEYS))
		{
			builder.ConfigureChannels(static channels => channels.AddPublicKeySubsystem("test"));
		}

		if (args.Contains(RESUME))
		{
			_ = builder.AddSessionResumeServer("test");
		}

		if (args.Contains(FORWARDING) || args.Contains("helper:user"))
		{
			builder.ConfigureForwarding(forwarding => forwarding.AddTcpForwarding("test"));
		}

		if (args.Contains(ENDPOINTS) || args.Contains("helper:user"))
		{
			builder.ConfigureForwarding(forwarding =>
			{
				_ = forwarding.AddAgentForwarding("test");
				_ = forwarding.AddX11Forwarding("test");
			});
		}

		// Registered here only, under the name of one the server of a test has, as a program may do by mistake.
		if (args.Contains(OWN_SUBSYSTEM) || args.Contains(SCOPED_SUBSYSTEM))
		{
			ISshSubsystem own = args.Contains(SCOPED_SUBSYSTEM) ? new ScopedSubsystem() : new OwnSubsystem();
			builder.ConfigureChannels(channels => channels.AddSubsystem("test", own));
		}

		if (args.Contains(HOST_KEY))
		{
			builder.AddHostKey("test", "test", static _ => throw new InvalidOperationException("A network process made a host key."));
		}

		return services.BuildServiceProvider();
	}
}

/// <summary>A server with operating system accounts, as far as the login of one account goes.</summary>
internal static class SeparationHostSession
{
	public static async Task HoldAsync(string userName)
	{
		ServiceCollection services = new();
		services.AddSshServer().UseOperatingSystemAccounts("test");
		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(false))
		{
			SshAccount found = (await provider.GetRequiredService<ISshAccountProvider>().FindAsync(userName).ConfigureAwait(false))!;
			ISshAccountLogin login = provider.GetRequiredService<ISshAccountPolicy>().BeginLogin();
			await using (login.ConfigureAwait(false))
			{
				string? refusal = await login
					.FindRefusalAsync(new SshAuthenticatedUser { UserName = found.Name, Account = found, Methods = ["publickey"] })
					.ConfigureAwait(false);
				Console.WriteLine(refusal ?? "open");
				await Task.Delay(Timeout.Infinite).ConfigureAwait(false);
			}
		}
	}
}

/// <summary>A subsystem named "own" that does not say it works as the user.</summary>
internal sealed class OwnSubsystem : ISshSubsystem
{
	public string Name => "own";

	public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
}

/// <summary>The same one, user-scoped.</summary>
internal sealed class ScopedSubsystem : ISshSubsystem, ISshUserScoped
{
	public string Name => "own";

	public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
}
