// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// The OpenID Connect part of the configuration.
/// </summary>
/// <param name="Authority">The address of the identity provider.</param>
/// <param name="ClientId">The client identifier of the application.</param>
/// <param name="ClientSecret">The client secret, or <see langword="null"/> for a public client.</param>
/// <param name="Scopes">The scopes of a sign-in; always includes <c>openid</c> and <c>offline_access</c>.</param>
/// <param name="NameClaimType">The claim that holds the user's name.</param>
/// <param name="RoleClaimType">The claim that holds the user's roles.</param>
internal sealed record UiOidcSettings(
	string Authority,
	string ClientId,
	string? ClientSecret,
	IReadOnlyList<string> Scopes,
	string NameClaimType,
	string RoleClaimType)
{
	/// <summary>Describes the identity provider and the client, without the secret.</summary>
	/// <returns>The authority and the client identifier.</returns>
	/// <remarks>The generated text of a record lists every member, and settings end up in logs and error messages.</remarks>
	public override string ToString() => $"{nameof(UiOidcSettings)} {{ {nameof(Authority)} = {Authority}, {nameof(ClientId)} = {ClientId} }}";
}
