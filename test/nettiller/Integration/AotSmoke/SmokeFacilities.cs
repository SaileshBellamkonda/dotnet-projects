// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The smoke host covers the experimental state-source seam, which a host adds by type.
#pragma warning disable GBNP0003 // The smoke host covers the experimental endpoint protocol verbs.

namespace GoldBull.NetTiller.Integration.AotSmoke;

/// <summary>
/// What the facilities of the host record: the order in which its providers ran and its facilities were disposed. A singleton that <see cref="SmokeFacilityBuilderExtensions.AddSmokeFacilities"/> registers,
/// so the providers receive it through constructor injection, the way a package hands its own services to its parts.
/// </summary>
internal sealed class SmokeFacilityLog
{
	private readonly ConcurrentQueue<string> _events = new();

	/// <summary>Gets the events, in the order they happened.</summary>
	internal IReadOnlyList<string> Events => [.. _events];

	/// <summary>Records one event.</summary>
	/// <param name="text">What happened.</param>
	internal void Add(string text) => _events.Enqueue(text);
}

/// <summary>A facility that the host offers on a lease: it says which device and transport it was made for.</summary>
internal interface ISmokeFacility
{
	/// <summary>Gets the description of the lease the facility was made for.</summary>
	string Description { get; }

	/// <summary>Gets a value that says whether the facility was disposed.</summary>
	bool IsDisposed { get; }
}

/// <summary>A facility whose provider always fails.</summary>
internal interface ISmokeBrokenFacility;

/// <summary>A facility whose provider asks for itself, so the request is circular.</summary>
internal interface ISmokeCircularFacility;

/// <summary>A facility that no package offers.</summary>
internal interface ISmokeUnofferedFacility;

/// <summary>
/// The facility: a disposable object the lease owns after a provider handed it out.
/// </summary>
/// <param name="description">The description of the lease.</param>
/// <param name="log">The log of the facilities.</param>
internal sealed class SmokeFacility(string description, SmokeFacilityLog log) : ISmokeFacility, IAsyncDisposable
{
	private int _disposed;

	/// <inheritdoc />
	public string Description { get; } = description;

	/// <inheritdoc />
	public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

	/// <inheritdoc />
	public ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 0)
		{
			log.Add("facility disposed");
		}

		return ValueTask.CompletedTask;
	}
}

/// <summary>
/// The provider of <see cref="ISmokeFacility"/>: it answers for the leases of a protocol that logs in with a dialog in the session (the Telnet lease of the smoke) only, and asks the lease
/// for a facility of another package (the SSH channel), which such a lease does not have, so the nested request ends in a decline.
/// </summary>
/// <param name="log">The log of the facilities.</param>
internal sealed class SmokeFacilityProvider(SmokeFacilityLog log) : IDeviceCapabilityProvider<ISmokeFacility>
{
	/// <inheritdoc />
	public async ValueTask<ISmokeFacility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (context.Transport.Login != TransportLoginStyle.InBandDialog)
		{
			return null;
		}

		ISshChannelProvider? channel = await context.GetCapabilityAsync<ISshChannelProvider>(cancellationToken);
		log.Add("facility provided");
		return new SmokeFacility($"{context.DeviceType} over Telnet, ssh channel offered: {SmokeOutput.YesNo(channel is not null)}", log);
	}
}

/// <summary>
/// The provider that fails with a message that carries a secret, to show that the lease reports a provider failure with fixed text and never with what the provider wrote.
/// </summary>
internal sealed class SmokeBrokenProvider : IDeviceCapabilityProvider<ISmokeBrokenFacility>
{
	/// <summary>The text of the failure the provider throws. It holds the account password on purpose.</summary>
	internal const string SECRET = ScriptedTelnetDevice.ACCOUNT_PASSWORD;

	/// <inheritdoc />
	public ValueTask<ISmokeBrokenFacility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) =>
		throw new InvalidOperationException("the provider failed for the account " + SECRET);
}

/// <summary>
/// The provider that asks the lease for the facility it is providing.
/// </summary>
internal sealed class SmokeCircularProvider : IDeviceCapabilityProvider<ISmokeCircularFacility>
{
	/// <inheritdoc />
	public async ValueTask<ISmokeCircularFacility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		return await context.GetCapabilityAsync<ISmokeCircularFacility>(cancellationToken);
	}
}

/// <summary>A state source of the host (the first one registered).</summary>
internal sealed class SmokeRegistrySource : IStateSource
{
	/// <summary>The name of the source.</summary>
	internal const string SOURCE_NAME = "smoke-registry";

	/// <inheritdoc />
	public string Name => SOURCE_NAME;
}

/// <summary>A state source of the host (the second one registered), built by the container with a service of the facilities.</summary>
internal sealed class SmokeCacheSource : IStateSource
{
	/// <summary>The name of the source.</summary>
	internal const string SOURCE_NAME = "smoke-cache";

	/// <summary>Initializes a new instance of the <see cref="SmokeCacheSource"/> class.</summary>
	/// <param name="log">The log of the facilities.</param>
	public SmokeCacheSource(SmokeFacilityLog log)
	{
		ArgumentNullException.ThrowIfNull(log);

		log.Add("cache source created");
	}

	/// <inheritdoc />
	public string Name => SOURCE_NAME;
}

/// <summary>
/// The verb of the host: three capability providers, two state sources and a preference between them, added to the credential domain of the builder and recorded in the feature log with the owner of the smoke host. It
/// is the shape a package outside the product has, and it is called on the builder like the verbs of the first-party packages.
/// </summary>
internal static class SmokeFacilityBuilderExtensions
{
	/// <summary>The owner every record of the smoke host carries: the full name of this assembly.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Integration.AotSmoke";

	/// <summary>The key of the capability providers of the host in the feature log.</summary>
	internal const string FACILITIES_KEY = "smoke-facilities";

	private const string APPLIES_TO_EVERY_DOMAIN = "The call belongs to the whole container, so it applies to every credential domain, not only to the one of this builder.";

	/// <summary>Adds the facilities of the smoke host: the services they share, the capability providers, the state sources and the preference between them.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	internal static INetTillerBuilder AddSmokeFacilities(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.TryAddSingleton<SmokeFacilityLog>();

		// The facilities stand for the capabilities a package offers on a lease beside the session protocol, which is what the management-capability seam names. No verb records capability providers there, so the host records them
		// itself; the endpoint protocol beside them is the seam's own verb.
		_ = builder
			.AddEndpointProtocol(OWNER, new() { Key = "echo", DefaultPort = 7 })
			.ConfigureCapabilities(static capabilities => capabilities
				.AddCapabilityProvider<ISmokeFacility, SmokeFacilityProvider>()
				.AddCapabilityProvider<ISmokeBrokenFacility, SmokeBrokenProvider>()
				.AddCapabilityProvider<ISmokeCircularFacility, SmokeCircularProvider>())
			.ConfigureState(static state => state
				.AddStateSource<SmokeRegistrySource>()
				.AddStateSource<SmokeCacheSource>()
				.UpdateStateSourceOrder("cisco_ios", SmokeCacheSource.SOURCE_NAME))
			.RecordFeature(FeatureSeams.MANAGEMENT_CAPABILITY, FACILITIES_KEY, FeatureAction.Added, FeatureScope.Container, OWNER)
			.RecordFeature(FeatureSeams.STATE_SOURCE, SmokeRegistrySource.SOURCE_NAME, FeatureAction.Added, FeatureScope.Container, OWNER)
			.RecordFeature(FeatureSeams.STATE_SOURCE, SmokeCacheSource.SOURCE_NAME, FeatureAction.Added, FeatureScope.Container, OWNER);

		// The items belong to the whole container, so a call on the builder of a credential domain applies to every domain and says so.
		if (builder.Name is not null)
		{
			_ = builder
				.RecordFinding(FeatureSeams.MANAGEMENT_CAPABILITY, FACILITIES_KEY, FeatureSeverity.Information, APPLIES_TO_EVERY_DOMAIN, OWNER)
				.RecordFinding(FeatureSeams.STATE_SOURCE, SmokeRegistrySource.SOURCE_NAME, FeatureSeverity.Information, APPLIES_TO_EVERY_DOMAIN, OWNER)
				.RecordFinding(FeatureSeams.STATE_SOURCE, SmokeCacheSource.SOURCE_NAME, FeatureSeverity.Information, APPLIES_TO_EVERY_DOMAIN, OWNER);
		}

		return builder;
	}
}
