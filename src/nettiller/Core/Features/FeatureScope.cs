// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Whether a feature belongs to one credential domain or to the whole container.
/// </summary>
/// <remarks>
/// <para>
/// The scope is a property of the verb, not of the builder it extends: one scope builder can hold verbs of both scopes. A domain feature is registered with the service key of the builder and lives in that credential
/// domain only; a container feature is shared by every credential domain, whichever builder registered it.
/// </para>
/// </remarks>
public enum FeatureScope
{
	/// <summary>The feature belongs to the credential domain of the builder that recorded it.</summary>
	Domain = 0,

	/// <summary>The feature is shared by every credential domain of the container.</summary>
	Container = 1,
}
