// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The outcome of a catalog or store operation.</summary>
public enum DashboardStatus
{
	/// <summary>The operation was done.</summary>
	Ok = 0,

	/// <summary>There is no such dashboard for this user: it does not exist, or the user may not do this to it. The two are not told apart.</summary>
	NotFound = 1,

	/// <summary>The dashboard changed since it was read; nothing was written.</summary>
	Conflict = 2,

	/// <summary>What was given is not accepted.</summary>
	Invalid = 3,

	/// <summary>The user has to sign in again.</summary>
	SignInRequired = 4,

	/// <summary>The catalog could not be reached or failed.</summary>
	Failed = 5,
}
