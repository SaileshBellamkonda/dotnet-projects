// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// Finds which of the registered servers is at the other end by its host key, and judges later keys by that entry.
/// </summary>
/// <remarks>
/// <para>
/// No unknown key policy is asked, and only a key the server signed with counts.
/// </para>
/// <para>
/// Specification: RFC 4251 sections 4.1 and 9.3.4; RFC 8071 section 3.1.
/// </para>
/// </remarks>
/// <param name="servers">The entries, each with a host trust.</param>
internal sealed class SshServerMatch(SshConnectionIdentity[] servers) : ISshHostKeyVerifier
{
	private (SshHostKeyContext Context, SshHostKeyVerification Verification)? _refused;

	/// <summary>Gets the entry whose trust accepted the key.</summary>
	public SshConnectionIdentity? Server { get; private set; }

	/// <summary>Gets the key the server was trusted with in the first key exchange.</summary>
	public SshPublicKey? Key { get; private set; }

	/// <summary>Gets a value indicating whether a key was refused.</summary>
	public bool Refused => _refused is not null;

	public async ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		SshHostKeyContext asked = Asked(context, hostName: string.Empty, port: 0);
		SshHostKeyVerification verification = new() { Decision = SshHostKeyDecision.Unknown };

		// A key that was not signed with may be anyone's copy of it.
		if (context.ServerProvedByKeyExchange)
		{
			verification = new SshHostKeyVerification { Decision = SshHostKeyDecision.Rejected };
		}
		else
		{
			foreach (SshConnectionIdentity server in Server is null ? servers : [Server])
			{
				SshHostKeyContext question = Asked(context, server.HostName, server.Port);
				SshHostKeyVerification answer = await server.HostTrust!.Verifier.VerifyAsync(question, cancellationToken).ConfigureAwait(false);

				if (answer.Decision == SshHostKeyDecision.Trusted)
				{
					Server = server;

					if (!context.IsReExchange)
					{
						Key = new SshPublicKey { KeyType = context.HostKey.KeyType, Blob = context.HostKey.Blob.ToArray() };
					}

					return answer;
				}

				if (Gravity(answer.Decision) > Gravity(verification.Decision))
				{
					(asked, verification) = (question, answer);
				}
			}
		}

		_refused = (asked, verification);

		return verification;
	}

	/// <summary>Gets the failure of the refused key.</summary>
	/// <param name="registry">What knows how a key of its type is fingerprinted.</param>
	/// <param name="cause">How the connection ended.</param>
	public SshHostKeyException Failure(ISshRegistry registry, Exception cause) =>
		SshHostKeyCheck.Failure(registry, _refused!.Value.Context, _refused.Value.Verification, cause);

	// What one entry is asked: the key under the name and port it was registered with.
	private static SshHostKeyContext Asked(SshHostKeyContext context, string hostName, int port) => new()
	{
		HostName = hostName,
		Port = port,
		HostKey = context.HostKey,
		Algorithm = context.Algorithm,
		RemoteEndPoint = context.RemoteEndPoint,
		IsReExchange = context.IsReExchange,
		ServerProvedByKeyExchange = context.ServerProvedByKeyExchange,
	};

	// Which refusal says most about the key.
	private static int Gravity(SshHostKeyDecision decision) => decision switch
	{
		SshHostKeyDecision.Unknown => 0,
		SshHostKeyDecision.Changed => 1,
		SshHostKeyDecision.Revoked => 3,
		_ => 2,
	};
}
