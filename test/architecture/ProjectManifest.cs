// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The package, framework and SDK references a project file contributes, which <see cref="ProjectNode"/> does not carry.
/// </summary>
/// <param name="PackageReferences">The package ids the project (and its own <c>build/</c> props) reference.</param>
/// <param name="FrameworkReferences">The <c>FrameworkReference</c> names the project declares.</param>
/// <param name="Sdk">The project's <c>Sdk</c> attribute, or <see langword="null"/> when it declares none.</param>
internal sealed record ProjectManifest(ImmutableArray<string> PackageReferences, ImmutableArray<string> FrameworkReferences, string? Sdk)
{
	/// <summary>
	/// Gets a manifest that contributes nothing.
	/// </summary>
	public static ProjectManifest Empty { get; } = new([], [], null);
}
