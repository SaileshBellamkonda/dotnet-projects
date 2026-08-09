// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components.Authorization;

namespace GoldBull.Ui.Shell.Server.Tokens;

/// <summary>
/// The access token of the current user, taken from the authentication state of the scope.
/// </summary>
/// <param name="authenticationState">The user of the circuit or of the request.</param>
/// <param name="tokens">The tokens of the sign-ins.</param>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class UiServerApiCredentialProvider(AuthenticationStateProvider authenticationState, UiUserTokens tokens) : IApiCredentialProvider
{
	/// <inheritdoc/>
	public async ValueTask<ApiCredentialResult> GetCredentialAsync(UiDownstreamApi api, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(api);

		AuthenticationState state = await authenticationState.GetAuthenticationStateAsync().ConfigureAwait(false);

		return await tokens.GetCredentialAsync(state.User, api, cancellationToken).ConfigureAwait(false);
	}
}
