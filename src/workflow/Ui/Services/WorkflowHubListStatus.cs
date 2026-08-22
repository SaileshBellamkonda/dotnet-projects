// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>Says what the API answered when the hubs a user may use were asked for.</summary>
internal enum WorkflowHubListStatus
{
	/// <summary>The API listed the hubs; the list may be empty.</summary>
	Listed,

	/// <summary>The API refused the list (403): the user lacks the scope to list hubs, or the API is older. No list is known.</summary>
	NotListable,

	/// <summary>Nobody is signed in, so the API was not asked.</summary>
	SignedOut,

	/// <summary>The API could not be reached or did not accept the sign-in (401). No list is known, and the next question asks again.</summary>
	Unavailable,
}
