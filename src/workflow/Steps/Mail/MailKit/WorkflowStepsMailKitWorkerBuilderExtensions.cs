// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Mail.Internal;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Registers the email steps that send through MailKit, and the steps that work on a mailbox.</summary>
public static class WorkflowStepsMailKitWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IEmailSteps"/> with a sender built on MailKit, under the step names of <c>AddSmtpEmailSteps</c>.</summary>
	/// <param name="builder">The builder of the worker.</param>
	/// <param name="serviceKey">The service key of this registration, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="builder"/>, for further calls.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <c>AddSmtpEmailSteps</c> registered the email steps under the key already.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts or the steps are resolved and the <see cref="SmtpSettings"/> have no <see cref="SmtpSettings.Host"/>, carry a
	/// <see cref="SmtpSettings.Credential"/> while <see cref="SmtpSettings.UseSSL"/> is <see langword="false"/>, or name a relative folder in
	/// <see cref="SmtpSettings.AllowedRoots"/>; or <see cref="MailKitEmailOptions.OAuth2Connection"/> is set without
	/// <see cref="SmtpSettings.UseSSL"/>, without <see cref="MailKitEmailOptions.UserName"/>, beside a <see cref="SmtpSettings.Credential"/>, or in a host
	/// without the connection services.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A service key takes one of the two senders: the settings are the same <see cref="SmtpSettings"/>, and no workflow changes. With both senders
	/// <see cref="SmtpSettings.UseSSL"/> requires <c>STARTTLS</c>, without it the connection is never encrypted, and a port that expects TLS from the
	/// first byte (465) is not supported.
	/// </para>
	/// <para>
	/// Only this sender can sign in with the OAuth2 access token of a connection, which <see cref="MailKitEmailOptions.OAuth2Connection"/> names. A refused
	/// token is replaced once. A host that switches should know where the senders differ:
	/// </para>
	/// <list type="bullet">
	///   <item>An address that is in several of To, Cc and Bcc is named once to the server. The <c>SmtpClient</c> sender names it once for each list.</item>
	///   <item>Without a <see cref="SmtpSettings.Credential"/> the message is sent without signing in, on every operating system. The
	///   <c>SmtpClient</c> sender signs in with the Windows credentials of the process on Windows.</item>
	///   <item>With a credential and a server that offers no authentication the send fails.</item>
	///   <item>When the server refuses one recipient, nobody receives the message. The <c>SmtpClient</c> sender delivers to the others and then
	///   fails the step.</item>
	///   <item>The revocation of the server certificate is checked; a server whose revocation list cannot be reached is refused.</item>
	/// </list>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddMailKitEmailSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		EmailSenderRegistration.Claim(builder.Services, serviceKey, nameof(AddMailKitEmailSteps));
		SmtpSettingsRegistration.Add(builder.Services, serviceKey);

		// A null key is the unkeyed registration.
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<MailKitEmailOptions>, MailKitEmailOptionsValidator>());
		_ = builder.Services.AddOptions<MailKitEmailOptions>(key ?? Microsoft.Extensions.Options.Options.DefaultName).ValidateOnStart();
		builder.Services.TryAddKeyedTransient<IEmailSteps>(key, (provider, _) => new MailKitEmailSteps(
			SmtpSettingsRegistration.Resolve(provider, key),
			key is null
				? provider.GetRequiredService<IOptions<MailKitEmailOptions>>().Value
				: provider.GetRequiredService<IOptionsMonitor<MailKitEmailOptions>>().Get(key),
			provider.GetService<IConnectionSource>(),
			provider.GetService<IConnectionAccessTokenProvider>(),
			provider.GetService<ILogger<MailKitEmailSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IEmailSteps>(serviceKey);
	}

	/// <summary>
	/// Registers <see cref="IMailboxSteps"/>, which finds, reads and moves messages over IMAP and saves their attachments, and the tester of the connection
	/// type <c>imap</c>.
	/// </summary>
	/// <param name="builder">The builder of the worker.</param>
	/// <param name="serviceKey">The service key of this registration, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="builder"/>, for further calls.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts or the steps are resolved and a limit of <see cref="MailKitMailboxOptions"/> cannot be used, or the host has no
	/// connection services.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The host registers the connection services with <c>AddConnections</c>, and every mailbox is a connection of type <c>imap</c>: see
	/// <see cref="IMailboxSteps"/>. The registration does not depend on who sends: it goes with <c>AddSmtpEmailSteps</c>,
	/// with <see cref="AddMailKitEmailSteps"/> or with neither.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddMailKitMailboxSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// A null key is the unkeyed registration.
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<MailKitMailboxOptions>, MailKitMailboxOptionsValidator>());
		_ = builder.Services.AddOptions<MailKitMailboxOptions>(key ?? Microsoft.Extensions.Options.Options.DefaultName).ValidateOnStart();
		builder.Services.TryAddSingleton(static provider => new ImapConnector(
			provider.GetRequiredService<IConnectionSecrets>(), provider.GetRequiredService<IConnectionAccessTokenProvider>()));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, ImapConnectionTester>(static provider => new ImapConnectionTester(
			provider.GetRequiredService<ImapConnector>(), provider.GetService<TimeProvider>() ?? TimeProvider.System)));
		builder.Services.TryAddKeyedTransient<IMailboxSteps>(key, (provider, _) =>
		{
			// Read first: a host without the connection services gets the failure of the validator, which says what to call
			MailKitMailboxOptions options = provider.GetRequiredService<IOptionsMonitor<MailKitMailboxOptions>>()
				.Get(key ?? Microsoft.Extensions.Options.Options.DefaultName);
			return new MailKitMailboxSteps(
				provider.GetRequiredService<IConnectionSource>(),
				provider.GetRequiredService<IConnectionRedactor>(),
				provider.GetRequiredService<ImapConnector>(),
				options,
				provider.GetService<ILogger<MailKitMailboxSteps>>(),
				provider.GetService<IMeterFactory>());
		});

		return builder.AddAnnotatedStepsFromInterface<IMailboxSteps>(serviceKey);
	}
}
