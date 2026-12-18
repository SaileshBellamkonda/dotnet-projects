// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// The names of the lease groups that have a meaning in Core.
/// </summary>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public static class EndpointLeaseGroups
{
	/// <summary>The pool that the command-line sessions use; an endpoint in this group counts against the session cap of the device.</summary>
	public const string Session = "session";
}
