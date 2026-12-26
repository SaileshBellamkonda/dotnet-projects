// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>The <c>password</c> method, with the change of a password.</summary>
/// <remarks>
/// <para>
/// Passwords are prepared as RFC 4013 says before the verifier sees them, and every buffer that held one is cleared when
/// the request is answered. The method needs an encrypted connection; a change also needs one that protects integrity.
/// </para>
/// <para>
/// An empty password reaches the verifier only where the authentication policy allows it for the user. A new password
/// that could never be sent again, one that is empty or that the preparation refuses, is asked for again.
/// </para>
/// <para>
/// Specification: RFC 4252 section 8; RFC 4013 section 2.
/// </para>
/// </remarks>
internal sealed class SshServerPasswordMethod(ISshPasswordVerifier verifier, ISshAuthenticationPolicy? policy) : ISshServerAuthenticationMethod
{
	private const byte PASSWORD_CHANGE_REQUEST = 60;

	/// <inheritdoc />
	public string Name => "password";

	/// <inheritdoc />
	public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality;

	/// <inheritdoc />
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [new SshMessageDeclaration(PASSWORD_CHANGE_REQUEST, SentByServer: true, MaximumCount: 1)];

	/// <inheritdoc />
	public async ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
		ISshServerAuthenticationContext context,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		SshPasswordFields? fields = SshAuthenticationFields.ParsePassword(context.RequestFields.Span);

		if (fields is null)
		{
			return new SshServerAuthenticationResult();
		}

		char[]? password = null;
		char[]? wanted = null;

		try
		{
			bool mayChange = context.Protection.HasFlag(SshTransportProtections.Integrity);

			if (fields.NewPassword is not null && !mayChange)
			{
				return new SshServerAuthenticationResult();
			}

			password = SshStringPreparation.Prepare(fields.Password.Span, stored: false);

			if (password is null || (password.Length == 0 && !await AllowsEmptyAsync(context, cancellationToken).ConfigureAwait(false)))
			{
				return Refused("The password is empty or cannot be used.");
			}

			SshPasswordAttempt attempt = new() { UserName = context.UserName, Password = password, RemoteEndPoint = context.RemoteEndPoint };
			SshPasswordVerification verification;
			// The passwords of operating system accounts are the system's to check.
			SshServerAuthenticationContext? server = context as SshServerAuthenticationContext;
			ISshPasswordVerifier check = server?.AccountLogin ?? verifier;

			if (fields.NewPassword is ReadOnlyMemory<char> next)
			{
				wanted = SshStringPreparation.Prepare(next.Span, stored: true);

				if (wanted is null || wanted.Length == 0)
				{
					return await AskForChangeAsync(context, "The new password cannot be used.", cancellationToken).ConfigureAwait(false);
				}

				verification = await check.ChangeAsync(attempt, wanted, cancellationToken).ConfigureAwait(false);
			}
			else
			{
				if (server?.AccountLogin is { } login)
				{
					// What the check waits for first is no part of the time a refusal takes.
					await login.PrepareAsync(context.RemoteEndPoint, cancellationToken).ConfigureAwait(false);
					server.CountFromNow?.Invoke();
				}

				verification = await check.VerifyAsync(attempt, cancellationToken).ConfigureAwait(false);
			}

			return verification.Status switch
			{
				SshPasswordStatus.Accepted => new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Accepted },
				SshPasswordStatus.ChangeRequired when mayChange => await AskForChangeAsync(
					context, verification.Prompt ?? "The password has to be changed.", cancellationToken).ConfigureAwait(false),
				_ when verification.Reason is { } reason => Refused(reason),
				_ => new SshServerAuthenticationResult(),
			};
		}
		finally
		{
			MemoryMarshal.AsMemory(fields.Password).Span.Clear();

			if (fields.NewPassword is ReadOnlyMemory<char> sent)
			{
				MemoryMarshal.AsMemory(sent).Span.Clear();
			}

			Array.Clear(password ?? []);
			Array.Clear(wanted ?? []);
		}
	}

	private static SshServerAuthenticationResult Refused(string reason) =>
		new() { AuditProperties = new Dictionary<string, string>(StringComparer.Ordinal) { [SshServerAuthentication.REASON] = reason } };

	private static async ValueTask<SshServerAuthenticationResult> AskForChangeAsync(
		ISshServerAuthenticationContext context,
		string prompt,
		CancellationToken cancellationToken)
	{
		await context.SendAsync(SshAuthenticationMessages.PasswordChangeRequest(prompt), cancellationToken).ConfigureAwait(false);

		return new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Answered };
	}

	private async ValueTask<bool> AllowsEmptyAsync(ISshServerAuthenticationContext context, CancellationToken cancellationToken) =>
		policy is not null
		&& (await policy.GetRequirementAsync(context.UserName, context.RemoteEndPoint, cancellationToken).ConfigureAwait(false)).AllowsEmptyPassword;
}
