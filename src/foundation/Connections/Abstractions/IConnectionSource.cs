// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Looks connection definitions up by name.</summary>
/// <remarks>
/// <para>
/// A step does not call <see cref="GetAsync"/>: it uses <see cref="ConnectionSourceExtensions.GetForStepAsync"/>, which checks that the step may use the
/// connection. A source of a host's own has to set <see cref="ConnectionDefinition.OwnerStepPrefixes"/> itself.
/// </para>
/// </remarks>
public interface IConnectionSource
{
	/// <summary>Gets a definition without a step check and without applying a guard.</summary>
	/// <param name="name">The name of the connection.</param>
	/// <param name="cancellationToken">A token that cancels the lookup.</param>
	/// <returns>The definition, or <see langword="null"/> when no connection has the name.</returns>
	/// <remarks>
	/// <para>
	/// This is for code that is not a step, such as a callback that verifies a signature or a host option. Never pass it a name that a step was given.
	/// </para>
	/// </remarks>
	ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken);
}
