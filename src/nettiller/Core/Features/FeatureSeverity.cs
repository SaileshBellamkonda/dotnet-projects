// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// How serious a finding about the features is.
/// </summary>
/// <remarks>
/// <para>
/// A finding is information for a host that wants to know what the registrations did, for example that a selection replaced an earlier one, or a problem that the host has to fix, for example two owners that claim
/// one key. Information never stops a host from starting; a problem does when the options of NetTiller are validated, unless the host settled it with an update of the item, which leaves the finding in the catalog as history.
/// </para>
/// </remarks>
public enum FeatureSeverity
{
	/// <summary>Something the host may want to know; it changes nothing.</summary>
	Information = 0,

	/// <summary>Something that has to be fixed.</summary>
	Problem = 1,
}
