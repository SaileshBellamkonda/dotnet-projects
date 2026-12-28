// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>How every sender of the email steps registers and reads <see cref="SmtpSettings"/>.</summary>
internal static class SmtpSettingsRegistration
{
	/// <summary>Registers the validation of the settings of one registration, at start-up and when they are resolved.</summary>
	/// <param name="services">The services of the worker.</param>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> for the default one.</param>
	public static void Add(IServiceCollection services, string? serviceKey)
	{
		// Refuse settings that carry a credential without TLS when the options are resolved, before any connection is made
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SmtpSettings>, SmtpSettingsValidator>());

		// The [Required] attribute is not evaluated by the options system itself: validate the same rule when the host starts
		// (the validator above runs for the same options at that point).
		_ = services.AddOptions<SmtpSettings>(string.IsNullOrWhiteSpace(serviceKey) ? Microsoft.Extensions.Options.Options.DefaultName : serviceKey)
			.Validate(static settings => !string.IsNullOrWhiteSpace(settings.Host), "SmtpSettings.Host is required.")
			.ValidateOnStart();
	}

	/// <summary>Reads the settings of one registration.</summary>
	/// <param name="provider">The provider the sender is resolved from.</param>
	/// <param name="key">The service key of the registration, or <see langword="null"/> for the default one.</param>
	/// <returns>The settings. The default instance is computed once and is not reloaded; a keyed one is read each time.</returns>
	public static SmtpSettings Resolve(IServiceProvider provider, string? key)
		=> key is null
			? provider.GetRequiredService<IOptions<SmtpSettings>>().Value
			: provider.GetRequiredService<IOptionsMonitor<SmtpSettings>>().Get(key);
}
