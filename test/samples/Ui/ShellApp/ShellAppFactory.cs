// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.TestHost;

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// Hosts the sample as it is, except that it accepts an identity provider on plain http.
/// </summary>
internal sealed class ShellAppFactory : WebApplicationFactory<Program>
{
	/// <inheritdoc/>
	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.ConfigureLogging(static logging =>
		{
			// Qualified: Selenium has a LogLevel of its own.
			logging.AddFilter("Microsoft", Microsoft.Extensions.Logging.LogLevel.Warning);
			logging.AddFilter("System", Microsoft.Extensions.Logging.LogLevel.Warning);
		});

		// The local identity provider listens on plain http, which a real one must not.
		builder.ConfigureTestServices(static services => services.Configure<OpenIdConnectOptions>(
			OpenIdConnectDefaults.AuthenticationScheme,
			static oidc => oidc.RequireHttpsMetadata = false));
	}
}
