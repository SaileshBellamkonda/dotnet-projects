// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// A subsystem served over a session channel as a byte stream.
/// </summary>
/// <remarks>
/// <para>
/// A registered instance is shared and called for many sessions at once. A request for a name with no subsystem is
/// answered with failure.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.5.
/// </para>
/// </remarks>
public interface ISshSubsystem
{
	/// <summary>Gets the subsystem name.</summary>
	/// <value>A registered name or <c>name@domain</c>. It does not change.</value>
	string Name { get; }

	/// <summary>Starts and runs the subsystem.</summary>
	/// <param name="request">The request. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">Cancelled when the channel or the connection ends.</param>
	/// <returns>
	/// A <see cref="ValueTask"/> that completes when the subsystem is done; the channel is then closed. Completing or
	/// throwing before the request was accepted answers it with failure.
	/// </returns>
	ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default);
}
