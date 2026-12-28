// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>Starts helper processes with the launcher of the network processes.</summary>
/// <remarks>
/// <para>
/// The launcher gives up gaining privileges (PR_SET_NO_NEW_PRIVS, prctl(2)) for every process it starts, except for one
/// of a role that says its programs may gain them (<see cref="ISshHelperProcessRole.MayGainPrivileges"/>).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshHelperProcessLauncher(IServiceProvider services) : ISshHelperProcessLauncher
{
	public async ValueTask<ISshHelperProcess> StartAsync(
		string role,
		SshHelperIdentity? identity,
		string? serverName,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(role);
		cancellationToken.ThrowIfCancellationRequested();

		if (!OperatingSystem.IsLinux())
		{
			throw new PlatformNotSupportedException("Helper processes run on Linux only.");
		}

		SshNetworkCommand command = Command(serverName);
		ISshHelperProcessRole? known = services.GetServices<ISshHelperProcessRole>().FirstOrDefault(candidate => candidate.Name == role);
		TimeSpan timeToClose = known?.TimeToClose ?? TimeSpan.Zero;
		SshNetworkProcess process = await SshNetworkLauncher
			.StartAsync(
				command.Path,
				SshNetworkArguments.Compose(command, SshNetworkArguments.HELPER + role, serverName, account: null),
				mayGainPrivileges: known?.MayGainPrivileges ?? false,
				timeToClose: timeToClose)
			.ConfigureAwait(false);

		try
		{
			await SshHelperPreamble.WriteAsync(process.Channel, identity, timeToClose, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			process.Kill();
			_ = process.DisposeAsync().AsTask();

			throw;
		}

		return new Helper(process);
	}

	public async ValueTask<ISshHelperProcess> StartAsUserAsync(
		string role,
		SafeAccessTokenHandle token,
		string? serverName,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(role);
		ArgumentNullException.ThrowIfNull(token);
		cancellationToken.ThrowIfCancellationRequested();

		if (!OperatingSystem.IsWindows())
		{
			throw new PlatformNotSupportedException("A process under a token is started on Windows only.");
		}

		ISshHelperProcessRole? known = services.GetServices<ISshHelperProcessRole>().FirstOrDefault(candidate => candidate.Name == role);

		ILogger? logger = services.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.Server");

		return await SshWindowsHelperProcess
			.StartAsync(
				Command(serverName),
				role,
				token,
				serverName,
				startsPrograms: known?.MayGainPrivileges ?? false,
				known?.TimeToClose ?? TimeSpan.Zero,
				code => SshServerLog.HelperFailed(logger, role, string.Create(CultureInfo.InvariantCulture, $"0x{code:X8}")),
				cancellationToken)
			.ConfigureAwait(false);
	}

	public string FindPamService(string? serverName) =>
		services.GetRequiredService<IOptionsMonitor<SshServerSeparationOptions>>().Get(serverName ?? Options.DefaultName).PamService;

	private SshNetworkCommand Command(string? serverName) =>
		services.GetRequiredService<IOptionsMonitor<SshServerSeparationOptions>>().Get(serverName ?? Options.DefaultName).Command
		?? SshNetworkCommand.Current();

	[SupportedOSPlatform("linux")]
	private sealed class Helper(SshNetworkProcess process) : ISshHelperProcess
	{
		public Stream Channel => process.Channel;

		public Task Exited => process.Exited;

		public int ProcessId => process.Id;

		public void Kill() => process.Kill();

		// Not awaited: a process that waits for a hung file system is not reaped, and holds nobody up for that.
		public ValueTask DisposeAsync()
		{
			_ = process.DisposeAsync().AsTask();

			return ValueTask.CompletedTask;
		}
	}
}
