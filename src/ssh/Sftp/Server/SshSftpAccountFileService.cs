// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Middleware;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>SFTP on a server with operating system accounts: the files are reached as the account.</summary>
/// <remarks>
/// <para>
/// The path policies, approval, quota, bandwidth, locks and audit of the server are applied in the monitor. The process of
/// the account opens the files: on Linux those of the whole system, starting in the home folder; on Windows those of the
/// profile folder of the account, which is "/" to the client. A file system provider of the host has no part in it, so a
/// server that registers one does not start; so does one whose quota the built-in ledger would count, which counts the
/// whole folder a user is served.
/// </para>
/// <para>Specification: draft-ietf-secsh-filexfer-02 sections 3 and 6.</para>
/// </remarks>
internal sealed class SshSftpAccountFileService(IServiceProvider services, string? name) : ISshAccountService
{
	// The monitor bounds what a client keeps open, and holds a few more for what it counts.
	private const int ACCOUNT_HANDLES = 4096;

	private readonly SshSftpLockTable _locks = new();

	private IServiceProvider Services => services;

	private string? Name => name;

	public string SubsystemName => SshSftpSubsystem.NAME;

	public bool UsesAccountProcess => true;

	private SshSftpServerOptions Settings => services.GetRequiredService<IOptionsMonitor<SshSftpServerOptions>>().Get(name ?? Options.DefaultName);

	private ILogger Logger => services.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.Sftp.Server") ?? NullLogger.Instance;

	public string? FindProblem(IServiceProvider provider)
	{
		ArgumentNullException.ThrowIfNull(provider);
		SshSftpServerOptions options = Settings;

		if (!options.Enabled)
		{
			return null;
		}

		// The process of an account would fail on the first login, and take the shells with it.
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			return "A server with operating system accounts serves SFTP on Linux and Windows only.";
		}

		if ((name is null ? provider.GetService<ISshSftpFileSystemProvider>() : provider.GetKeyedService<ISshSftpFileSystemProvider>(name)) is not null)
		{
			return "A server with operating system accounts serves SFTP from the files of the account and cannot use a file system provider.";
		}

		return (options.MaximumBytesPerUser is not null || options.MaximumFilesPerUser is not null) && Of<ISshSftpQuotaLedger>() is SshSftpQuotaLedger
			? "A server with operating system accounts needs a quota ledger of its own for a quota: the built-in one counts a whole folder."
			: null;
	}

	public ISshAccountServiceSession OpenForMonitor(SshAccountServiceContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		return new Enforcing(this, context);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "What is returned disposes of it.")]
	public ISshAccountServiceSession OpenForAccount(SshAuthenticatedUser user)
	{
		ArgumentNullException.ThrowIfNull(user);

		SshSftpLocalFileSystem files;

		if (OperatingSystem.IsWindows())
		{
			// Of the user of this process, whose profile is loaded; the server does not know the folder.
			string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);

			if (profile.Length == 0)
			{
				throw new IOException("The account has no profile folder.");
			}

			files = new(new SshSftpWindowsDisk(SshSftpWindowsDisk.Canonical(profile)), new SshSftpLockTable(), user.UserName);
		}
		else if (OperatingSystem.IsLinux())
		{
			files = new(new SshSftpLinuxDisk("/"), new SshSftpLockTable(), user.UserName);
			files.StartIn(user.Account?.HomeDirectory);
		}
		else
		{
			throw new PlatformNotSupportedException("Files of an account are served on Linux and Windows.");
		}

		return new SshSftpFileOperations(files, ACCOUNT_HANDLES, bandwidth: null, Logger);
	}

	private T Of<T>()
		where T : class => name is null ? services.GetRequiredService<T>() : services.GetRequiredKeyedService<T>(name);

	// What the monitor does for one connection, made at its first operation, when the process of the account can be asked.
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
	private sealed class Enforcing(SshSftpAccountFileService service, SshAccountServiceContext context) : ISshAccountServiceSession
	{
		private readonly SemaphoreSlim _opening = new(1, 1);
		private readonly CancellationTokenSource _ended = new();
		private SshSftpFileOperations? _operations;
		private SshSftpQuota? _quota;
		private ISshSftpBandwidthSession? _bandwidth;

		public async ValueTask<ReadOnlyMemory<byte>> HandleAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default)
		{
			// The monitor takes no word of the network process that the server serves SFTP at all.
			if (_operations is null && !service.Settings.Enabled)
			{
				return new SshSftpAccountReply { Status = SshSftpStatusCode.PermissionDenied }.Encode();
			}

			SshSftpFileOperations operations = await OpenAsync(cancellationToken).ConfigureAwait(false);

			return await operations.HandleAsync(request, cancellationToken).ConfigureAwait(false);
		}

		public async ValueTask DisposeAsync()
		{
			await _ended.CancelAsync().ConfigureAwait(false);

			if (_operations is not null)
			{
				await _operations.DisposeAsync().ConfigureAwait(false);
			}

			_quota?.Dispose();
			_bandwidth?.Dispose();
		}

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed of with this.")]
		private async ValueTask<SshSftpFileOperations> OpenAsync(CancellationToken cancellationToken)
		{
			await _opening.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				if (_operations is not null)
				{
					return _operations;
				}

				SshSftpServerOptions options = service.Settings;
				SshSftpServerLimits limits = SshSftpServerLimits.From(options);
				ILogger logger = service.Logger;
				string user = context.User.UserName;
				SshSftpRemoteFileSystem files = await SshSftpRemoteFileSystem.CreateAsync(
					async (asked, token) => await context.AskAccountAsync(asked, token).ConfigureAwait(false), service._locks, user, cancellationToken)
					.ConfigureAwait(false);
				_quota = SshSftpSubsystem.QuotaFor(service.Services, service.Of<ISshSftpQuotaLedger>(), options, user, files);
				ISshSftpFileSystem counted = files;

				if (_quota is not null)
				{
					counted = new SshSftpQuotaFileSystem(files, _quota) { Session = _ended.Token };
				}

				_bandwidth = service.Of<ISshSftpBandwidthLimiter>().Open(
					user,
					new SshSftpBandwidth(options.MaximumBytesPerSecondPerSession, options.MaximumBytesPerSecondPerUser, options.BandwidthBurstBytes));
				SshSftpServerAccess access = new(counted, context.PathPolicies, context.User, context.Connection, context.Approver, context.Audit, logger)
				{
					Middleware = context.Connection as ISshServerMiddlewareSlot,
				};
				SshSftpServerExtensions extensions = service.Services.GetRequiredService<SshSftpExtensionCatalog>()
					.Resolve(service.Services, service.Name, limits.DisabledExtensions);
				SshSftpServerSession enforcing = new(counted, access, extensions, limits, _bandwidth, logger);
				_operations = new SshSftpFileOperations(
					enforcing.Enforced(),
					limits.MaximumOpenHandles,
					_bandwidth,
					logger,
					enforcing.Enforced(follows: false),
					counted as SshSftpQuotaFileSystem,
					files);

				return _operations;
			}
			finally
			{
				_ = _opening.Release();
			}
		}
	}
}
