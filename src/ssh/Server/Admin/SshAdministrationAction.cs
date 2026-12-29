// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// The actions of the administration interface.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshAdministrationAction
{
	/// <summary>No action.</summary>
	None = 0,

	/// <summary>Listing the sessions.</summary>
	List = 1,

	/// <summary>Watching the output of a session.</summary>
	Watch = 2,

	/// <summary>Ending a session.</summary>
	Terminate = 3,

	/// <summary>Reloading the configuration.</summary>
	Reload = 4,

	/// <summary>Draining the server.</summary>
	Drain = 5,
}
