// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// How users sign in.
/// </summary>
internal enum UiAuthenticationMode
{
	/// <summary>OpenID Connect with the authorization code flow.</summary>
	Oidc,

	/// <summary>One fixed user, no identity provider and no tokens; for development only.</summary>
	Development,
}
