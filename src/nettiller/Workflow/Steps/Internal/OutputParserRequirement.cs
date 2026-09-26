// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// The start-up check that the workflow steps of a credential domain have something to parse command output with: a template engine, or an output parser that the host chose.
/// </summary>
/// <remarks>
/// <para>
/// The check cannot be a feature requirement, because a requirement names one seam and one key, and the two ways to satisfy this one are on two seams: the template engine seam, and an output parser that the host chose with
/// <c>UseOutputParser</c>, which records nothing. It asks the container instead: the credential domain is satisfied when a parser is registered for it, the keyed one or else the default one, as
/// the client of the domain resolves it. The check asks whether a registration exists and resolves nothing, so a provider that fails to be created (a template directory that is missing) fails at its first use and not at the start of the host.
/// A template engine registers its parser, and so does <c>UseOutputParser</c>, so no verb is forced and no template group is chosen for the host.
/// </para>
/// <para>
/// The check is the validation of options of a type of its own (<see cref="OutputParserRequirementOptions"/>), one named instance for each credential domain, which the host validates at its start (<c>ValidateOnStart</c>); a container
/// that is built without a host never runs it. It does not touch the validation of <see cref="NetTillerOptions"/>, which stays the choice of the host (<c>validateOptionsOnStart</c>). The text is fixed: it holds no value of the host.
/// </para>
/// </remarks>
/// <param name="services">The container, which is asked whether a parser is registered when the options are validated.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container as an IValidateOptions<OutputParserRequirementOptions>.")]
internal sealed class OutputParserRequirement(IServiceProvider services) : IValidateOptions<OutputParserRequirementOptions>
{
	/// <summary>The fixed text of the failure.</summary>
	internal const string MISSING_MESSAGE = "The NetTiller workflow steps need a template engine or an output parser, and neither is registered. Call UseTextExtractTemplates (or the verb of another template engine), or choose a parser with UseOutputParser.";

	/// <summary>Registers the check for a credential domain, and switches on the validation of its options at the start of the host.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> or blank for the default domain.</param>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	internal static void Add(IServiceCollection services, string? serviceKey)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OutputParserRequirementOptions>, OutputParserRequirement>());
		_ = services.AddOptions<OutputParserRequirementOptions>(string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey).ValidateOnStart();
	}

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, OutputParserRequirementOptions options)
	{
		bool found = string.IsNullOrEmpty(name) ? IsRegistered(null) : IsRegistered(name) || IsRegistered(null);
		return found ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(MISSING_MESSAGE);
	}

	// Asks whether a parser is registered, and resolves none; a container that cannot answer the question is asked for the parser itself, as the check did before it asked.
	private bool IsRegistered(string? key)
	{
		if (key is null)
		{
			return services.GetService<IServiceProviderIsService>() is { } registered ? registered.IsService(typeof(ICliOutputParser)) : services.GetService<ICliOutputParser>() is not null;
		}

		return services.GetService<IServiceProviderIsKeyedService>() is { } keyed ? keyed.IsKeyedService(typeof(ICliOutputParser), key) : services.GetKeyedService<ICliOutputParser>(key) is not null;
	}
}
