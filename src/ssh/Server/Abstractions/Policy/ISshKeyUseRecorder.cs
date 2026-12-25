// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// Notes when a key was last used to log in, so that unused keys can be reviewed.
/// </summary>
/// <remarks>
/// <para>
/// It is told of successful logins only, never of queries. A failure to record does not fail the login. An instance is
/// safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshKeyUseRecorder
{
	/// <summary>Records one use.</summary>
	/// <param name="userName">The user who logged in.</param>
	/// <param name="key">The key.</param>
	/// <param name="time">When.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is recorded.</returns>
	ValueTask RecordAsync(string userName, SshPublicKey key, DateTimeOffset time, CancellationToken cancellationToken = default);
}
