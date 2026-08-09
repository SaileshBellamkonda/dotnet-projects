// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// Signs every request in as one fixed user, for development without an identity provider.
/// </summary>
/// <param name="options">The options of the scheme.</param>
/// <param name="logger">The logger factory.</param>
/// <param name="encoder">The URL encoder.</param>
/// <remarks>
/// Registered only in the Development environment; <c>AddUiShellServer</c> refuses the mode anywhere else.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the authentication handler provider.")]
internal sealed class UiDevelopmentAuthenticationHandler(
	IOptionsMonitor<AuthenticationSchemeOptions> options,
	ILoggerFactory logger,
	UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
	/// <summary>The name of the scheme.</summary>
	public const string SCHEME_NAME = "UiDevelopment";

	/// <inheritdoc/>
	protected override Task<AuthenticateResult> HandleAuthenticateAsync()
	{
		ClaimsIdentity identity = new([new Claim("sub", "development"), new Claim("name", "Developer")], SCHEME_NAME, "name", "role");

		return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
	}
}
