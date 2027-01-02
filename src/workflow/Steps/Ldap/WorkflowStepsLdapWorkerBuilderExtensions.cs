// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Ldap.Internal;

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>Registers the LDAP steps with a Workflow worker.</summary>
public static class WorkflowStepsLdapWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="ILdapSteps"/>, the tester of the connection type <c>ldap</c> and the guard of that type.</summary>
	/// <param name="builder">The worker to register with.</param>
	/// <param name="serviceKey">A key for a second registration with its own <see cref="LdapStepOptions"/>; the step names start with it.</param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services, or with an option that cannot be used.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. The connection type <c>ldap</c> is
	/// guarded: another step reaches such a connection only when its allowed steps name it. The tester reads the unkeyed options.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddLdapSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<LdapStepOptions>(optionsName)
			.Validate(static options => options.AllowedBaseDns.Concat(options.AllowedGroupDns).All(IsName),
				"LdapStepOptions.AllowedBaseDns and AllowedGroupDns must be distinguished names.")
			.Validate(static options => options.AllowedWriteOperations.All(LdapSteps.IsWriteOperation),
				"LdapStepOptions.AllowedWriteOperations holds a name that is no write step.")
			.Validate(static options => options.AllowedObjectClasses.All(LdapAttributes.IsName),
				"LdapStepOptions.AllowedObjectClasses must be object class names.")
			.Validate(static options => options.MaxResults is > 0 and <= 1000, "LdapStepOptions.MaxResults must be between 1 and 1000.")
			.Validate(static options => options.Timeout > TimeSpan.Zero && options.Timeout <= TimeSpan.FromHours(1), "LdapStepOptions.Timeout must be between zero and an hour.")
			.Validate(static options => string.IsNullOrEmpty(options.TrustedCertificateDirectory) || Path.IsPathFullyQualified(options.TrustedCertificateDirectory),
				"LdapStepOptions.TrustedCertificateDirectory must be an absolute path.")
			.ValidateOnStart();

		_ = builder.Services.AddOptions<LdapStartCheck>(optionsName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionSecrets))
					&& registered.IsService(typeof(IConnectionRedactor)),
				"The LDAP steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		// Not TryAdd: each registration adds its own prefix, and the connections join them
		string[] owners = [key is null ? LdapSteps.STEP_PREFIX : $"{key}/{LdapSteps.STEP_PREFIX}"];
		_ = builder.Services.AddSingleton(new GuardedConnectionType(LdapSettingsReader.TYPE, owners));

		builder.Services.TryAddSingleton<LdapSessions>();
		builder.Services.TryAddSingleton(static provider => new LdapSettingsReader(provider.GetRequiredService<IConnectionSecrets>()));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, LdapConnectionTester>(static provider => new LdapConnectionTester(
			provider.GetRequiredService<LdapSettingsReader>(),
			provider.GetRequiredService<LdapSessions>(),
			provider.GetRequiredService<IOptionsMonitor<LdapStepOptions>>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));

		builder.Services.TryAddKeyedTransient<ILdapSteps>(key, (provider, _) => new LdapSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<LdapSettingsReader>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<LdapSessions>(),
			provider.GetRequiredService<IOptionsMonitor<LdapStepOptions>>().Get(optionsName),
			provider.GetService<ILogger<LdapSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<ILdapSteps>(serviceKey);
	}

	private static bool IsName(string text)
	{
		try
		{
			_ = DistinguishedName.Parse(text);
			return true;
		}
		catch (FormatException)
		{
			return false;
		}
	}
}
