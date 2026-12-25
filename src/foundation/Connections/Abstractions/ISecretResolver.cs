// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Resolves the secret references of one scheme.</summary>
/// <remarks>
/// <para>
/// A setting value of the form <c>secret:&lt;scheme&gt;:&lt;reference&gt;</c> is a reference. Any other value is taken as it is, except one that starts with
/// <c>secret:</c>, which is refused.
/// </para>
/// </remarks>
public interface ISecretResolver
{
	/// <summary>Gets the scheme that the resolver answers for.</summary>
	string Scheme { get; }

	/// <summary>Resolves a reference.</summary>
	/// <param name="reference">The part of the value after the scheme.</param>
	/// <param name="cancellationToken">A token that cancels the lookup.</param>
	/// <returns>The secret, or <see langword="null"/> when the reference resolves to nothing.</returns>
	ValueTask<string?> ResolveAsync(string reference, CancellationToken cancellationToken);
}
