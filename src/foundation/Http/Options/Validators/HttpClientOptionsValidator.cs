// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http.Options.Validators;

/// <summary>
/// Validates <see cref="HttpClientOptions"/> configuration.
/// </summary>
/// <remarks>
/// <para>
/// Ensures required fields are present, validates URL format, checks credential pairing, and verifies SSL certificate file existence.
/// </para>
/// <para>
/// Use with <see cref="OptionsBuilderExtensions.ValidateOnStart"/> for startup validation to catch configuration errors early.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddOptions&lt;HttpClientOptions&gt;()
///     .BindConfiguration("HttpClient")
///     .ValidateOnStart();
/// services.AddSingleton&lt;IValidateOptions&lt;HttpClientOptions&gt;, HttpClientOptionsValidator&gt;();
/// </code>
/// </example>
/// <seealso cref="HttpClientOptions"/>
/// <seealso cref="IValidateOptions{TOptions}"/>
public sealed class HttpClientOptionsValidator : IValidateOptions<HttpClientOptions>
{
	/// <summary>
	/// Validates the provided <see cref="HttpClientOptions"/> instance.
	/// </summary>
	/// <param name="name">The name of the options instance being validated, or <see langword="null"/> for unnamed options.</param>
	/// <param name="options">The <see cref="HttpClientOptions"/> instance to validate.</param>
	/// <returns>
	/// A <see cref="ValidateOptionsResult"/> indicating success or containing detailed failure messages.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Validation checks performed:
	/// </para>
	/// <list type="bullet">
	///   <item>Options instance is not null</item>
	///   <item>URL is present and is an absolute URI</item>
	///   <item>Username and Password are properly paired</item>
	///   <item>SSL certificate files exist at specified paths</item>
	/// </list>
	/// </remarks>
	public ValidateOptionsResult Validate(string? name, HttpClientOptions options)
	{
		// Null check for options
		if (options is null)
		{
			return ValidateOptionsResult.Fail("HttpClientOptions instance is null.");
		}

		List<string> failures = [];

		// Validate required Url
		if (options.Url is null)
		{
			failures.Add("Url is required.");
		}
		else if (!options.Url.IsAbsoluteUri)
		{
			failures.Add("Url must be an absolute URI.");
		}

		// If username is provided, password should also be provided
		if (!string.IsNullOrWhiteSpace(options.UserName) && string.IsNullOrWhiteSpace(options.Password))
		{
			failures.Add("Password must be provided if UserName is set.");
		}

		// If SSL certificate path is provided, check if file exists
		if (!string.IsNullOrWhiteSpace(options.SslCertificatePath) && !File.Exists(options.SslCertificatePath))
		{
			failures.Add($"SSL certificate file not found: {options.SslCertificatePath}");
		}

		// If SSL certificate key path is provided, check if file exists
		if (!string.IsNullOrWhiteSpace(options.SslCertificateKeyPath) && !File.Exists(options.SslCertificateKeyPath))
		{
			failures.Add($"SSL certificate key file not found: {options.SslCertificateKeyPath}");
		}

		if (failures.Count > 0)
		{
			return ValidateOptionsResult.Fail(failures);
		}

		return ValidateOptionsResult.Success;
	}
}
