// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Handlers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// One of the two subsystems, which differ in the version they offer.
/// </summary>
/// <remarks>
/// <para>
/// The server core has authorized the subsystem, and refused it to a restricted key, before this runs.
/// </para>
/// <para>
/// Specification: RFC 4819 section 3; RFC 7076 section 3.
/// </para>
/// </remarks>
internal sealed class SshPublicKeySubsystem(IServiceProvider services, string? builderName, string name, int version, SshPublicKeyGates gates)
	: ISshSubsystem
{
	public string Name => name;

	public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
	{
		SshPublicKeySubsystemOptions options = services.GetRequiredService<IOptionsMonitor<SshPublicKeySubsystemOptions>>()
			.Get(builderName ?? Options.DefaultName);
		ISshAuthorizedKeyStore? keys = options.KeyStore ?? (builderName is null
			? services.GetService<ISshAuthorizedKeyStore>()
			: services.GetKeyedService<ISshAuthorizedKeyStore>(builderName));

		// Whose keys these are is known from the request of a server only.
		if (keys is null || request is not ISshServerSubsystemRequest server)
		{
			return;
		}

		SshPublicKeyServerSession session = new(
			server.User.UserName,
			version,
			options,
			keys,
			builderName is null ? services.GetRequiredService<ISshRegistry>() : services.GetRequiredKeyedService<ISshRegistry>(builderName),
			gates,
			services.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.PublicKeys"),
			server.Audit);
		ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);

		await using (channel.ConfigureAwait(false))
		{
			try
			{
				await session.RunAsync(channel.Stream, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is SshException or EndOfStreamException)
			{
				// A peer that does not keep to the framing gets its channel closed; the connection stays.
			}
		}
	}
}
