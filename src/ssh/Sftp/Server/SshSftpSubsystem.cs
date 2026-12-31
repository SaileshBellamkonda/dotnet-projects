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

/// <summary>The <c>sftp</c> subsystem of one server.</summary>
/// <remarks>
/// <para>
/// A request is refused, by ending before it is accepted, when the server is not enabled, has no file system, or the
/// request is not one of a server. Each session gets a file system of its own from the provider and copies the settings.
/// </para>
/// <para>
/// On a server with operating system accounts the session forwards every file operation to the monitor and judges nothing;
/// without that way no file of an account is served.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 3.
/// </para>
/// </remarks>
internal sealed class SshSftpSubsystem(IServiceProvider services, string? name) : ISshSubsystem, ISshUserScoped
{
	public const string NAME = "sftp";

	public string Name => NAME;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The counting file system has nothing of its own to dispose of; the one it counts is disposed of.")]
	public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
	{
		SshSftpServerOptions options = services.GetRequiredService<IOptionsMonitor<SshSftpServerOptions>>().Get(name ?? Options.DefaultName);
		ISshSftpFileSystemProvider? provider = name is null
			? services.GetService<ISshSftpFileSystemProvider>()
			: services.GetKeyedService<ISshSftpFileSystemProvider>(name);

		// Who asks, and what decides about their paths, is known from the request of a server only.
		if (!options.Enabled || request is not ISshServerSubsystemRequest server)
		{
			return;
		}

		bool account = request is ISshAccountServiceRequest { ServesAccount: true };

		// A login to an account is never served files of this process.
		if (!account && (provider is null || server.User.Account is not null))
		{
			return;
		}

		SshSftpServerLimits limits = SshSftpServerLimits.From(options);
		ILogger logger = services.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.Sftp.Server") ?? NullLogger.Instance;
		ISshSftpFileSystem files = account
			? await SshSftpRemoteFileSystem.CreateAsync(
				((ISshAccountServiceRequest)request).AskAsync, locks: null, server.User.UserName, cancellationToken).ConfigureAwait(false)
			: await provider!.OpenAsync(request.Connection, cancellationToken).ConfigureAwait(false);

		await using (files.ConfigureAwait(false))
		{
			string user = server.User.UserName;
			// The monitor counts and delays what is done to the files of an account.
			using SshSftpQuota? quota = account ? null : QuotaFor(services, Of<ISshSftpQuotaLedger>(), options, user, files);
			ISshSftpFileSystem counted = quota is null ? files : new SshSftpQuotaFileSystem(files, quota);
			using ISshSftpBandwidthSession bandwidth = account
				? new Unlimited()
				: Of<ISshSftpBandwidthLimiter>().Open(
					user,
					new SshSftpBandwidth(options.MaximumBytesPerSecondPerSession, options.MaximumBytesPerSecondPerUser, options.BandwidthBurstBytes));
			SshSftpServerAccess access = new(counted, server.PathPolicies, server.User, request.Connection, server.Approver, server.Audit, logger)
			{
				JudgedElsewhere = account,
				Middleware = request as ISshServerMiddlewareSlot,
			};
			ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
			SshSftpServerExtensions extensions = services.GetRequiredService<SshSftpExtensionCatalog>()
				.Resolve(services, name, limits.DisabledExtensions);
			SshSftpServerSession session = new(counted, access, extensions, limits, bandwidth, logger);

			await using (session.ConfigureAwait(false))
			{
				// RFC 4254 section 6.10: a client takes the outcome of a session from its exit status.
				if (await session.RunAsync(channel.Stream, cancellationToken).ConfigureAwait(false))
				{
					await ReportSuccessAsync(channel, cancellationToken).ConfigureAwait(false);
				}
			}
		}
	}

	private static async Task ReportSuccessAsync(ISshChannel channel, CancellationToken cancellationToken)
	{
		try
		{
			_ = await channel
				.SendRequestAsync(SshSessionRequests.Exit(new SshSessionExit { ExitStatus = 0 }), cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Exception exception) when (channel.Closed.IsCompleted || exception is ObjectDisposedException or SshException)
		{
			// The channel went first; there is nobody left to tell.
		}
	}

	private T Of<T>()
		where T : class => name is null ? services.GetRequiredService<T>() : services.GetRequiredKeyedService<T>(name);

	// Nothing is counted where the settings set no quota and the ledger is the built-in one, which has none of its own.
	public static SshSftpQuota? QuotaFor(
		IServiceProvider services,
		ISshSftpQuotaLedger ledger,
		SshSftpServerOptions options,
		string user,
		ISshSftpFileSystem files)
	{
		if (options.MaximumBytesPerUser is null && options.MaximumFilesPerUser is null && ledger is SshSftpQuotaLedger)
		{
			return null;
		}

		SshSftpUsage limit = new(options.MaximumBytesPerUser ?? long.MaxValue, options.MaximumFilesPerUser ?? long.MaxValue);

		return new SshSftpQuota(ledger, user, files, limit, services.GetRequiredService<SshSftpQuotaGates>());
	}

	private sealed class Unlimited : ISshSftpBandwidthSession
	{
		public ValueTask WaitAsync(long bytes, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public void Dispose()
		{
		}
	}
}
