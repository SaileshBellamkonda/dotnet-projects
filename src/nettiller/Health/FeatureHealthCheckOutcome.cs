// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// What happened when a package added a feature health check under a name.
/// </summary>
internal enum FeatureHealthCheckOutcome
{
	/// <summary>The name was free; the check was added.</summary>
	Added = 0,

	/// <summary>The same owner had added the name before; nothing changed, whichever type the owner passed.</summary>
	Repeated = 1,

	/// <summary>Another owner has the name; nothing changed.</summary>
	NameTaken = 2,
}
