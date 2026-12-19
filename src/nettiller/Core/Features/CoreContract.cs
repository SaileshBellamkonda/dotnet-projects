// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The contract of the NetTiller.Core that is loaded: the number that a package compares with the one it was built for, through <see cref="FeatureOperations.RequireContract"/>.
/// </summary>
/// <remarks>
/// <para>
/// A static class because it holds one value of the assembly. The contract rises only with a breaking change of the public surface of NetTiller.Core, which takes a new major version, so it is 1 for the whole 3.x line.
/// </para>
/// </remarks>
public static class CoreContract
{
	/// <summary>Gets the contract of the loaded NetTiller.Core.</summary>
	/// <value>A property and no constant, so that the compiled code of a package reads the value of the NetTiller.Core that is loaded and not of the one it was built with.</value>
	public static int Current { get; } = 1;
}
