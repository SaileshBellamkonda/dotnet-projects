// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// Makes the administration interface reachable from outside the process.
/// </summary>
/// <remarks>
/// <para>
/// None is built in, so administration is local unless the host adds one. A transport authenticates the one at its
/// other end and passes them as the principal of each call. One that cannot is refused when the server starts.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshAdministrationTransport
{
	/// <summary>Gets the name of the transport.</summary>
	/// <value>Named in errors.</value>
	string Name { get; }

	/// <summary>Gets whether every call of the transport carries an authenticated principal.</summary>
	/// <value><see langword="false"/> makes the start of the server fail.</value>
	bool SuppliesPrincipal { get; }

	/// <summary>Starts to take calls.</summary>
	/// <param name="administration">The interface the calls go to.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when the transport takes calls.</returns>
	ValueTask StartAsync(ISshServerAdministration administration, CancellationToken cancellationToken = default);

	/// <summary>Stops taking calls.</summary>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when the transport has stopped.</returns>
	ValueTask StopAsync(CancellationToken cancellationToken = default);
}
