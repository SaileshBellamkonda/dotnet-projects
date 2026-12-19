// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server.Tokens;

/// <summary>
/// What a store has to keep of one sign-in so that another node, or the same node after a restart, can go on with it.
/// </summary>
/// <remarks>
/// <para>
/// The snapshot holds secrets: the refresh token and the access tokens. A store that writes it anywhere but the memory of
/// the process encrypts it. It holds plain strings and times only, so a host can implement
/// <see cref="IUiSessionPersistence"/> without a reference to the libraries that manage the tokens.
/// </para>
/// <para>
/// What belongs to one process only, the expiry timer, the gate that serializes refreshes and the signal that cuts open
/// streams, is not part of it.
/// </para>
/// </remarks>
public sealed record UiSessionSnapshot
{
	/// <summary>Gets the identifier that the sign-in cookie carries.</summary>
	public required string Id { get; init; }

	/// <summary>Gets the <c>sub</c> claim of the user.</summary>
	public required string Subject { get; init; }

	/// <summary>Gets when the user signed in, from which the maximum lifetime counts.</summary>
	public required DateTimeOffset SignedInAt { get; init; }

	/// <summary>Gets when the sign-in was last used, from which the idle timeout counts.</summary>
	public required DateTimeOffset LastUsed { get; init; }

	/// <summary>
	/// Gets the time after which no node may use the sign-in: the earlier of the idle timeout from the last use and the
	/// maximum lifetime from the sign-in, the first plus one revalidation interval because a use is written at most once per
	/// interval. A store sets the expiry of its entry to it, without knowing the options; every node still enforces the exact
	/// timeouts itself.
	/// </summary>
	public required DateTimeOffset ExpiresAt { get; init; }

	/// <summary>Gets the <c>iss</c> claim of the identity provider's session behind this sign-in, or <see langword="null"/> when it names none.</summary>
	public string? ProviderIssuer { get; init; }

	/// <summary>Gets the <c>sid</c> claim of the identity provider's session behind this sign-in, or <see langword="null"/> when it names none.</summary>
	public string? ProviderSessionId { get; init; }

	/// <summary>Gets the identity token, or <see langword="null"/> when there is none.</summary>
	public string? IdentityToken { get; init; }

	/// <summary>Gets the client identifier that the tokens were issued to, or <see langword="null"/> when it is not known.</summary>
	public string? ClientId { get; init; }

	/// <summary>Gets the refresh token, or <see langword="null"/> when there is none.</summary>
	public string? RefreshToken { get; init; }

	/// <summary>Gets one access token per kind of request.</summary>
	public IReadOnlyList<UiAccessTokenSnapshot> AccessTokens { get; init; } = [];
}

/// <summary>
/// One access token of a sign-in, with the kind of request it serves.
/// </summary>
/// <param name="Resource">The resource of the request, or <see langword="null"/> for none.</param>
/// <param name="Scope">The scope of the request, or <see langword="null"/> for none.</param>
/// <param name="AccessToken">The token.</param>
/// <param name="TokenType">The type of the token, such as <c>Bearer</c>, or <see langword="null"/>.</param>
/// <param name="Expiry">When the token expires.</param>
/// <param name="ScopeText">The scope the identity provider granted, or <see langword="null"/>.</param>
public sealed record UiAccessTokenSnapshot(string? Resource, string? Scope, string AccessToken, string? TokenType, DateTimeOffset Expiry, string? ScopeText);
