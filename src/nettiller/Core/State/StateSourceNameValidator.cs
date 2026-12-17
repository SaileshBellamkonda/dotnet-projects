// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The state-source seam is experimental; NetTiller.Core registers, validates and lists it itself.

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Fails the start of the host when two different state sources, or two different inventory sources, answer to one name.
/// </summary>
/// <remarks>
/// <para>
/// A source that is added by type is known to the feature log by its type, and its <see cref="IStateSource.Name"/> or <see cref="IDeviceInventorySource.Name"/> only once the container has created it, so the verbs cannot
/// tell at the call that a source of another package answers to the same name. The registries keep the first source of a name and drop the others without a word, which would let a package silently lose its source. This
/// check creates the sources, as the registries do, and reports a name that two sources of different types answer to as a problem of the state-source or the inventory-source seam, with the fixed text of every other problem
/// of the log. The same source type twice is one source, as the verbs keep it. A name that is not valid is left to the registry, which refuses it with its own text when it is created. The names are compared ignoring case,
/// as the registries compare them.
/// </para>
/// <para>
/// It validates <see cref="FeatureValidationOptions"/>, which the host validates on start, and not <see cref="NetTillerOptions"/>: a source may use the options of NetTiller while it is created, and a validation of those
/// options that created the sources would be asked for the options it is validating.
/// </para>
/// </remarks>
/// <param name="provider">The service provider that creates the sources.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container as an IValidateOptions.")]
internal sealed class StateSourceNameValidator(IServiceProvider provider) : IValidateOptions<FeatureValidationOptions>
{
	/// <summary>The text of the problem of a name that two different sources answer to.</summary>
	internal const string NAME_TAKEN = "Two different sources answer to this name, so only the first one registered would be used. Give each source a name of its own.";

	/// <summary>Registers the check, once for a service collection, so that a source that is added by type is judged when the host starts.</summary>
	/// <param name="services">The service collection.</param>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	internal static void Register(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<FeatureValidationOptions>, StateSourceNameValidator>());
	}

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, FeatureValidationOptions options)
	{
		List<string> failures = [];
		Check(FeatureSeams.STATE_SOURCE, [.. provider.GetServices<IStateSource>().Select(static source => (source.Name, source.GetType()))], failures);
		Check(FeatureSeams.INVENTORY_SOURCE, [.. provider.GetServices<IDeviceInventorySource>().Select(static source => (source.Name, source.GetType()))], failures);
		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	private static void Check(string seam, List<(string Name, Type Type)> sources, List<string> failures)
	{
		Dictionary<string, (string Name, Type Type)> first = new(StringComparer.OrdinalIgnoreCase);
		HashSet<string> reported = new(StringComparer.OrdinalIgnoreCase);
		foreach ((string Name, Type Type) source in sources)
		{
			if (!FeatureNames.IsValidName(source.Name))
			{
				continue;
			}

			if (!first.TryGetValue(source.Name, out (string Name, Type Type) held))
			{
				first[source.Name] = source;
			}
			else if (held.Type != source.Type && reported.Add(source.Name))
			{
				failures.Add(FeatureValidator.ProblemMessage(new FeatureFinding(seam, held.Name, Domain: null, FeatureSeverity.Problem, NAME_TAKEN, FeatureOwners.CORE)));
			}
		}
	}
}
