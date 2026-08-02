// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http.Enums;

namespace GoldBull.Http.Options.Validators;

/// <summary>
/// Provides validation logic for <see cref="OAuth2ClientOptions"/> to ensure all required properties are set according to the selected <see cref="OAuth2GrantType"/>.
/// </summary>
/// <remarks>
/// <para>
/// Validates grant-type specific requirements as defined in RFC 6749. Use with <see cref="OptionsBuilderExtensions.ValidateOnStart"/> to catch misconfigurations at startup.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddOptions&lt;OAuth2ClientOptions&gt;()
///     .BindConfiguration(&quot;OAuth2:Client&quot;)
///     .ValidateOnStart();
/// services.TryAddEnumerable(
///     ServiceDescriptor.Singleton&lt;IValidateOptions&lt;OAuth2ClientOptions&gt;, OAuth2ClientOptionsValidator&gt;()
/// );
/// </code>
/// </example>
/// <seealso cref="OAuth2ClientOptions"/>
/// <seealso cref="OAuth2GrantType"/>
/// <seealso cref="IValidateOptions{TOptions}"/>
/// <seealso href="https://tools.ietf.org/html/rfc6749"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection in the application container and used as the implementation of IValidateOptions<OAuth2ClientOptions>, so it is not actually unused.")]
internal sealed class OAuth2ClientOptionsValidator : IValidateOptions<OAuth2ClientOptions>
{
	/// <summary>
	/// Validates the specified <see cref="OAuth2ClientOptions"/> instance based on the selected <see cref="OAuth2GrantType"/>.
	/// </summary>
	/// <param name="name">The name of the options instance being validated.</param>
	/// <param name="options">The <see cref="OAuth2ClientOptions"/> instance to validate.</param>
	/// <returns>A <see cref="ValidateOptionsResult"/> indicating validation success or failure.</returns>
	/// <remarks>
	/// <para>
	/// Performs grant-type specific validation to ensure all required properties are configured:
	/// <list type="bullet">
	///   <item><see cref="OAuth2GrantType.ClientCredentials"/>: Requires ClientId and ClientSecret</item>
	///   <item><see cref="OAuth2GrantType.AuthorizationCode"/>: Requires ClientId, RedirectUri, and Code</item>
	///   <item><see cref="OAuth2GrantType.Password"/>: Requires ClientId, Username, and Password</item>
	///   <item><see cref="OAuth2GrantType.RefreshToken"/>: Requires ClientId and RefreshToken</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <seealso cref="ValidateOptionsResult"/>
	public ValidateOptionsResult Validate(string? name, OAuth2ClientOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("Options instance is null.");
		}

		// Validate required TokenEndpoint property
		if (options.TokenEndpoint is null)
		{
			return ValidateOptionsResult.Fail("TokenEndpoint is required.");
		}

		if (!options.TokenEndpoint.IsAbsoluteUri)
		{
			return ValidateOptionsResult.Fail("TokenEndpoint must be an absolute URI.");
		}

		// Validate required ClientId property
		if (string.IsNullOrWhiteSpace(options.ClientId))
		{
			return ValidateOptionsResult.Fail("ClientId is required.");
		}

		// Validate grant-type specific requirements
		switch (options.GrantType)
		{
			case OAuth2GrantType.ClientCredentials:
				// ClientCredentials grant requires ClientSecret
				if (string.IsNullOrWhiteSpace(options.ClientSecret))
				{
					return ValidateOptionsResult.Fail("ClientSecret is required for ClientCredentials grant type.");
				}

				break;

			case OAuth2GrantType.AuthorizationCode:
				// AuthorizationCode grant requires RedirectUri and Code
				if (options.RedirectUri is null)
				{
					return ValidateOptionsResult.Fail("RedirectUri is required for AuthorizationCode grant type.");
				}

				if (string.IsNullOrWhiteSpace(options.Code))
				{
					return ValidateOptionsResult.Fail("Code is required for AuthorizationCode grant type.");
				}

				break;

			case OAuth2GrantType.Password:
				// Password grant requires Username and Password
				if (string.IsNullOrWhiteSpace(options.Username))
				{
					return ValidateOptionsResult.Fail("Username is required for Password grant type.");
				}

				if (string.IsNullOrWhiteSpace(options.Password))
				{
					return ValidateOptionsResult.Fail("Password is required for Password grant type.");
				}

				break;

			case OAuth2GrantType.RefreshToken:
				// RefreshToken grant requires RefreshToken
				if (string.IsNullOrWhiteSpace(options.RefreshToken))
				{
					return ValidateOptionsResult.Fail("RefreshToken is required for RefreshToken grant type.");
				}

				break;
		}

		// All validations passed
		return ValidateOptionsResult.Success;
	}
}
