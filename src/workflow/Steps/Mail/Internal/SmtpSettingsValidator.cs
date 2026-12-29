// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>
/// Validates <see cref="SmtpSettings"/>: refuses a <see cref="SmtpSettings.Credential"/> on a connection that does not use TLS (<see cref="SmtpSettings.UseSSL"/>), because the credential would cross the wire in clear text,
/// and an entry of <see cref="SmtpSettings.AllowedRoots"/> that is not an absolute path, because it would name another folder for each working directory.
/// </summary>
/// <remarks>
/// <para>
/// A credential counts when its user name or its password is not empty; <see cref="NetworkCredential"/> without either, like no credential, leaves the connection unauthenticated and is accepted without TLS (an unauthenticated relay, for example on port 25 inside a trusted network).
/// </para>
/// <para>
/// The registration extension registers this class as the options validator of <see cref="SmtpSettings"/>, so resolving <see cref="IEmailSteps"/> fails with an <see cref="OptionsValidationException"/> before any connection is made, and a host can add <c>ValidateOnStart</c>;
/// <see cref="SmtpEmailSteps"/> calls <see cref="ThrowIfCredentialWithoutTls"/> too, so an instance created directly is refused as well. The message names the settings and never the credential.
/// </para>
/// </remarks>
internal sealed class SmtpSettingsValidator : IValidateOptions<SmtpSettings>
{
	internal const string CREDENTIAL_WITHOUT_TLS_MESSAGE =
		"SmtpSettings.Credential is configured while SmtpSettings.UseSSL is false, which would send the credential in clear text. Set UseSSL to true, or remove the Credential for an unauthenticated relay.";

	private const string RELATIVE_ROOT_MESSAGE = "SmtpSettings.AllowedRoots must hold absolute paths.";

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, SmtpSettings options)
	{
		ArgumentNullException.ThrowIfNull(options);

		if (IsCredentialWithoutTls(options))
		{
			return ValidateOptionsResult.Fail(CREDENTIAL_WITHOUT_TLS_MESSAGE);
		}

		return options.AllowedRoots.All(static root => Path.IsPathFullyQualified(root))
			? ValidateOptionsResult.Success
			: ValidateOptionsResult.Fail(RELATIVE_ROOT_MESSAGE);
	}

	/// <summary>
	/// Throws when the settings carry a credential and do not use TLS.
	/// </summary>
	/// <param name="settings">The settings to check.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="settings"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <see cref="SmtpSettings.Credential"/> has a user name or a password and <see cref="SmtpSettings.UseSSL"/> is <see langword="false"/>.</exception>
	public static void ThrowIfCredentialWithoutTls(SmtpSettings settings)
	{
		ArgumentNullException.ThrowIfNull(settings);

		if (IsCredentialWithoutTls(settings))
		{
			throw new InvalidOperationException(CREDENTIAL_WITHOUT_TLS_MESSAGE);
		}
	}

	private static bool IsCredentialWithoutTls(SmtpSettings settings)
		=> !settings.UseSSL
		&& settings.Credential is { } credential
		&& (!string.IsNullOrEmpty(credential.UserName) || !string.IsNullOrEmpty(credential.Password));
}
