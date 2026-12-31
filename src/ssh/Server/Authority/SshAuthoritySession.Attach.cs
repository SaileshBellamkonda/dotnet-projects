// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Authority;

// Whether the connection that asks may take the session over.
// Specification: RFC 4254 sections 5.1, 6.4 and 6.5.
internal sealed partial class SshAuthoritySession
{
	/// <summary>Judges whether a connection may take the session over.</summary>
	public async ValueTask<SshSessionAttachDecision> AuthorizeAttachAsync(
		SshServerConnection attaching,
		ISshConnection connection,
		CancellationToken cancellationToken)
	{
		if (SshServerRequestPipeline.Drains(attaching, SshChannelTypes.SESSION, session: true))
		{
			return SshSessionAttachDecision.Unavailable;
		}

		// Only the user that started the session, authenticated as then, may take it over.
		if (!SameLogin(attaching.User, User))
		{
			return SshSessionAttachDecision.Refused;
		}

		// Nothing that does not run yet is attached to.
		if (StartedWith is not SshRequest started)
		{
			return SshSessionAttachDecision.Unavailable;
		}

		SshAuthorizationRequest open = new()
		{
			Kind = SshAuthorizationKind.ChannelOpen,
			User = attaching.User,
			Connection = connection,
			ChannelType = SshChannelTypes.SESSION,
			Data = ReadOnlyMemory<byte>.Empty,
		};
		SshSessionAttachDecision decision = await SshServerRequestPipeline.JudgesAttachAsync(attaching, connection, open, forced: false, cancellationToken).ConfigureAwait(false);

		if (decision == SshSessionAttachDecision.Allowed)
		{
			decision = await SshServerRequestPipeline.JudgesAttachAsync(attaching, connection, Asking(attaching.User, connection, started), forced: false, cancellationToken).ConfigureAwait(false);
		}

		// As at the start: the policies are asked about what runs, besides what was asked.
		if (decision == SshSessionAttachDecision.Allowed
			&& started.Name is SshSessionRequestNames.EXEC or SshSessionRequestNames.SHELL
			&& SshKeyRestrictions.ForcedCommand(attaching.User.KeyOptions) is string command)
		{
			decision = await SshServerRequestPipeline.JudgesAttachAsync(attaching, connection, Asking(attaching.User, connection, SshSessionRequests.Command(command)), forced: true, cancellationToken)
				.ConfigureAwait(false);
		}

		// A refusal past the judges leaves the held session, as one that was not approved.
		return decision == SshSessionAttachDecision.Allowed && !await SshServerRequestPipeline.PassAsync(cancellationToken).ConfigureAwait(false)
			? SshSessionAttachDecision.NotApproved
			: decision;
	}

	/// <summary>Gets whether two logins are the same in all that the policies and the key restrictions judge them by.</summary>
	public static bool SameLogin(SshAuthenticatedUser one, SshAuthenticatedUser other) =>
		string.Equals(one.UserName, other.UserName, StringComparison.Ordinal)
		&& one.Methods.SequenceEqual(other.Methods, StringComparer.Ordinal)
		&& one.KeyFingerprints.SequenceEqual(other.KeyFingerprints, StringComparer.Ordinal)
		&& one.KeyOptions.SequenceEqual(other.KeyOptions);

	private static SshAuthorizationRequest Asking(SshAuthenticatedUser user, ISshConnection connection, SshRequest asked) => new()
	{
		Kind = SshAuthorizationKind.ChannelRequest,
		User = user,
		Connection = connection,
		ChannelType = SshChannelTypes.SESSION,
		RequestName = asked.Name,
		Target = SshAuthorizationTarget.Of(SshChannelTypes.SESSION, asked),
		Data = asked.Data,
	};
}
