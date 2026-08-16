// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Mail.Internal;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// Provides extension methods for registering SMTP email steps with the Workflow worker builder.
/// </summary>
/// <remarks>
/// <para>
/// This static class enables seamless integration of SMTP email capabilities into workflows by registering
/// <see cref="IEmailSteps"/> implementations with the dependency injection container and worker builder.
/// </para>
/// <para>
/// Key features:
/// <list type="bullet">
///   <item>Support for both default and keyed service registrations to enable multi-tenant email configurations</item>
///   <item>Automatic resolution of <see cref="SmtpSettings"/> from configuration via options pattern</item>
///   <item>Integration with logging and OpenTelemetry metrics for observability</item>
///   <item>Automatic discovery and registration of all annotated email steps</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso cref="IEmailSteps"/>
/// <seealso cref="SmtpSettings"/>
/// <seealso cref="IWorkflowWorkerBuilder"/>
public static class WorkflowStepsMailWorkerBuilderExtensions
{
	/// <summary>
	/// Registers SMTP email steps with the Workflow worker builder, enabling email notification capabilities in durable workflows.
	/// </summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> instance to configure.</param>
	/// <param name="serviceKey">An optional service key for keyed dependency injection scenarios, supporting multi-tenant or multi-configuration email setups.</param>
	/// <returns>
	/// The configured <see cref="IWorkflowWorkerBuilder"/> for method chaining.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="builder"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts or the steps are resolved and the <see cref="SmtpSettings"/> have no <see cref="SmtpSettings.Host"/>, or carry a <see cref="SmtpSettings.Credential"/> while <see cref="SmtpSettings.UseSSL"/> is <see langword="false"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method registers <see cref="IEmailSteps"/> implementation with the dependency injection container and automatically
	/// discovers all annotated steps for workflow use. It supports both default (non-keyed) and keyed registrations.
	/// </para>
	/// <para>
	/// Registration behavior:
	/// <list type="bullet">
	///   <item>When <paramref name="serviceKey"/> is <see langword="null"/> or empty, registers as a transient service using <see cref="IOptions{TOptions}"/></item>
	///   <item>When <paramref name="serviceKey"/> is provided, registers as a keyed transient service using <see cref="IOptionsMonitor{TOptions}"/></item>
	///   <item>Resolves optional <see cref="ILogger{TCategoryName}"/> and <see cref="IMeterFactory"/> for observability</item>
	///   <item>Automatically registers all steps annotated in <see cref="IEmailSteps"/> interface</item>
	/// </list>
	/// </para>
	/// <para>
	/// Configuration requirements:
	/// <see cref="SmtpSettings"/> must be configured in application settings under the appropriate configuration section.
	/// For keyed registrations, use named options configuration matching the service key.
	/// The required <see cref="SmtpSettings.Host"/> and the credential rule below are validated when the host starts (<c>ValidateOnStart</c>), so a missing value fails the start instead of the first send.
	/// The default registration reads <see cref="IOptions{TOptions}"/>, whose value is computed once per container and is not reloaded; a keyed registration reads the current value of <see cref="IOptionsMonitor{TOptions}"/> for its key.
	/// A <see cref="SmtpSettings.Credential"/> is accepted only together with <see cref="SmtpSettings.UseSSL"/>: the registration adds an <see cref="IValidateOptions{TOptions}"/> that refuses the settings otherwise, so credentials are never sent in clear text.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Register default SMTP email steps
	/// builder.AddSmtpEmailSteps();
	///
	/// // Register SMTP email steps with a service key for multi-tenant scenarios
	/// builder.AddSmtpEmailSteps("TenantA");
	/// </code>
	/// </example>
	public static IWorkflowWorkerBuilder AddSmtpEmailSteps(
		this IWorkflowWorkerBuilder builder,
		string? serviceKey = null)
	{
		// Ensure the builder argument is not null
		ArgumentNullException.ThrowIfNull(builder);

		// Refuse settings that carry a credential without TLS when the options are resolved, before any connection is made
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SmtpSettings>, SmtpSettingsValidator>());

		// The [Required] attribute is not evaluated by the options system itself: validate the same rule when the host starts
		// (the credential validator above runs for the same options at that point).
		_ = builder.Services.AddOptions<SmtpSettings>(string.IsNullOrWhiteSpace(serviceKey) ? Microsoft.Extensions.Options.Options.DefaultName : serviceKey)
			.Validate(static settings => !string.IsNullOrWhiteSpace(settings.Host), "SmtpSettings.Host is required.")
			.ValidateOnStart();

		// If no serviceKey is provided, register as transient for default SMTP email steps
		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			builder.Services.TryAddTransient<IEmailSteps>(provider =>
			{
				// Resolve SMTP settings from options (default instance)
				IOptions<SmtpSettings> smtpDetailsSnapshot = provider.GetRequiredService<IOptions<SmtpSettings>>();
				// Resolve optional logger and meter factory
				ILogger<SmtpEmailSteps>? logger = provider.GetService<ILogger<SmtpEmailSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate SmtpEmailSteps with resolved dependencies
				return new SmtpEmailSteps(smtpDetailsSnapshot.Value, logger, meterFactory);
			});
		}
		else
		{
			// Register a keyed transient for IEmailSteps using the provided serviceKey
			builder.Services.TryAddKeyedTransient<IEmailSteps>(serviceKey, (provider, _) =>
			{
				// Resolve SMTP settings for the specific service key
				IOptionsMonitor<SmtpSettings> smtpDetailsSnapshot = provider.GetRequiredService<IOptionsMonitor<SmtpSettings>>();
				SmtpSettings smtpDetails = smtpDetailsSnapshot.Get(serviceKey);
				// Resolve optional logger and meter factory
				ILogger<SmtpEmailSteps>? logger = provider.GetService<ILogger<SmtpEmailSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate SmtpEmailSteps with resolved dependencies
				return new SmtpEmailSteps(smtpDetails, logger, meterFactory);
			});
		}
		// Register all steps annotated in IEmailSteps interface for automatic discovery
		return builder.AddAnnotatedStepsFromInterface<IEmailSteps>(serviceKey);
	}
}
