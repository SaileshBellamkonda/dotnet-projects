// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>The verifier of a server whose accounts have the passwords: it accepts none itself.</summary>
/// <remarks>
/// <para>The login of the connection to its account is asked in its place.</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshNoPasswords : ISshPasswordVerifier
{
	public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification());

	public ValueTask<SshPasswordVerification> ChangeAsync(
		SshPasswordAttempt attempt,
		ReadOnlyMemory<char> newPassword,
		CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification());
}
