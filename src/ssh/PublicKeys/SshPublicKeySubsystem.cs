// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;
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
	: ISshSubsystem, ISshUserScoped
{
	public string Name => name;

	public static ISshAuthorizedKeyStore? KeyStore(IServiceProvider services, string? builderName, SshPublicKeySubsystemOptions options) =>
		options.KeyStore ?? (builderName is null
			? services.GetService<ISshAuthorizedKeyStore>()
			: services.GetKeyedService<ISshAuthorizedKeyStore>(builderName));

	public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
	{
		SshPublicKeySubsystemOptions options = services.GetRequiredService<IOptionsMonitor<SshPublicKeySubsystemOptions>>()
			.Get(builderName ?? Options.DefaultName);

		// Whose keys these are is known from the request of a server only.
		if (request is not ISshServerSubsystemRequest server || Session(request, server, options) is not { } session)
		{
			return;
		}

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

	private SshPublicKeyServerSession? Session(
		ISshSubsystemRequest request,
		ISshServerSubsystemRequest server,
		SshPublicKeySubsystemOptions options)
	{
		// With accounts this process holds no keys: the monitor carries every request out.
		if (request is ISshAccountServiceRequest { ServesAccount: true } account)
		{
			return new SshPublicKeyServerSession(
				version,
				options.MaximumPacketLength,
				options.MaximumAttributesPerRequest,
				(call, cancellationToken) => AskAsync(account, call, cancellationToken));
		}

		// A login to an account is never served keys of this process.
		return server.User.Account is not null || KeyStore(services, builderName, options) is not { } keys
			? null
			: new SshPublicKeyServerSession(
				server.User.UserName,
				version,
				options,
				keys,
				builderName is null ? services.GetRequiredService<ISshRegistry>() : services.GetRequiredKeyedService<ISshRegistry>(builderName),
				gates,
				services.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.PublicKeys"),
				server.Audit);
	}

	private static async ValueTask<SshPublicKeyAnswer> AskAsync(
		ISshAccountServiceRequest account,
		SshPublicKeyCall call,
		CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> message = SshPublicKeyMessages.Write(call);

		return message.Length <= SshAccountServiceLimits.MAXIMUM_REQUEST
			&& await account.AskAsync(message, cancellationToken).ConfigureAwait(false) is { } reply
				? SshPublicKeyMessages.ReadAnswer(reply.Span)
				: new SshPublicKeyAnswer(SshPublicKeyStatus.GeneralFailure, []);
	}
}
