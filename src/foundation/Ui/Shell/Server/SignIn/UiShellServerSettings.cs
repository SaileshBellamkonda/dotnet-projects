// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Proxy;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// The configuration the server half of the shell was added with.
/// </summary>
/// <param name="AuthenticationMode">How users sign in.</param>
/// <param name="RenderMode">Where pages become interactive.</param>
/// <param name="Oidc">The OpenID Connect settings; set exactly in <see cref="UiAuthenticationMode.Oidc"/> mode.</param>
/// <param name="Proxy">The reverse proxies that are trusted, from <c>Ui:Proxy</c>.</param>
internal sealed record UiShellServerSettings(UiAuthenticationMode AuthenticationMode, UiRenderMode RenderMode, UiOidcSettings? Oidc, UiProxyOptions Proxy)
{
	private const string OFFLINE_ACCESS_SCOPE = "offline_access";
	private const string OPENID_SCOPE = "openid";

	/// <summary>
	/// Reads and checks the configuration, so that a mistake stops the host while it starts.
	/// </summary>
	/// <param name="configuration">The configuration of the host.</param>
	/// <param name="sectionPath">The section that holds the sign-in settings.</param>
	/// <returns>The settings.</returns>
	/// <exception cref="InvalidOperationException">A needed value is missing or a value is not one of the allowed ones.</exception>
	public static UiShellServerSettings Read(IConfiguration configuration, string sectionPath)
	{
		IConfigurationSection section = configuration.GetSection(sectionPath);
		UiRenderMode renderMode = UiRenderModeSetting.Parse(configuration[UiRenderModeSetting.KEY]);
		string? mode = section["Mode"];
		UiProxyOptions proxy = ReadProxy(configuration);

		if (string.Equals(mode, nameof(UiAuthenticationMode.Development), StringComparison.OrdinalIgnoreCase))
		{
			return new UiShellServerSettings(UiAuthenticationMode.Development, renderMode, Oidc: null, proxy);
		}

		if (!string.Equals(mode, nameof(UiAuthenticationMode.Oidc), StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException(
				$"{sectionPath}:Mode is {(string.IsNullOrWhiteSpace(mode) ? "missing" : $"'{mode}'")}. Use {nameof(UiAuthenticationMode.Oidc)}, or {nameof(UiAuthenticationMode.Development)} in the Development environment.");
		}

		string authority = Required(section, sectionPath, "Oidc:Authority");
		string clientId = Required(section, sectionPath, "Oidc:ClientId");

		List<string> scopes = [.. (section["Oidc:Scope"] is { Length: > 0 } configured ? configured : "openid profile")
			.Split(' ', StringSplitOptions.RemoveEmptyEntries)];

		if (!scopes.Contains(OPENID_SCOPE, StringComparer.Ordinal))
		{
			scopes.Insert(0, OPENID_SCOPE);
		}

		// Without it the identity provider issues no refresh token, and the sign-in ends with the first access token.
		if (!scopes.Contains(OFFLINE_ACCESS_SCOPE, StringComparer.Ordinal))
		{
			scopes.Add(OFFLINE_ACCESS_SCOPE);
		}

		UiOidcSettings oidc = new(
			authority,
			clientId,
			section["Oidc:ClientSecret"] is { Length: > 0 } secret ? secret : null,
			scopes,
			section["Oidc:NameClaimType"] is { Length: > 0 } nameClaim ? nameClaim : "name",
			section["Oidc:RoleClaimType"] is { Length: > 0 } roleClaim ? roleClaim : "role");

		return new UiShellServerSettings(UiAuthenticationMode.Oidc, renderMode, oidc, proxy);
	}

	private static UiProxyOptions ReadProxy(IConfiguration configuration)
	{
		UiProxyOptions proxy = configuration.GetSection(UiProxyOptions.SECTION).Get<UiProxyOptions>() ?? new UiProxyOptions();

		proxy.Validate();

		return proxy;
	}

	private static string Required(IConfigurationSection section, string sectionPath, string key)
		=> section[key] is { Length: > 0 } value && !string.IsNullOrWhiteSpace(value)
			? value
			: throw new InvalidOperationException($"{sectionPath}:{key} is required when {sectionPath}:Mode is {nameof(UiAuthenticationMode.Oidc)}.");
}
