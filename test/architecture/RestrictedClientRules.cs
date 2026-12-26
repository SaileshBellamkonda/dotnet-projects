// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Keeps the client packages whose licence is not permissive in the test projects, so no package of this repository
/// depends on one.
/// </summary>
internal static class RestrictedClientRules
{
	/// <summary>
	/// The package id prefixes of the restricted clients.
	/// </summary>
	private static readonly ImmutableArray<string> _restrictedPackagePrefixes =
	[
		"FirebirdSql.Data",
		"IBM.Data.Db2",
		"Microsoft.Azure.Kusto",

		// Its own code is MIT, but it brings the proprietary native network interface with it.
		"Microsoft.Data.SqlClient",
		"Net.IBM.Data.Db2",
		"Oracle.ManagedDataAccess",
	];

	/// <summary>
	/// Finds the restricted packages that a project outside <c>test/</c>, or a project it reaches, declares or gets from the
	/// shared build files.
	/// </summary>
	/// <param name="graph">The graph holding the projects outside <c>test/</c> and every project they reference.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <param name="manifests">The manifests keyed by project name; a missing entry contributes nothing.</param>
	/// <returns>One line per project outside <c>test/</c>, carrying project and package; empty when the rule holds.</returns>
	public static List<string> FindRestrictedPackages(
		ProjectReferenceGraph graph,
		CentralReferences central,
		IReadOnlyDictionary<string, ProjectManifest> manifests)
		=> PackageReachRules.Find(
			graph,
			central,
			manifests,
			static project => !project.RelativePath.StartsWith("test/", StringComparison.Ordinal),
			static package => _restrictedPackagePrefixes.Any(prefix => package.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
}
