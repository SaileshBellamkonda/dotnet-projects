// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// The template sources, the extraction options and the start-up check of a service collection and the providers that were added to it with <c>AddTemplateProvider</c>, with the credential domain each was added for.
/// </summary>
/// <remarks>
/// <para>
/// One registry lives in a service collection, found by looking for its instance among the descriptors (the collection is the only state a builder has), and it is also registered as a singleton. It does not use
/// <c>TryAddEnumerable</c> with an instance, because that de-duplicates by the runtime type and would drop a second provider of the same type that another plugin added.
/// </para>
/// <para>
/// An addition is identified by its credential domain and by what was added: the type for <c>AddTemplateProvider&lt;T&gt;</c> and the instance itself for <c>AddTemplateProvider(provider)</c>. The same identification
/// twice in a domain adds nothing. A composition for a domain holds the additions of the default domain and of that domain in the order they were added, each identification once.
/// </para>
/// <para>
/// The registry holds no provider that a container creates (the directory provider and the pack providers, which the <see cref="TemplateSourceCache"/> of the container keeps, and a provider that was added by type): those
/// instances belong to the container, and a service collection can build several containers. It holds only what the host handed over (the instances that were added, and the providers of the options). The registry never
/// calls a provider factory while it holds its lock.
/// </para>
/// </remarks>
internal sealed class TemplateProviderRegistry
{
	/// <summary>The message of a provider that was added to a registration that selects no template sources; it names nothing, so no value of the host appears in it.</summary>
	internal const string MISSING_SOURCES_MESSAGE = "A template provider was added with AddTemplateProvider, but UseTextExtractTemplates was not called for this registration, so there are no template sources to add it to. Call UseTextExtractTemplates as well.";

	private readonly Lock _gate = new();

	private readonly List<Entry> _entries = [];

	private TemplateSources? _sources;

	private ExtractOptions _extraction = ExtractOptions.Default;

	private TemplateStartupValidation.Target? _startup;

	/// <summary>Gets the extraction options of the latest call of <c>UseTextExtractTemplates</c>, which every parser of the package applies.</summary>
	/// <value>The options; <see cref="ExtractOptions.Default"/> before the first call.</value>
	internal ExtractOptions Extraction
	{
		get
		{
			lock (_gate)
			{
				return _extraction;
			}
		}
	}

	/// <summary>Gets what the start of the host checks, as the latest call of <c>UseTextExtractTemplates</c> asked.</summary>
	/// <value>The template directory and the options for reading it; <see langword="null"/> when that call asked for no check or named no directory, and before the first call.</value>
	internal TemplateStartupValidation.Target? Startup
	{
		get
		{
			lock (_gate)
			{
				return _startup;
			}
		}
	}

	/// <summary>Finds the registry of a service collection, or creates and registers it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The registry of <paramref name="services"/>.</returns>
	internal static TemplateProviderRegistry For(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType == typeof(TemplateProviderRegistry) && descriptor.ImplementationInstance is TemplateProviderRegistry existing)
			{
				return existing;
			}
		}

		TemplateProviderRegistry registry = new();
		services.AddSingleton(registry);
		return registry;
	}

	/// <summary>Remembers the template sources, the extraction options and the start-up check of a call of <c>UseTextExtractTemplates</c>; the later call wins, and what was held is dropped.</summary>
	/// <param name="sources">The sources of the call.</param>
	/// <param name="extraction">The extraction options of the call.</param>
	/// <param name="startup">What the start of the host checks, or <see langword="null"/> for nothing.</param>
	internal void ReplaceSources(TemplateSources sources, ExtractOptions extraction, TemplateStartupValidation.Target? startup)
	{
		ArgumentNullException.ThrowIfNull(sources);
		ArgumentNullException.ThrowIfNull(extraction);

		lock (_gate)
		{
			_sources = sources;
			_extraction = extraction;
			_startup = startup;
		}
	}

	/// <summary>Records a provider that was added for a credential domain.</summary>
	/// <param name="domain">The service key of the credential domain, or <see langword="null"/> for the default domain, whose additions every domain shares.</param>
	/// <param name="identity">What was added: a <see cref="Type"/> or the provider instance; it is compared by reference.</param>
	/// <param name="resolve">Gets the provider from a container.</param>
	/// <returns><see langword="true"/> when the addition is new; <see langword="false"/> when the same identification was already added for the domain.</returns>
	internal bool Add(string? domain, object identity, Func<IServiceProvider, ITextExtractTemplateProvider> resolve)
	{
		ArgumentNullException.ThrowIfNull(identity);
		ArgumentNullException.ThrowIfNull(resolve);

		lock (_gate)
		{
			if (_entries.Exists(entry => string.Equals(entry.Domain, domain, StringComparison.Ordinal) && ReferenceEquals(entry.Identity, identity)))
			{
				return false;
			}

			_entries.Add(new Entry(domain, identity, resolve));
			return true;
		}
	}

	/// <summary>Composes the template provider of a credential domain.</summary>
	/// <param name="services">The container that creates the providers that were added by type.</param>
	/// <param name="domain">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The provider that the parser of the domain asks: with no provider added, exactly the provider of the sources.</returns>
	/// <exception cref="InvalidOperationException">No call of <c>UseTextExtractTemplates</c> selected template sources (<see cref="MISSING_SOURCES_MESSAGE"/>), or the container cannot create a provider.</exception>
	/// <exception cref="DirectoryNotFoundException">The template directory does not exist.</exception>
	internal ITextExtractTemplateProvider Create(IServiceProvider services, string? domain)
	{
		ArgumentNullException.ThrowIfNull(services);

		TemplateSources sources;
		List<Func<IServiceProvider, ITextExtractTemplateProvider>> visible = [];
		lock (_gate)
		{
			sources = _sources ?? throw new InvalidOperationException(MISSING_SOURCES_MESSAGE);
			List<object> seen = [];
			foreach (Entry entry in _entries)
			{
				if ((entry.Domain is null || string.Equals(entry.Domain, domain, StringComparison.Ordinal)) && !seen.Exists(identity => ReferenceEquals(identity, entry.Identity)))
				{
					seen.Add(entry.Identity);
					visible.Add(entry.Resolve);
				}
			}
		}

		List<ITextExtractTemplateProvider> added = [];
		foreach (Func<IServiceProvider, ITextExtractTemplateProvider> resolve in visible)
		{
			added.Add(resolve(services));
		}

		return sources.Compose(added, services.GetRequiredService<TemplateSourceCache>());
	}

	private sealed class Entry(string? domain, object identity, Func<IServiceProvider, ITextExtractTemplateProvider> resolve)
	{
		internal string? Domain { get; } = domain;

		internal object Identity { get; } = identity;

		internal Func<IServiceProvider, ITextExtractTemplateProvider> Resolve { get; } = resolve;
	}
}
