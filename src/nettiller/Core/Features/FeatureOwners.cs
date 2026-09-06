// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The owner strings that the verbs of NetTiller.Core pass when they record themselves in the feature log.
/// </summary>
/// <remarks>
/// <para>
/// The owner of a verb is a constant, the full name of the assembly of the package that defines the verb. It is not read from the assembly at run time, so the package stays trimmable and native-AOT compatible, and
/// a test compares the constant with the name of the assembly.
/// </para>
/// </remarks>
internal static class FeatureOwners
{
	/// <summary>The owner of the verbs that NetTiller.Core defines.</summary>
	internal const string CORE = "GoldBull.NetTiller.Core";
}
