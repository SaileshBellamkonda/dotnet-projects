// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// What a template engine tells NetTiller.Core about itself when it is registered: the format it reads, the platforms it serves, who supplies it, and how to create its parser.
/// </summary>
/// <remarks>
/// <para>
/// An engine is a package that reads one content format (<see cref="ITemplatesBuilder"/>) and parses command output with it. It registers itself with <see cref="AddTo"/> once its builder has applied the operations of the host, so
/// that the platforms it lists are the platforms it serves; NetTiller.Core names no engine. NetTiller.Core then routes every platform to the engine that serves it, through one <see cref="ICliOutputParser"/> that exists only in a
/// container that has an engine. A parser that the host chose with <see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/> always wins over it, whether the host chose it before or after the engine was registered.
/// </para>
/// <para>
/// A platform that two registrations of one domain list is settled by the kind of claim each one makes. An engine claims a platform <em>explicitly</em> when a template pack that it holds, and that it reads, declares the platform; it claims the
/// platform as <em>content of its own</em> when it lists the platform and no such pack declares it (the templates it ships with, a directory it reads). A pack that a group verb added, one that adds the packs of several packages at once and marks each
/// of them (<see cref="TemplatePackGroups.Mark"/>), counts as content of the engine's own too, because the host asked for the group and not for that pack by name. An explicit claim answers before a claim of own content, whichever registration came first, as the
/// choice of a library never overrides what a host asked for; of two claims of the same kind the registration that came later answers. Two explicit claims are a problem, because the host asked two engines for the same platform with a pack each and only one
/// can answer it: the host does not start. See <see cref="AddTo"/> for what is written.
/// </para>
/// <para>
/// The registration of a keyed credential domain (a builder with a name) belongs to that domain: its router serves the engines of its own and falls back to the router of the default domain for every other platform, so a platform that both
/// serve is answered by the keyed engine, the default domain never sees a keyed engine, and the parser of a default-domain engine is created once, by the router of the default domain. A keyed domain whose default domain has a parser that is not the router, which the host chose, gets that parser.
/// </para>
/// </remarks>
/// <param name="Format">The id of the content format the engine reads: one to 64 letters, digits, dots, hyphens or underscores.</param>
/// <param name="Platforms">The template platforms the engine serves, compared ignoring case. A platform that a pack names and the engine cannot read through the pack is a problem unless it is listed here, which says that the engine has content of its own for it.</param>
/// <param name="Owner">The package that supplies the engine: a constant, the full name of its assembly; one to 64 letters, digits, dots, hyphens or underscores.</param>
/// <param name="CreateParser">Creates the parser of the engine. It receives the service provider of the container and
/// is called lazily, once, when the first platform of the engine is parsed; it must not return <see langword="null"/>.
/// A creation that throws or returns <see langword="null"/> is not remembered, and the next call tries again. A
/// creation of the parser of the same engine that is asked for while the factory is running on the same thread (the
/// factory parses a platform of its own engine, directly or through another engine) is refused with an
/// <see cref="InvalidOperationException"/>; a factory may parse a platform of another engine. The router never disposes
/// the parser that this returns: a parser that holds resources releases them itself or lives as long as the
/// container.</param>
public sealed record TemplateEngineRegistration(string Format, IReadOnlyCollection<string> Platforms, string Owner, Func<IServiceProvider, ICliOutputParser> CreateParser)
{
	/// <summary>The seam on which the problem of a pack that the engine cannot read is written. It is not a well-known seam, so its records, if any were written, would be additive.</summary>
	internal const string PACK_SEAM = "template-pack";

	/// <summary>The fixed text of the problem of a pack that the engine cannot read for a platform.</summary>
	internal const string UNREADABLE_PACK = "The pack has no variant in a format that the engine reads, and the engine has no content of its own for the platform, so nothing is served for the platform. Add a variant in a format the engine reads, or use an engine that reads the format of the pack.";

	/// <summary>The fixed text of the information about a platform that two registered engines of one credential domain list, when at least one of the two claims it as content of its own.</summary>
	internal const string PLATFORM_CLAIMED_TWICE = "Two registered template engines claim this platform. An engine that holds a template pack for it answers it before an engine that lists it as content of its own, and of two engines of the same kind the one that was registered later answers it.";

	/// <summary>The fixed text of the problem of a platform that two registered engines of one credential domain both claim with a template pack.</summary>
	internal const string PLATFORM_PACKS_CLASH = "Two registered template engines each hold a template pack for this platform, and only one of them can answer it. Remove the pack from one of the engines, or use one engine for the platform.";

	/// <summary>The fixed text of the problem of a keyed credential domain whose output parser a package registered, with a factory of its own, before an engine of the domain did, so that the parser of the engine would never be asked.</summary>
	internal const string PARSER_TAKEN = "The credential domain has a template provider and a template engine of its own, and only one of them can supply its output parser, so the other one is never asked. Use one of them for the credential domain, or choose its output parser with UseOutputParser.";

	private const int MAX_KEY_LENGTH = 64;

	private const int FINGERPRINT_LENGTH = 8;

	/// <summary>Registers the engine in the container of the builder, and reports the packs that it cannot read.</summary>
	/// <param name="builder">The builder of the engine: the scope that the verbs of the host were applied to, which is also
	/// the scope on which a group verb marked its packs: an engine passes the same instance that it handed to the callback
	/// of the host. Its service collection receives the registration and, if it has none yet, the router; a builder with a
	/// name registers for that credential domain.</param>
	/// <param name="packs">The packs that the engine holds once the operations of the host are applied, so that a pack that
	/// was removed is not reported. The sequence is read once, and so is every list of a pack; they are copied while they
	/// are checked, and only the copies are used afterwards. The checks of every pack are made before anything is recorded
	/// or registered: when any pack is invalid in any member, whichever its place in the sequence, the call throws and has
	/// recorded and registered nothing. A list that holds something else when it is read again is never read again.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="packs"/>,
	/// <see cref="Platforms"/> or <see cref="CreateParser"/> is <see langword="null"/>; or a pack (parameter name
	/// <c>pack</c>), a pack's <see cref="TemplatePack.Id"/> (<c>Id</c>), <see cref="TemplatePack.Platforms"/>
	/// (<c>Platforms</c>) or <see cref="TemplatePack.Variants"/> (<c>Variants</c>), one of its platforms (<c>platform</c>),
	/// one of its variants (<c>variant</c>), or the <see cref="TemplateVariant.Format"/> (<c>Format</c>) or
	/// <see cref="TemplateVariant.Source"/> (<c>Source</c>) of a variant is <see langword="null"/>. The parameter name is
	/// the member that is missing.</exception>
	/// <exception cref="ArgumentException"><see cref="Format"/> or <see cref="Owner"/> is not a valid name, or the id of a pack (<c>Id</c>) or a platform of a pack (<c>platform</c>) is not; the message never repeats the value.</exception>
	/// <remarks>
	/// <para>
	/// A pack is read when one of its variants is in a format of <see cref="ITemplatesBuilder.ReadableFormats"/>, compared ignoring case. For every platform of a pack that is not read and that this registration does not list in
	/// <see cref="Platforms"/> (compared ignoring case), the call writes a problem with fixed text on the pack seam, and the validation of the options (so a host that validates on start) fails with it. The problem names the engine, the pack and the platform
	/// in its key: the id of the pack, a dot, the <see cref="Format"/> of this engine, a dot and the platform. A key is at most 64 characters, so a key whose parts together are longer is cut to 55 characters and ends in a hyphen and the first eight hex
	/// characters of the SHA-256 of the whole text (the technique that the keys of the single-template findings of an engine use): two keys that share their first 55 characters keep two keys, one for each pack, engine and platform, and a key of at most 64 characters is the
	/// text itself. The registration is made all the same, so the container still
	/// resolves. A pack without platforms is not reported. A pack that the engine of a third party cannot read is reported like any other, so a verb that adds a pack for a platform to an engine that reads none of its formats is never a call that did nothing.
	/// </para>
	/// <para>
	/// A platform that this registration lists and that the registration of another engine of the same credential domain lists too (compared ignoring case; an engine that is the same as this one, with the same format and the same owner, is
	/// not another engine, so registering an engine again reports nothing) is written once, with the platform as the key and fixed text, on the template-engine seam, whichever of the two engines is registered second. It is a problem when both engines claim
	/// the platform explicitly, that is, a pack that the engine reads declares the platform for both (the problem fails the start of a host), and information in every other case (an explicit claim answers before a claim of own content, whichever came
	/// first, and of two claims of the same kind the engine registered later answers). The engine of a keyed domain is compared with the engines of its own domain only, because it answers its own platforms on purpose. The platforms that a pack declares and
	/// that the registration does not list are no claim, and a pack that the engine cannot read is no explicit claim. A pack that a group verb marked on <paramref name="builder"/> before this call (<see cref="TemplatePackGroups.Mark"/>) is no explicit claim
	/// either, so a host that applies the verb of a group to two engines, or to one engine while it asks the other for the same pack by name, gets information and not a problem; the pack is still read, still served, and still reported when the engine cannot
	/// read it. Two packs of one engine that declare one platform are not compared here: the engine serves its packs in the order it holds them.
	/// </para>
	/// <para>
	/// The router is registered for the default domain with <c>TryAdd</c>, so a parser that the host chose before stays and a parser that the host chooses afterwards replaces it; a keyed domain gets a keyed router the same way.
	/// Calling the method twice with the same registration holds it twice, and reports nothing again that the first call reported: a finding that the feature log holds already, with the same key, domain, text and owner, is not written twice.
	/// </para>
	/// <para>
	/// A keyed domain has one keyed parser. When a package registered that parser by factory before this engine, while no engine of the domain was registered (the way the verb that adds a template provider registers the keyed parser of its domain),
	/// the router of this engine is not registered, because <c>TryAdd</c> keeps the earlier parser, and the call writes a problem with fixed text on the template-engine seam, for the credential domain, with the name of the domain as the key and
	/// the core as the owner, so that a host does not start with a keyed engine whose parser nobody asks. The shape of the registrations tells the cases apart, and nothing is read from the factory: a parser that the host chose for the domain with
	/// <see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/> is registered by type, so it wins without a problem; the router of an engine of the domain is a factory registration too, but it comes with the registration of its engine, so a keyed
	/// parser by factory beside a keyed registration is the router. A host that registers its own keyed parser by factory
	/// before any engine is therefore told apart from a package by nothing, and gets the problem, whereas the same parser
	/// registered before the verb that adds a template provider wins without one, because that verb leaves an earlier
	/// parser of the host in place. <see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/> on the
	/// builder of the domain settles the problem afterwards, because the parser of the host replaces both.
	/// </para>
	/// </remarks>
	public void AddTo(ITemplatesBuilder builder, IEnumerable<TemplatePack> packs)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(packs);
		Validate();

		// Every pack is read once and checked before anything is recorded or registered, and only the copies that were checked are used afterwards, so that a bad pack leaves no trace.
		ValidatedPack[] validated = ValidatePacks(packs);

		// A pack that a group verb added to this scope is content of the engine's own and not an explicit claim: the marks are read once, here, and only the copy is used.
		HashSet<string> groupPacks = TemplatePackGroups.MarkedOn(builder);
		HashSet<string> explicitPlatforms = new(StringComparer.OrdinalIgnoreCase);
		foreach (ValidatedPack pack in validated)
		{
			ReportUnreadable(builder, pack);
			if (IsRead(builder, pack) && !groupPacks.Contains(pack.Id))
			{
				explicitPlatforms.UnionWith(pack.Platforms);
			}
		}

		ReportSharedPlatforms(builder, explicitPlatforms);

		if (builder.Name is null)
		{
			builder.Services.AddSingleton(this);
			AddClaims(builder.Services, explicitPlatforms);
			builder.Services.TryAddSingleton<ICliOutputParser>(static provider => new TemplateEngineRouter(provider.GetServices<TemplateEngineRegistration>(), provider, claims: provider.GetService<Claims>()));
			return;
		}

		string key = builder.Name;
		ReportTakenParser(builder, key);
		builder.Services.AddKeyedSingleton(key, this);
		AddClaims(builder.Services, explicitPlatforms);
		builder.Services.TryAddKeyedSingleton<ICliOutputParser>(key, (provider, _) => CreateKeyedRouter(provider, key));
	}

	// The claims are kept in one set beside the registrations, and only when there is a claim: an engine without a pack that it reads claims nothing explicitly. A registration that is taken out of the collection (a verb that is called again replaces
	// its engine) leaves its entry behind, and it matches nothing, because the entries are matched to a registration by reference.
	private void AddClaims(IServiceCollection services, HashSet<string> explicitPlatforms)
	{
		if (explicitPlatforms.Count == 0)
		{
			return;
		}

		Claims? claims = ClaimsOf(services);
		if (claims is null)
		{
			claims = new Claims();
			services.AddSingleton(claims);
		}

		claims.Add(this, explicitPlatforms);
	}

	// The one set of claims of the collection, if an engine that holds a pack it reads was registered.
	private static Claims? ClaimsOf(IServiceCollection services) =>
		services.Select(static descriptor => descriptor.ServiceType == typeof(Claims) && !descriptor.IsKeyedService ? descriptor.ImplementationInstance as Claims : null).OfType<Claims>().FirstOrDefault();

	// The instances of one type that belong to the credential domain, which are the unkeyed ones for the default domain and the ones with the key of the domain for a keyed domain.
	private static T? InstanceOf<T>(ServiceDescriptor descriptor, string? domain)
		where T : class
	{
		if (descriptor.ServiceType != typeof(T))
		{
			return null;
		}

		return descriptor.IsKeyedService
			? (string.Equals(descriptor.ServiceKey as string, domain, StringComparison.Ordinal) ? descriptor.KeyedImplementationInstance as T : null)
			: (domain is null ? descriptor.ImplementationInstance as T : null);
	}

	private static TemplateEngineRegistration? RegistrationOf(ServiceDescriptor descriptor, string? domain) => InstanceOf<TemplateEngineRegistration>(descriptor, domain);

	// The key of the information is the platform as the engine wrote it, held to the name grammar: a character outside it becomes an underscore and the key is cut to the longest length.
	private static string ClaimKey(string platform) =>
		string.Concat(platform.Take(MAX_KEY_LENGTH).Select(static character => FeatureNames.IsValidName(character.ToString()) ? character : '_'));

	private void ReportSharedPlatforms(ITemplatesBuilder builder, HashSet<string> explicitPlatforms)
	{
		// This registration is not in the collection yet, so the engines that are there are the others; an engine that registers itself again is not another engine.
		TemplateEngineRegistration[] others =
		[
			.. builder.Services
				.Select(descriptor => RegistrationOf(descriptor, builder.Name))
				.OfType<TemplateEngineRegistration>()
				.Where(other => !string.Equals(other.Format, Format, StringComparison.OrdinalIgnoreCase) || !string.Equals(other.Owner, Owner, StringComparison.Ordinal)),
		];

		Claims? claims = ClaimsOf(builder.Services);

		foreach (string platform in Platforms.Where(static platform => !string.IsNullOrWhiteSpace(platform)).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			TemplateEngineRegistration[] sharing = [.. others.Where(other => other.Platforms.Contains(platform, StringComparer.OrdinalIgnoreCase))];
			if (sharing.Length == 0)
			{
				continue;
			}

			// Two explicit claims are a clash: this engine holds a pack that it reads for the platform and so does one of the others.
			bool clash = explicitPlatforms.Contains(platform) && claims is not null && sharing.Any(other => claims.Holds(other, platform));
			Record(builder, ClaimKey(platform), clash ? FeatureSeverity.Problem : FeatureSeverity.Information, clash ? PLATFORM_PACKS_CLASH : PLATFORM_CLAIMED_TWICE);
		}
	}

	// A keyed parser that is registered by factory, while no engine of the domain is registered, was registered by a package that is not an engine: it wins the TryAdd of the keyed router, so the engine would never be asked. A parser that the host chose
	// with UseOutputParser is registered by type, and the router of an engine is a factory registration that comes with the keyed registration of its engine, so neither is reported. Only the shape of the descriptors is read.
	private static void ReportTakenParser(ITemplatesBuilder builder, string key)
	{
		ServiceDescriptor? held = builder.Services.LastOrDefault(descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(ICliOutputParser) && string.Equals(descriptor.ServiceKey as string, key, StringComparison.Ordinal));
		if (held?.KeyedImplementationFactory is not null && !builder.Services.Any(descriptor => RegistrationOf(descriptor, key) is not null))
		{
			Record(builder, ClaimKey(key), FeatureSeverity.Problem, PARSER_TAKEN);
		}
	}

	/// <summary>Settles the problem of a keyed credential domain whose output parser a template provider and a template engine both wanted, because the host chose the parser of the domain.</summary>
	/// <param name="services">The service collection of the builder.</param>
	/// <param name="key">The service key of the credential domain.</param>
	/// <remarks>Only the problem with the fixed text of that conflict, written for that domain (its name compared exactly, so a domain whose name differs only in case keeps its problem), on the template-engine seam is settled, whichever package wrote it; every other finding stays as it is.</remarks>
	internal static void SettleTakenParser(IServiceCollection services, string key) =>
		FeatureLog.Find(services)?.Settle(FeatureSeams.TEMPLATE_ENGINE, ClaimKey(key), PARSER_TAKEN, key);

	// Writes a finding of this assembly on the template-engine seam, unless the log holds it already: registering an engine again does not repeat what the first registration reported.
	private static void Record(ITemplatesBuilder builder, string key, FeatureSeverity severity, string text)
	{
		FeatureFinding finding = new(FeatureSeams.TEMPLATE_ENGINE, key, builder.Name, severity, text, FeatureOwners.CORE);
		if (FeatureLog.Find(builder.Services)?.Findings.Contains(finding) != true)
		{
			_ = builder.RecordFinding(finding.Seam, finding.Key, finding.Severity, finding.Text, finding.Owner);
		}
	}

	private static ICliOutputParser CreateKeyedRouter(IServiceProvider provider, string key)
	{
		// A parser that the host chose for the default domain is not replaced by the engines of a keyed domain: UseOutputParser always wins.
		ICliOutputParser? shared = provider.GetService<ICliOutputParser>();
		return shared is not null and not TemplateEngineRouter
			? shared
			: new TemplateEngineRouter(provider.GetKeyedServices<TemplateEngineRegistration>(key), provider, shared, keyed: true, claims: provider.GetService<Claims>());
	}

	// The key names the pack, the engine and the platform: the id of the pack, a dot, the format of the engine, a dot and the platform, all of them names that the grammar of keys accepts. A key is at most 64 characters, so a longer text is cut to 55 characters and
	// ends in a hyphen and a fingerprint of the whole text (the first eight hex characters of its SHA-256): two long texts that share their first 55 characters keep two keys. A text of at most 64 characters is the key as it is.
	private static string ProblemKey(string packId, string format, string platform)
	{
		string text = packId + "." + format + "." + platform;
		return text.Length <= MAX_KEY_LENGTH
			? text
			: text[..(MAX_KEY_LENGTH - FINGERPRINT_LENGTH - 1)] + "-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..FINGERPRINT_LENGTH];
	}

	private static ValidatedPack[] ValidatePacks(IEnumerable<TemplatePack> packs)
	{
		List<ValidatedPack> validated = [];
		foreach (TemplatePack pack in packs)
		{
			ArgumentNullException.ThrowIfNull(pack);
			string id = pack.Id;
			FeatureNames.Require(id, nameof(TemplatePack.Id));
			ArgumentNullException.ThrowIfNull(pack.Platforms, nameof(TemplatePack.Platforms));
			ArgumentNullException.ThrowIfNull(pack.Variants, nameof(TemplatePack.Variants));

			// The lists are copied here, once, and the copies are what is checked and what is used afterwards.
			string[] platforms = [.. pack.Platforms];
			foreach (string? platform in platforms)
			{
				FeatureNames.Require(platform, nameof(platform));
			}

			TemplateVariant[] variants = [.. pack.Variants];
			foreach (TemplateVariant? variant in variants)
			{
				ArgumentNullException.ThrowIfNull(variant);
				ArgumentNullException.ThrowIfNull(variant.Format, nameof(TemplateVariant.Format));
				ArgumentNullException.ThrowIfNull(variant.Source, nameof(TemplateVariant.Source));
			}

			validated.Add(new ValidatedPack(id, platforms, variants));
		}

		return [.. validated];
	}

	private void Validate()
	{
		FeatureNames.Require(Format, nameof(Format));
		FeatureNames.Require(Owner, nameof(Owner));
		ArgumentNullException.ThrowIfNull(Platforms);
		ArgumentNullException.ThrowIfNull(CreateParser);
	}

	private static bool IsRead(ITemplatesBuilder builder, ValidatedPack pack) =>
		pack.Variants.Any(variant => builder.ReadableFormats.Contains(variant.Format, StringComparer.OrdinalIgnoreCase));

	private void ReportUnreadable(ITemplatesBuilder builder, ValidatedPack pack)
	{
		if (IsRead(builder, pack))
		{
			return;
		}

		foreach (string platform in pack.Platforms)
		{
			if (!Platforms.Contains(platform, StringComparer.OrdinalIgnoreCase))
			{
				_ = builder.RecordFinding(PACK_SEAM, ProblemKey(pack.Id, Format, platform), FeatureSeverity.Problem, UNREADABLE_PACK, FeatureOwners.CORE);
			}
		}
	}

	// A pack as it was when it was checked: the id and copies of its lists, which are all that is read once the checks are done.
	private sealed record ValidatedPack(string Id, string[] Platforms, TemplateVariant[] Variants);

	/// <summary>The platforms that each registration of a container claims with a template pack that its engine reads, kept beside the registrations and matched to them by reference.</summary>
	/// <remarks>One instance is registered in a service collection, the first time an engine that holds a pack it reads is
	/// registered, so that a verb that is called again and replaces its engine adds nothing to the collection. A
	/// registration that was taken out of the collection is not looked up any more, and its entry is forgotten when the
	/// registration is.</remarks>
	internal sealed class Claims
	{
		private readonly ConditionalWeakTable<TemplateEngineRegistration, HashSet<string>> _held = new();

		/// <summary>Records platforms that a registration claims with a pack that its engine reads, in addition to those it claimed before.</summary>
		/// <param name="registration">The registration.</param>
		/// <param name="platforms">The platforms.</param>
		internal void Add(TemplateEngineRegistration registration, IEnumerable<string> platforms)
		{
			ArgumentNullException.ThrowIfNull(registration);
			ArgumentNullException.ThrowIfNull(platforms);

			HashSet<string> held = _held.GetValue(registration, static _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase));
			lock (held)
			{
				held.UnionWith(platforms);
			}
		}

		/// <summary>Tells whether a registration claims a platform with a pack that its engine reads.</summary>
		/// <param name="registration">The registration, matched by reference: a registration that is equal in value but is not the same instance has no claims of its own.</param>
		/// <param name="platform">The platform, compared ignoring case.</param>
		/// <returns><see langword="true"/> when the claim was recorded for this instance of the registration.</returns>
		internal bool Holds(TemplateEngineRegistration registration, string platform)
		{
			ArgumentNullException.ThrowIfNull(registration);
			ArgumentNullException.ThrowIfNull(platform);

			if (!_held.TryGetValue(registration, out HashSet<string>? held))
			{
				return false;
			}

			lock (held)
			{
				return held.Contains(platform);
			}
		}
	}
}
