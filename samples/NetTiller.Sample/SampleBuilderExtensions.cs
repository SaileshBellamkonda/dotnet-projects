// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The verbs of the sample on the root builder: the seams of NetTiller that a package outside the product can use, each one a small method that a host calls on its own, written through the public surface alone.
/// </summary>
/// <remarks>
/// <para>
/// A package is a set of verbs, not an object that a host registers: the host calls the verbs it wants, in the order it wants, and leaves out the rest. A verb that registers something records itself in the feature log with
/// <see cref="SampleNames.OWNER"/>, the full name of this assembly, so a host can read what the sample put in force from the <see cref="FeatureCatalog"/>; a verb that selects the session protocol records through
/// <c>UseCustomProtocol</c>, which writes the record of that seam, and that selection is the consent to use the transport. Two things stay the host's choice, because registering is not switching on: the template provider of the sample joins
/// the sources that the host selects with <c>UseTextExtractTemplates</c>, which no verb of the sample calls, because a later call replaces the sources of an earlier one; and what a secret decoder may read is the host's to give, so the decoders
/// are passed in:
/// </para>
/// <code>
/// services.AddNetTiller()
///     .UseTextExtractTemplates(static _ => { })
///     .AddSample();
/// </code>
/// <para>
/// <see cref="AddSample"/> only calls the verbs below and the verbs on the scope builders (<see cref="SampleScopeBuilderExtensions"/>); a host that wants part of the sample calls those verbs itself. The table says what each verb on
/// this class registers, on which seam it records, and for whom:
/// </para>
/// <list type="table">
/// <listheader><term>Verb</term><description>What it registers</description></listheader>
/// <item><term><see cref="UseSampleProtocol"/></term><description>The transport factory named <see cref="SampleTransportFactory.TRANSPORT_NAME"/>, selected as the session protocol of the credential domain of the builder (an exclusive seam of the domain).</description></item>
/// <item><term><see cref="AddSampleDriver"/></term><description>The driver of the platform, its port-state profile and its file-transfer command set, in the registry that every domain shares (a seam of the whole container).</description></item>
/// <item><term><see cref="AddSampleTemplates"/></term><description>A template provider for the output of <c>show version</c>, for the credential domain of the builder.</description></item>
/// <item><term><see cref="AddSampleConfigRules"/></term><description>A volatile-line rule for the hash of a configuration snapshot and a secret-line rule for its redaction (a seam of the whole container).</description></item>
/// <item><term><see cref="AddSampleInventorySource"/></term><description>An inventory source that lists the loopback device (a seam of the whole container).</description></item>
/// <item><term><see cref="AddSampleEnvironmentSecrets"/></term><description>A secret decoder for environment variables (<c>env</c>); the core verb that registers a decoder records it.</description></item>
/// <item><term><see cref="AddSampleFileSecrets"/></term><description>A secret decoder for files (<c>file</c>) in a directory the host gives; the core verb that registers a decoder records it.</description></item>
/// </list>
/// <para>
/// A verb that belongs to the whole container and is called on the builder of a credential domain applies to every domain and says so as information in the catalog. A verb called a second time for the same item changes nothing and records
/// nothing. The session protocol replaces: calling <see cref="UseSampleProtocol"/> again, for example with another device, selects the new device and the catalog shows the replacement. The lease coordinator (which replaces the one of the
/// whole container, so it is for the host to choose), a state source (the contract carries a name and nothing reads more), a capability provider, an operation filter, a credential provider and the parsers are left out of the sample.
/// </para>
/// </remarks>
public static partial class SampleBuilderExtensions
{
	// A line the loopback device rewrites on every read of an unchanged configuration, which no built-in pattern drops for any platform.
	private const string CLOCK_LINE_PATTERN = @"^! loopback-clock \d+$";

	// One instance is enough for every domain: the library behind it caches what it builds and is safe to share.
	private static readonly LoopbackTemplates _templates = new();

	// The definition and the command set are fields, so that calling the verb again hands the drivers scope the very same items, which it recognizes and leaves alone.
	private static readonly DriverDefinition _driver = new("Sample", SamplePlatform.Descriptor, static _ => new SampleDriver());

	private static readonly LoopbackFileTransferCommandSet _commandSet = new();

	/// <summary>
	/// Selects the sample transport as the session protocol of the credential domain of the builder: the factory that opens a connection to <paramref name="device"/> when a request names the transport
	/// <see cref="SampleTransportFactory.TRANSPORT_NAME"/>. A domain has one session protocol, so the selection replaces the protocol the domain had, and a second call replaces the first.
	/// </summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <param name="device">The device the transport connects to, or <see langword="null"/> for a new one with the default prompt.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The verb is <c>UseCustomProtocol</c> with the owner of the sample, which is what <c>UseSshProtocol</c> and <c>UseTelnetProtocol</c> do for theirs. The record of the selection is written by that call.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseSampleProtocol(this INetTillerBuilder builder, LoopbackDevice? device = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureOperations.RequireContract(builder, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);

		return builder.UseCustomProtocol(SampleNames.OWNER, SampleTransportFactory.Descriptor, new SampleTransportFactory(device ?? new LoopbackDevice()));
	}

	/// <summary>
	/// Adds the driver of the platform to the registry that every credential domain shares, with the primitive of the drivers scope: the key is the name of the platform, and the keys of the registry are the name and the
	/// transport, because the descriptor lists a transport the core does not know. The command set that the descriptor names is added in the same callback, so that the driver and what it needs are registered together.
	/// </summary>
	/// <param name="builder">The builder of a credential domain; the driver is added for the whole container.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	public static INetTillerBuilder AddSampleDriver(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureOperations.RequireContract(builder, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);

		return builder.ConfigureDrivers(static drivers => drivers
			.Add(SampleNames.OWNER, _driver)
			.AddFileTransferCommandSet(_commandSet));
	}

	/// <summary>
	/// Adds a template provider, so that <c>show version</c> on the platform parses into a record. The providers of a package are composed behind the sources the host selected; a host that selects no template engine gets an error when it
	/// resolves the client, which says that the template engine of TextExtract is required: the host calls <c>UseTextExtractTemplates</c>.
	/// </summary>
	/// <param name="builder">The builder of the credential domain; the provider is asked in that domain, and in every domain when the builder is the default one.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The provider supplies the templates of the structured parser of the domain, so the verb records itself on that seam.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddSampleTemplates(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (SampleFeatures.TryClaim(builder, FeatureSeams.STRUCTURED_PARSER, SampleNames.TEMPLATES_KEY, FeatureScope.Domain))
		{
			_ = builder.AddTemplateProvider(_templates);
		}

		return builder;
	}

	/// <summary>
	/// Adds the two line rules of a configuration snapshot. A volatile-line rule keeps a line out of the hash, and is limited to the device type of the platform, because a rule without a device type would change the hash of
	/// every platform of the host. A secret-line rule masks a secret in the text of a snapshot; it applies after the patterns of <see cref="NetTillerOptions.SecretLinePatterns"/>, to every device type, so its pattern names the
	/// loopback device. Both are shared by every credential domain.
	/// </summary>
	/// <param name="builder">The builder of a credential domain; the rules apply to the whole container.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	public static INetTillerBuilder AddSampleConfigRules(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (SampleFeatures.TryClaim(builder, FeatureSeams.CONFIG_RULE, SampleNames.CONFIG_RULES_KEY, FeatureScope.Container))
		{
			_ = builder.ConfigureConfigRules(static rules => rules
				.AddVolatileLineRule(new VolatileLineRule(CLOCK_LINE_PATTERN, SampleNames.DEVICE_TYPE, "The loopback device prints its clock in a comment line, which changes on every read of an unchanged configuration."))
				.AddSecretLineRule(new SecretLineRule(TokenLine(), "The loopback device prints the token of its management agent in the configuration.")));
		}

		return builder;
	}

	/// <summary>
	/// Adds the inventory source by type, so that the loopback device is listed once however many credential domains call the verb.
	/// </summary>
	/// <param name="builder">The builder of a credential domain; the source is shared by the whole container.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	public static INetTillerBuilder AddSampleInventorySource(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (SampleFeatures.TryClaim(builder, FeatureSeams.INVENTORY_SOURCE, SampleNames.INVENTORY_SOURCE_KEY, FeatureScope.Container))
		{
			_ = builder.ConfigureState(static state => state.AddInventorySource<LoopbackInventorySource>());
		}

		return builder;
	}

	/// <summary>
	/// Adds the secret decoder for environment variables, so that a credential can be <c>secret:env:&lt;NAME&gt;</c>. A decoder of the default builder serves every credential domain, and one of a keyed builder serves that domain
	/// only, where it shadows a shared decoder of the same scheme.
	/// </summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <param name="decoder">The decoder, or <see langword="null"/> for a new one that reads the variables with the default prefix of the process environment, added only when the place does not hold an environment decoder yet, so calling the verb again without a decoder changes nothing. A decoder that is passed always reaches the core verb: two different decoders for one scheme in one place are a conflict that the validation of the options reports, so the host passes the same instance when it adds the sample to more than one domain.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The core verb that registers a decoder records it in the feature log by the name of its type, so this verb adds no record of its own.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddSampleEnvironmentSecrets(this INetTillerBuilder builder, EnvironmentSecretDecoder? decoder = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureOperations.RequireContract(builder, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);

		if (decoder is null && HoldsEnvironmentDecoder(builder))
		{
			return builder;
		}

		return builder.AddSecretDecoder(decoder ?? new EnvironmentSecretDecoder());
	}

	/// <summary>
	/// Adds the secret decoder for files, so that a credential can be <c>secret:file:&lt;name&gt;</c>. What a decoder may read is the host's decision, so the decoder is built by the host for a directory it names.
	/// </summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <param name="decoder">The decoder that reads the files of one directory. The host passes the same instance when it adds the sample to more than one domain.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="decoder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The core verb that registers a decoder records it in the feature log by the name of its type, so this verb adds no record of its own.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddSampleFileSecrets(this INetTillerBuilder builder, FileSecretDecoder decoder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(decoder);
		FeatureOperations.RequireContract(builder, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);

		return builder.AddSecretDecoder(decoder);
	}

	/// <summary>
	/// Adds the whole sample to the credential domain of the builder: it only calls the verbs of the sample, in this order, so a host that wants less calls the verbs it wants.
	/// </summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <param name="device">The device the transport connects to, or <see langword="null"/> for a new one with the default prompt.</param>
	/// <param name="transcripts">The transcript sink that keeps every session of the domain, or <see langword="null"/> for a new one.</param>
	/// <param name="audit">The audit sink that keeps one event for every operation, or <see langword="null"/> for a new one.</param>
	/// <param name="approvals">The approval hook that allows every operation and records its kind, or <see langword="null"/> for a new one.</param>
	/// <param name="environmentSecrets">The decoder for environment variables, or <see langword="null"/> for a new one with the default prefix.</param>
	/// <param name="fileSecrets">The decoder for files, or <see langword="null"/> for a sample without that decoder: what a decoder may read is the host's decision, so there is no default directory.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A host that adds the sample to more than one credential domain passes the same sinks, hook and decoders to each call, so that each is registered once and a test can read back what they kept; the
	/// device is the one of the last call, because a domain has one session protocol. The session write gate and the connection guard are registered by their type, so they are one item of the container however many
	/// domains call the verb, and they take no argument.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddSample(
		this INetTillerBuilder builder,
		LoopbackDevice? device = null,
		RecordingTranscriptSink? transcripts = null,
		RecordingAuditSink? audit = null,
		RecordingApprovalHook? approvals = null,
		EnvironmentSecretDecoder? environmentSecrets = null,
		FileSecretDecoder? fileSecrets = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = builder
			.UseSampleProtocol(device)
			.AddSampleDriver()
			.AddSampleTemplates()
			.AddSampleConfigRules()
			.ConfigureObservability(scope => scope.AddSampleTranscriptSink(transcripts ?? new RecordingTranscriptSink()))
			.ConfigureGovernance(scope => scope
				.AddSampleAuditSink(audit ?? new RecordingAuditSink())
				.AddSampleApprovalHook(approvals ?? new RecordingApprovalHook())
				.AddSampleCommandPolicy()
				.AddSampleWriteGate()
				.AddSampleConnectionGuard())
			.AddSampleInventorySource()
			.AddSampleEnvironmentSecrets(environmentSecrets);

		return fileSecrets is null ? builder : builder.AddSampleFileSecrets(fileSecrets);
	}

	// A line that carries a secret the built-in rules do not know; only the group called secret is masked. A secret rule sees the line with its trailing white space, so it ends in \s*$. The expression is made at compile time, which
	// also works in a Native AOT host, and it carries its match timeout, as a backtracking expression of a rule must.
	[GeneratedRegex(@"^loopback-token (?<secret>\S+)\s*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 500)]
	private static partial Regex TokenLine();

	// A decoder of the default builder is an unkeyed registration, and one of a keyed builder is registered under the service key of the builder; both are read from the public descriptors of the service collection.
	private static bool HoldsEnvironmentDecoder(INetTillerBuilder builder)
	{
		foreach (ServiceDescriptor descriptor in builder.Services)
		{
			if (descriptor.ServiceType != typeof(ISecretDecoder) || descriptor.IsKeyedService != (builder.Name is not null))
			{
				continue;
			}

			if (builder.Name is not null && !string.Equals(descriptor.ServiceKey as string, builder.Name, StringComparison.Ordinal))
			{
				continue;
			}

			if ((descriptor.IsKeyedService ? descriptor.KeyedImplementationInstance : descriptor.ImplementationInstance) is EnvironmentSecretDecoder)
			{
				return true;
			}
		}

		return false;
	}
}
