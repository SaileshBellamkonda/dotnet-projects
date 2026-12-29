// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>Refuses an OAuth2 connection that could not sign in, or only with its token unprotected.</summary>
/// <param name="settings">The settings of the same registration, by name.</param>
/// <param name="services">Says whether the host has the connection services.</param>
internal sealed class MailKitEmailOptionsValidator(IOptionsMonitor<SmtpSettings> settings, IServiceProviderIsService services)
	: IValidateOptions<MailKitEmailOptions>
{
	/// <summary>The problem of a host that names a connection and has no connection services.</summary>
	public const string NO_CONNECTION_SERVICES = "MailKitEmailOptions.OAuth2Connection needs the connection services: call AddConnections.";

	/// <summary>Says what is wrong with a connection that is named, apart from the services it needs.</summary>
	/// <param name="smtpSettings">The settings of the same registration.</param>
	/// <param name="options">The options that name the connection.</param>
	/// <returns>The problem, or <see langword="null"/> for none.</returns>
	public static string? FindProblem(SmtpSettings smtpSettings, MailKitEmailOptions options)
	{
		if (!smtpSettings.UseSSL)
		{
			return "MailKitEmailOptions.OAuth2Connection requires SmtpSettings.UseSSL: an access token is never sent without TLS.";
		}

		if (string.IsNullOrWhiteSpace(options.UserName))
		{
			return "MailKitEmailOptions.OAuth2Connection requires MailKitEmailOptions.UserName, the account that signs in.";
		}

		return smtpSettings.Credential is { } credential && (!string.IsNullOrEmpty(credential.UserName) || !string.IsNullOrEmpty(credential.Password))
			? "MailKitEmailOptions.OAuth2Connection and SmtpSettings.Credential are two ways to sign in: set one."
			: null;
	}

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, MailKitEmailOptions options)
	{
		if (string.IsNullOrWhiteSpace(options.OAuth2Connection))
		{
			return ValidateOptionsResult.Success;
		}

		string? problem = FindProblem(settings.Get(name), options);
		if (problem is null && !(services.IsService(typeof(IConnectionSource)) && services.IsService(typeof(IConnectionAccessTokenProvider))))
		{
			problem = NO_CONNECTION_SERVICES;
		}

		return problem is null ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problem);
	}
}
