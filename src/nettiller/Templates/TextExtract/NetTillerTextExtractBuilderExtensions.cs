// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Extension methods that add TextExtract template parsing to a NetTiller registration.
/// </summary>
/// <remarks>
/// <para>
/// <c>UseTextExtractTemplates</c> registers TextExtract as a template engine of the container, so a command run with <see cref="CommandOptions.ParseOutput"/> returns records, and the structured chain of NetTiller presents the same records as a document.
/// It registers no <see cref="IStructuredOutputParser"/>: NetTiller already adapts the <see cref="ICliOutputParser"/> of the host into its chain. The platforms that a device type falls back to (for example <c>cisco_ios</c> for <c>cisco_xe</c>) are
/// asked one after the other by the callers of the parser. The verb takes the template packs of the host through <see cref="ITemplatesBuilder"/>, registers the engine on the template-engine seam, which is exclusive for each format, and replaces an
/// earlier call instead of ignoring the later one; the parser of the container routes each platform to the engine that claims it, and sends a platform that no engine claims to the engine when it is the only one. A parser that the host chose with
/// <see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/> replaces the parser of the container whether it is chosen before or after the verb.
/// </para>
/// <para>
/// <c>AddTemplateProvider</c> adds a provider to the template sources without replacing them, so that several packages, or a package and the host, can each contribute templates: the providers that were added are asked after the
/// template directory and the <see cref="TextExtractTemplateOptions.Providers"/> of the host and before the template packs, in the order they were added. A provider that was added through the default builder is
/// asked in every credential domain; one that was added through a builder with a service key is asked in that domain only, and that domain then gets a parser of its own (registered with the service key) over the sources
/// of the host and the providers it sees. The same type, or the same instance, added again to a domain is asked once. The verb registers no parser of the default domain and states that a template engine is required:
/// a host that adds a provider and selects no engine with <c>UseTextExtractTemplates</c> fails to start.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller("NetTiller")
///     .UseTextExtractTemplates(static _ => { }, static options => options.TemplateDirectory = "/etc/nettiller/templates");
/// </code>
/// </example>
public static class NetTillerTextExtractBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Templates.TextExtract";

	/// <summary>The fixed text of the problem of a credential domain whose keyed output parser a keyed template engine registered before a template provider of the domain was added, so that the provider would never be asked.</summary>
	internal const string PARSER_TAKEN = "The credential domain has a template provider and a template engine of its own, and only one of them can supply its output parser, so the other one is never asked. Use one of them for the credential domain, or choose its output parser with UseOutputParser.";

	/// <summary>Uses TextExtract as the template engine of the container: it reads the templates, registers the engine, and makes the parser of the container route the platforms of the engine to it.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configureTemplates">A callback that adds and removes template packs, and updates and removes single templates, on the <see cref="ITemplatesBuilder"/> of the engine; it runs once, immediately, before the options.</param>
	/// <param name="configure">An optional callback that selects the template sources, the match timeout, the validation at the start of the host, the limits of an extraction and the strictness of the types; the options are read once, immediately, after <paramref name="configureTemplates"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configureTemplates"/> is <see langword="null"/>, or a pack that <paramref name="configureTemplates"/> added has a member that is <see langword="null"/> (the exception names the member).</exception>
	/// <exception cref="ArgumentException">A pack that <paramref name="configureTemplates"/> added has an id or a platform that is not a valid name; the message never repeats the value.</exception>
	/// <exception cref="InvalidOperationException">
	/// <see cref="TextExtractTemplateOptions.MatchTimeout"/> is outside the range that the engine accepts, <see cref="TextExtractTemplateOptions.Limits"/> is <see langword="null"/> or holds a limit that is not greater than zero,
	/// or <see cref="TextExtractTemplateOptions.Providers"/> holds a <see langword="null"/> entry.
	/// </exception>
	/// <remarks>
	/// <para>
	/// <b>One engine for each format, for the whole container.</b> The verb selects the engine on the template-engine seam, which is exclusive for each key; the key is the id of the content format of TextExtract. A second call replaces the first as a whole
	/// (its packs, its sources and its options), and says so as information: a later call is never ignored silently. Repeating a call leaves one registration of the engine, one provider and one parser. The
	/// engine belongs to the container and not to a credential domain, because parsing holds no credentials: a call from a builder with a service key registers the engine for every domain, and a call from a second builder is a problem of the feature log,
	/// as for every selection of the whole container. An engine of another format is registered beside it and does not replace it.
	/// </para>
	/// <para>
	/// <b>The packs.</b> The packs that <paramref name="configureTemplates"/> holds once its operations were applied are handed to the registration, which reports a pack that TextExtract cannot read, and the platforms of the readable ones are claimed.
	/// </para>
	/// <para>
	/// <b>The validation at the start of the host.</b> With <see cref="TextExtractTemplateOptions.ValidateOnStart"/> and a <see cref="TextExtractTemplateOptions.TemplateDirectory"/>, the start of the host reads and checks the directory and fails when it
	/// is broken. The check follows the latest call, like every option of this verb: a later call that does not ask for it switches it off.
	/// </para>
	/// <para>
	/// <b>The single templates.</b> <see cref="ITemplatesBuilder.UpdateTemplate"/> replaces the content of a template that a pack held at the time of the call holds, and <see cref="ITemplatesBuilder.RemoveTemplate"/> hides it; the effect is by
	/// the name of the template and is part of the pack: the content that replaced a template is read wherever a row of the catalog lists the name and when the template is asked for by name, and a removed template is not served, so a lookup of
	/// a row that lists it finds no template and the next source, and then the fallback platform of the device type, is asked. A call about a template that no held pack holds is a problem of the feature log for an update and information for
	/// a removal, and so is an update whose content has errors, which is not applied; each finding names the platform and the template with fixed text and never repeats the content. The directory and the providers are not
	/// changed by these calls: a removal of a template that only they hold is information that says so, and the template is still served. Removing one template hides the whole catalog row that lists it, and the rows after it in the catalog of that pack
	/// are not tried; an update is parsed alone, not as a member of the template set of its row; two platforms of one pack share a change; removing a pack drops its changes, and adding a pack of the same id keeps them. A template that is asked
	/// for by name has no platform, so the packs that read the same source instance answer it alike: the last change of the name made through any of them decides, whichever of them answers, while a lookup by platform and command sees the
	/// changes of its own pack only.
	/// See <see cref="TextExtractTemplateBuilder"/> for the rules of their order and for these details.
	/// </para>
	/// <para>
	/// <b>The packs as template sources.</b> The readable packs are template sources too: they are asked in the order they were added, after the template directory, the providers of the options and the providers that were added.
	/// A pack serves a platform it declares and no other, and only while some registered device type lists the platform (a name that <see cref="DeviceDriver.GetTemplatePlatforms(string)"/> returns for a device type of the
	/// drivers of the container, a fallback platform included); the registry of the drivers is asked for at every lookup and its platforms are collected once for each registry instance, on the first lookup that needs them, so removing a driver stops the packs of its platform whatever the order of the calls, and a pack of a platform that no driver lists is never served.
	/// The template directory and the providers are not filtered in this way, and a template that is asked for by name is answered whatever its platform. A pack is read only when a lookup for one of its served platforms, or for a template it holds, needs it. A pack is read through its first variant in the format of
	/// TextExtract, whose source holds <c>index.textextract-catalog</c> and one <c>&lt;name&gt;.textextract</c> resource per template, named like the files of a template directory, at its root. A pack that declares a platform but whose
	/// source has no usable catalog fails the parse of that platform, as a directory without a catalog does; a template that is asked for by name is answered by any pack whose source holds it and whose catalog is usable.
	/// </para>
	/// <para>
	/// <b>The platforms that the engine claims.</b> The container routes a platform to the engine that claims it, and a platform that no engine claims is a missing template, also when a template is asked for by name. TextExtract claims the platforms of
	/// the platforms of its readable packs, and no other: a template directory and the providers of the options cannot say which platforms they
	/// serve without being read, so they claim none; their platforms are served only when they are also the platform of a readable pack.
	/// </para>
	/// <para>
	/// <b>Several engines.</b> A platform that another engine of the container claims too is reported once for each platform, by the registration of whichever engine is registered second. An engine that holds a template pack that it reads for the
	/// platform answers it before an engine that only lists it, whichever was registered first, and of two claims of the same kind the engine registered later answers it. When both engines hold such a pack for
	/// the platform the report is a problem and the host does not start; in every other case it is information.
	/// A parser that the host chose with <see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/> replaces the parser of the container whether it is chosen before or after this call.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddNetTiller("NetTiller")
	///     .UseTextExtractTemplates(static templates => templates.AddPack("Contoso.Templates", pack), static options => options.TemplateDirectory = "/etc/nettiller/templates");
	/// </code>
	/// </example>
	public static INetTillerBuilder UseTextExtractTemplates(this INetTillerBuilder builder, Action<ITemplatesBuilder> configureTemplates, Action<TextExtractTemplateOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configureTemplates);

		// The engine belongs to the whole container, so its builder has no service key: the registration is not keyed, whichever builder made the call.
		TextExtractTemplateBuilder templates = new(builder.Services, null);
		configureTemplates(templates);

		TextExtractTemplateOptions options = new();
		configure?.Invoke(options);
		(TemplateSources sources, TemplateStartupValidation.Target? startup) = SelectSources(options, templates.Packs, templates.Changes, templates.ChangesByName);
		ExtractOptions extraction = SelectExtraction(options);

		TemplateEngineRegistration registration = new(
			TextExtractTemplateBuilder.FORMAT,
			ClaimedPlatforms(templates.Packs),
			OWNER,
			static provider => CreateParser(provider, provider.GetRequiredService<ITextExtractTemplateProvider>()));

		// The registration checks every pack before it registers anything, so a pack that is refused leaves the engine of an earlier call as it was.
		registration.AddTo(templates, templates.Packs);
		templates.Flush();
		RemoveSupersededRegistrations(builder.Services, registration);
		FeatureOperations.Select(builder, OWNER, FeatureSeams.TEMPLATE_ENGINE, TextExtractTemplateBuilder.FORMAT, FeatureScope.Container);

		// The later call replaces the sources and the extraction options of the earlier one. The providers that the sources create belong to the container: each container built from the collection gets its own, with its own caches.
		TemplateProviderRegistry registry = TemplateProviderRegistry.For(builder.Services);
		registry.ReplaceSources(sources, extraction, startup);
		builder.Services.TryAddSingleton(static provider => new TemplateSourceCache(provider.GetRequiredService<DeviceDriverRegistry>));
		RegisterSharedProvider(builder.Services, registry);
		if (startup is not null)
		{
			TemplateStartupValidation.Register(builder.Services);
		}

		return builder;
	}

	/// <summary>Adds a template provider to the template sources, for the credential domain of the builder.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="provider">The provider; it must be safe for concurrent calls, like every <see cref="ITextExtractTemplateProvider"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="provider"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Order.</b> The sources are asked in this order: the <see cref="TextExtractTemplateOptions.TemplateDirectory"/>, the <see cref="TextExtractTemplateOptions.Providers"/> of the host, the providers that were added
	/// with this method in the order they were added, then the template packs of <see cref="UseTextExtractTemplates"/> in the order they were added. For a platform and a command the first source that has an entry decides, even when its templates are broken. The order does not depend on the
	/// order of the calls: a provider that is added before <see cref="UseTextExtractTemplates"/> is composed the same way, so a package can add its provider whether or not the host has selected its sources yet.
	/// </para>
	/// <para>
	/// <b>Domains.</b> A provider that is added through the default builder is asked in every credential domain. A provider that is added through a builder with a service key is asked in that domain only, and only that
	/// domain gets a parser (and a provider) registered under the service key; a domain without a provider of its own uses the shared parser. A parser that the host chose for the default domain with
	/// <see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/> stays the parser of such a domain, and a parser chosen for the domain wins in either order. A verb of a package gets all this for free, because
	/// it is called with the builder of each domain. A keyed domain has one keyed parser, so a keyed template engine of another package (a verb that registers an engine through a builder with a service key) and a keyed provider of the same domain cannot
	/// both supply it: whichever verb runs second records a problem for the domain with fixed text, whose key is the name of the domain, and the start of the host fails with it. A parser that the host chose for the domain with
	/// <see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/> is not a conflict and wins.
	/// </para>
	/// <para>
	/// <b>Once.</b> The same instance added again to a domain is asked once. Two instances of one type are two providers, so a second package that adds an in-memory provider of the same type as the first does not lose its
	/// templates; a package that wants one provider per domain adds it by type, with <see cref="AddTemplateProvider{T}"/>.
	/// </para>
	/// <para>
	/// <b>Sources and the engine.</b> The sources come from <see cref="UseTextExtractTemplates"/>, whose later call replaces the sources of the earlier one. The verb states that the template engine of TextExtract is required, so a host that adds a provider and
	/// does not call <see cref="UseTextExtractTemplates"/> fails to start with the fixed text of the feature requirement, and the resolution of a provider fails with an <see cref="InvalidOperationException"/> that has a fixed message; no parser is registered by
	/// this verb for the default domain, which gets its parser only from the engine. A <see cref="ITextExtractTemplateProvider"/> that the host registered itself for the default domain is kept as it is, and the providers that were added are then not part
	/// of it; a domain with a service key that adds providers is composed from the sources of <see cref="UseTextExtractTemplates"/> and does not use that provider.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddTemplateProvider(this INetTillerBuilder builder, ITextExtractTemplateProvider provider)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(provider);

		Register(builder, provider, _ => provider);
		return builder;
	}

	/// <summary>Adds a template provider that the container creates to the template sources, for the credential domain of the builder.</summary>
	/// <typeparam name="T">The provider; it is created by the container as a singleton, with the services of the container, so it needs a public constructor whose parameters are registered.</typeparam>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The order, the domains and the sources are those of <see cref="AddTemplateProvider(INetTillerBuilder, ITextExtractTemplateProvider)"/>. The type is registered once as a singleton of its own type with <c>TryAdd</c>, so every
	/// credential domain that adds it shares one instance, and the same type added again to a domain is asked once. A type that the container cannot create (no public constructor, a parameter that is not registered)
	/// makes the resolution of the provider fail with the message of the container, not the registration; with <c>ValidateOnBuild</c> on, the failure comes when the container is built.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddTemplateProvider<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, ITextExtractTemplateProvider
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.TryAddSingleton<T>();
		Register(builder, typeof(T), static services => services.GetRequiredService<T>());
		return builder;
	}

	private static void Register(INetTillerBuilder builder, object identity, Func<IServiceProvider, ITextExtractTemplateProvider> resolve)
	{
		TemplateProviderRegistry registry = TemplateProviderRegistry.For(builder.Services);
		_ = registry.Add(builder.Name, identity, resolve);

		// The factories read the registry when the container resolves them, so the order of this call and of the verb that selects the sources does not matter. The default domain gets no parser here: it comes from the engine.
		if (builder.Name is null)
		{
			RegisterSharedProvider(builder.Services, registry);
		}
		else
		{
			RegisterKeyed(builder, registry, builder.Name);
		}

		_ = builder.RequireFeature(FeatureSeams.TEMPLATE_ENGINE, TextExtractTemplateBuilder.FORMAT);
	}

	private static void RegisterKeyed(INetTillerBuilder builder, TemplateProviderRegistry registry, string key)
	{
		IServiceCollection services = builder.Services;

		// The first provider of the domain finds out whether a keyed engine of the domain holds the keyed parser already; the providers after it would only repeat the finding.
		bool firstOfDomain = !services.Any(descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(ITextExtractTemplateProvider) && string.Equals(descriptor.ServiceKey as string, key, StringComparison.Ordinal));
		services.TryAddKeyedSingleton<ITextExtractTemplateProvider>(key, (provider, _) => registry.Create(provider, key));
		if (firstOfDomain && HoldsKeyedRouter(services, key))
		{
			_ = builder.RecordFinding(FeatureSeams.TEMPLATE_ENGINE, TextExtractTemplateBuilder.KeyOf(key), FeatureSeverity.Problem, PARSER_TAKEN, OWNER);
		}

		services.TryAddKeyedSingleton<ICliOutputParser>(key, (provider, _) => CreateKeyedParser(provider, key));
	}

	// The keyed parser of the domain is the router of an engine of the domain when it is registered by factory and a keyed registration of an engine of the domain exists: that parser wins the TryAdd below, so the keyed provider would never be asked.
	// A parser that the host chose is registered by type, and the keyed parser of this package has no registration of an engine beside it, so neither is the router. Only the shape of the descriptors is read.
	private static bool HoldsKeyedRouter(IServiceCollection services, string key)
	{
		ServiceDescriptor? held = services.LastOrDefault(descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(ICliOutputParser) && string.Equals(descriptor.ServiceKey as string, key, StringComparison.Ordinal));
		return held?.KeyedImplementationFactory is not null
			&& services.Any(descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(TemplateEngineRegistration) && string.Equals(descriptor.ServiceKey as string, key, StringComparison.Ordinal));
	}

	private static ICliOutputParser CreateKeyedParser(IServiceProvider provider, string key)
	{
		// A parser that the host chose for the default domain is not replaced by the providers of a keyed domain: UseOutputParser always wins. The parser of the engine of the container, the router that NetTiller.Core registers, is
		// not such a parser: the keyed domain asks the providers that it sees, which the router cannot do for it. The router is told by its assembly, because it is not a public type.
		ICliOutputParser? shared = provider.GetService<ICliOutputParser>();
		return shared is not null && shared.GetType().Assembly != typeof(TemplateEngineRegistration).Assembly
			? shared
			: CreateParser(provider, provider.GetRequiredKeyedService<ITextExtractTemplateProvider>(key));
	}

	// Every parser of this package, of the default domain and of a keyed one, applies the extraction options that the registry holds when the container creates it.
	private static TextExtractCliOutputParser CreateParser(IServiceProvider services, ITextExtractTemplateProvider provider) =>
		new(provider, services.GetRequiredService<TemplateProviderRegistry>().Extraction);

	// The limits are immutable, so the options that are built here cannot be reached by a later change of the instance of the host.
	private static ExtractOptions SelectExtraction(TextExtractTemplateOptions options)
	{
		if (options.Limits is not { } limits)
		{
			throw new InvalidOperationException($"{nameof(TextExtractTemplateOptions)}.{nameof(TextExtractTemplateOptions.Limits)} must not be null.");
		}

		ExtractOptions extraction = new() { Limits = limits, StrictTypes = options.StrictTypes };
		try
		{
			TemplateOptionsGuard.ThrowIfInvalid(extraction);
		}
		catch (ArgumentOutOfRangeException exception)
		{
			throw new InvalidOperationException(
				$"{nameof(TextExtractTemplateOptions)}.{nameof(TextExtractTemplateOptions.Limits)}.{exception.ParamName} must be greater than zero.",
				exception);
		}

		return extraction;
	}

	// The options are copied here, so a later change of the instance cannot reach the providers or the check of the start of the host.
	private static (TemplateSources Sources, TemplateStartupValidation.Target? Startup) SelectSources(TextExtractTemplateOptions options, IReadOnlyList<TemplatePack> packs, IReadOnlyDictionary<string, PackChanges> changes, IReadOnlyDictionary<ITemplateSource, PackChanges> changesByName)
	{
		string? directory = string.IsNullOrWhiteSpace(options.TemplateDirectory) ? null : options.TemplateDirectory;
		ITextExtractTemplateProvider[] providers = [.. options.Providers];
		if (Array.Exists(providers, static provider => provider is null))
		{
			throw new InvalidOperationException($"{nameof(TextExtractTemplateOptions)}.{nameof(TextExtractTemplateOptions.Providers)} contains a null entry.");
		}

		TemplateOptions templateOptions = CreateTemplateOptions(options.MatchTimeout);
		TemplateStartupValidation.Target? startup = options.ValidateOnStart && directory is not null ? new(directory, templateOptions) : null;
		return (new TemplateSources(directory, providers, templateOptions, packs, changes, changesByName), startup);
	}

	// The platforms that the engine claims: those of the packs it can read, each once, ignoring case. A pack is read as the registration reads it: one of its variants is in the format of TextExtract.
	// The members of a pack are not trusted here: the registration refuses a pack with a missing member with an exception that names it, so a missing list or variant is skipped, and a missing platform is passed on, and left to that check.
	private static string[] ClaimedPlatforms(IEnumerable<TemplatePack> packs)
	{
		List<string> platforms = [];
		foreach (TemplatePack pack in packs)
		{
			if (pack.Variants is null || pack.Platforms is null || !pack.Variants.Any(static variant => variant is not null && string.Equals(variant.Format, TextExtractTemplateBuilder.FORMAT, StringComparison.OrdinalIgnoreCase)))
			{
				continue;
			}

			foreach (string platform in pack.Platforms)
			{
				if (!platforms.Contains(platform, StringComparer.OrdinalIgnoreCase))
				{
					platforms.Add(platform);
				}
			}
		}

		return [.. platforms];
	}

	// The registration of an earlier call of this package replaces: only the unkeyed registrations of the same format and owner are removed, never the registration of another engine, and never the one that was just made.
	private static void RemoveSupersededRegistrations(IServiceCollection services, TemplateEngineRegistration current)
	{
		for (int index = services.Count - 1; index >= 0; index--)
		{
			if (RegistrationOf(services[index]) is { } other && !ReferenceEquals(other, current) && IsSameEngine(other, current))
			{
				services.RemoveAt(index);
			}
		}
	}

	private static TemplateEngineRegistration? RegistrationOf(ServiceDescriptor descriptor) =>
		descriptor.ServiceType == typeof(TemplateEngineRegistration) && !descriptor.IsKeyedService ? descriptor.ImplementationInstance as TemplateEngineRegistration : null;

	private static bool IsSameEngine(TemplateEngineRegistration first, TemplateEngineRegistration second) =>
		string.Equals(first.Format, second.Format, StringComparison.OrdinalIgnoreCase) && string.Equals(first.Owner, second.Owner, StringComparison.Ordinal);

	// Registers the provider of the container, with TryAdd like a default: a provider that the host registered itself is kept. The factory reads the registry when the container resolves it, so the order of the calls does not matter.
	private static void RegisterSharedProvider(IServiceCollection services, TemplateProviderRegistry registry) =>
		services.TryAddSingleton<ITextExtractTemplateProvider>(provider => registry.Create(provider, null));

	private static TemplateOptions CreateTemplateOptions(TimeSpan? matchTimeout)
	{
		if (matchTimeout is not { } timeout)
		{
			return TemplateOptions.Default;
		}

		TemplateOptions options = TemplateOptions.Default with { MatchTimeout = timeout };
		try
		{
			TemplateOptionsGuard.ThrowIfInvalid(options);
		}
		catch (ArgumentOutOfRangeException exception)
		{
			throw new InvalidOperationException(
				$"{nameof(TextExtractTemplateOptions)}.{nameof(TextExtractTemplateOptions.MatchTimeout)} must be greater than zero and at most 2,147,483,646 milliseconds; Timeout.InfiniteTimeSpan is not allowed.",
				exception);
		}

		return options;
	}
}
