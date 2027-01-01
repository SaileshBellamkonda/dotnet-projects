// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Resolves the product a project belongs to under the product-first architecture, from its <c>src/&lt;product&gt;/</c>
/// path segment.
/// </summary>
internal static class ProductClassifier
{
	/// <summary>
	/// The <c>src/&lt;product&gt;/</c> path segments the target architecture defines. <c>apps</c> is included
	/// because every <c>Apps.*</c> host lives at its final path — even though its projects are exempt from the
	/// product-boundary rules the others enforce.
	/// </summary>
	private static readonly ImmutableHashSet<string> _productFolders = ImmutableHashSet.Create(
		StringComparer.Ordinal,
		"workflow", "opsrotaplus", "logmgmt", "servicenow", "nettiller", "dtfx", "sap", "ssh", "berth", "agentdotnet", "foundation", "apps");

	/// <summary>
	/// Resolves the product a project belongs to.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <param name="relativePath">The project path relative to the repository root, using forward slashes.</param>
	/// <returns>The product name (for example <c>workflow</c>), or <see langword="null"/> when the path does not resolve one.</returns>
	public static string? Classify(string projectName, string relativePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

		string[] segments = relativePath.Split('/');
		return segments.Length > 1 && _productFolders.Contains(segments[1]) ? segments[1] : null;
	}
}
