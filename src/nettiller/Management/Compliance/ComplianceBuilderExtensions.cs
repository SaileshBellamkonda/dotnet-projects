// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Extension methods on the NetTiller builder that add compliance rule packs.
/// </summary>
public static class ComplianceBuilderExtensions
{
	/// <summary>Adds the rule pack of a file.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="path">The absolute path of the file.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static INetTillerBuilder AddComplianceRulePack(this INetTillerBuilder builder, string path) => throw new NotImplementedException();

	/// <summary>Adds the rule pack of a stream, which is read before the call returns.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="stream">The JSON of the pack. The caller disposes it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static INetTillerBuilder AddComplianceRulePack(this INetTillerBuilder builder, Stream stream) => throw new NotImplementedException();
}
