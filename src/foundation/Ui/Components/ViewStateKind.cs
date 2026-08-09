// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// Why a screen or a part of it shows no content; <see cref="StateView"/> draws each of these.
/// </summary>
public enum ViewStateKind
{
	/// <summary>The content is being loaded.</summary>
	Loading,

	/// <summary>There is nothing to show.</summary>
	Empty,

	/// <summary>Loading failed, and trying again may work.</summary>
	Error,

	/// <summary>The caller is not signed in any more (HTTP 401).</summary>
	SignInRequired,

	/// <summary>The caller may not see the content (HTTP 403).</summary>
	Forbidden,

	/// <summary>What was asked for does not exist (HTTP 404).</summary>
	NotFound,

	/// <summary>The server does not offer the feature behind the content.</summary>
	FeatureOff,
}
