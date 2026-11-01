// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// A project of a vendor of the umbrella package: <c>NetTiller.Drivers.&lt;Vendor&gt;</c>, in a folder below <c>src/nettiller/Drivers</c>.
/// </summary>
/// <param name="Name">The vendor name: the part of the project name after <c>NetTiller.Drivers.</c>.</param>
/// <param name="ProjectPath">The full path of the project file.</param>
internal sealed record VendorProject(string Name, string ProjectPath)
{
	/// <summary>Gets the full path of the directory of the project.</summary>
	internal string ProjectDirectory => Path.GetDirectoryName(ProjectPath)!;

	/// <summary>Gets the name of the project: the file name without the extension.</summary>
	internal string ProjectName => Path.GetFileNameWithoutExtension(ProjectPath);
}
