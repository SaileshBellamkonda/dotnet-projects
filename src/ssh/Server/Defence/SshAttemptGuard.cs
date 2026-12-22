// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Defence;

/// <summary>
/// The attempt guard a server uses unless another is chosen; it keeps its state in memory.
/// </summary>
/// <remarks>
/// <para>
/// It applies the lockout and account delay settings of <see cref="SshServerDefenceOptions"/> as
/// <see cref="ISshAttemptGuard"/> describes them.
/// </para>
/// <para>
/// Specification: RFC 4252 section 4.
/// </para>
/// </remarks>
public sealed class SshAttemptGuard : ISshAttemptGuard
{
	/// <summary>Initializes a new instance of the <see cref="SshAttemptGuard"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <param name="timeProvider">The clock of the windows and locks; the system clock when <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshAttemptGuard(SshServerDefenceOptions options, TimeProvider? timeProvider = null) => throw new NotImplementedException();

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.
	/// <summary>Gets how many sources and accounts have failures or a lock remembered.</summary>
	/// <value>Never more than <see cref="SshServerDefenceOptions.MaximumTrackedEntries"/>.</value>
	public int TrackedEntries => throw new NotImplementedException();
#pragma warning restore CA1065

	/// <inheritdoc/>
	public ValueTask<SshAttemptVerdict> CheckAsync(SshAuthenticationAttempt attempt, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask RecordAsync(SshAuthenticationAttempt attempt, SshServerAuthenticationDecision outcome, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
