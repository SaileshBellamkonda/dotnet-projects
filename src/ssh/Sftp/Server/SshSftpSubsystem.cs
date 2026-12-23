// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
/// Specification: draft-ietf-secsh-filexfer-02 section 3.
/// </para>
/// </remarks>
internal sealed class SshSftpSubsystem(IServiceProvider services, string? name) : ISshSubsystem
{
	public const string NAME = "sftp";

	public string Name => NAME;

	public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
	{
		SshSftpServerOptions options = services.GetRequiredService<IOptionsMonitor<SshSftpServerOptions>>().Get(name ?? Options.DefaultName);
		ISshSftpFileSystemProvider? provider = name is null
			? services.GetService<ISshSftpFileSystemProvider>()
			: services.GetKeyedService<ISshSftpFileSystemProvider>(name);

		// Who asks, and what decides about their paths, is known from the request of a server only.
		if (!options.Enabled || provider is null || request is not ISshServerSubsystemRequest server)
		{
			return;
		}

		SshSftpServerLimits limits = SshSftpServerLimits.From(options);
		ILogger logger = services.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.Sftp.Server") ?? NullLogger.Instance;
		ISshSftpFileSystem files = await provider.OpenAsync(request.Connection, cancellationToken).ConfigureAwait(false);

		await using (files.ConfigureAwait(false))
		{
			SshSftpServerAccess access = new(files, server.PathPolicies, server.User, request.Connection, logger);
			ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
			SshSftpServerExtensions extensions = services.GetRequiredService<SshSftpExtensionCatalog>()
				.Resolve(services, name, limits.DisabledExtensions);
			SshSftpServerSession session = new(files, access, extensions, limits, logger);

			await using (session.ConfigureAwait(false))
			{
				await session.RunAsync(channel.Stream, cancellationToken).ConfigureAwait(false);
			}
		}
	}
}
