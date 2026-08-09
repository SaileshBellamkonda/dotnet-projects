// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// Reads a display preference from the cookie of the same name.
/// </summary>
/// <param name="httpContextAccessor">The current request, when there is one.</param>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class UiCookieRequestPreferences(IHttpContextAccessor httpContextAccessor) : IUiRequestPreferences
{
	/// <inheritdoc/>
	public string? GetPreference(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return httpContextAccessor.HttpContext?.Request.Cookies[name];
	}
}
