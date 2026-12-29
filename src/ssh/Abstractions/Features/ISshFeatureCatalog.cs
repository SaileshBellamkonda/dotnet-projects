// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Features;

/// <summary>
/// The features of a container: what is in force, what was done in which order, and what was found.
/// </summary>
/// <remarks>
/// <para>
/// The container has one instance, which is safe to read from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshFeatureCatalog
{
	/// <summary>Gets the features in force.</summary>
	/// <value>A removed item is not listed, and of an exclusive seam only the selected one is.</value>
	IReadOnlyList<SshFeatureRecord> Effective { get; }

	/// <summary>Gets everything that was recorded.</summary>
	/// <value>In the order of the calls.</value>
	IReadOnlyList<SshFeatureRecord> History { get; }

	/// <summary>Gets everything that was found.</summary>
	/// <value>In the order of the calls.</value>
	IReadOnlyList<SshFeatureFinding> Findings { get; }

	/// <summary>Gets the problems that nothing has settled.</summary>
	/// <value>A host with any of them does not start.</value>
	IReadOnlyList<SshFeatureFinding> OpenProblems { get; }

	/// <summary>Gets the kind of a seam.</summary>
	/// <param name="seam">The seam.</param>
	/// <returns>The kind, or <see langword="null"/> for a seam the libraries do not know.</returns>
	SshSeamKind? KindOf(string seam);

	/// <summary>Asks whether a feature is in force.</summary>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="builderName">The name of the client or server; <see langword="null"/> for the unnamed one.</param>
	/// <returns>
	/// <see langword="true"/> when the item is in force for that client or server. A feature of the whole container is in
	/// force for all of them.
	/// </returns>
	bool Has(string seam, string key, string? builderName = null);
}
