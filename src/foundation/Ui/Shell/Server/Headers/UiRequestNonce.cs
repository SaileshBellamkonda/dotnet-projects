// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Ui.Shell.Server.Headers;

/// <summary>
/// Gives the shell document the nonce that <see cref="UiSecurityHeadersMiddleware"/> made for the current request.
/// </summary>
/// <param name="httpContextAccessor">The current request, when there is one.</param>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class UiRequestNonce(IHttpContextAccessor httpContextAccessor) : IUiRequestNonce
{
	/// <inheritdoc/>
	public string? Nonce
		=> httpContextAccessor.HttpContext?.Items.TryGetValue(UiSecurityHeadersOptions.NONCE_ITEM_KEY, out object? nonce) == true ? nonce as string : null;
}
