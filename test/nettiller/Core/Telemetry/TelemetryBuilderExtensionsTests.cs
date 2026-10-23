// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;
using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="TelemetryBuilderExtensions"/> and of the way the container hands the sinks to a credential domain (<see cref="TranscriptSinkServices"/>): what each overload registers, that a domain keeps one sink of
/// each type, that a keyed builder reaches its own domain and the default builder every domain, and what the client is given.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelemetryBuilderExtensionsTests : IDisposable
{
	private readonly ManualTimeProvider _time = new();

	private readonly TempDirectory _temp = new();

	private readonly List<ServiceProvider> _providers = [];

	private static ISessionTranscriptSink[] MembersOf(ISessionTranscriptSink? sink) => [.. Assert.IsType<CompositeSessionTranscriptSink>(sink).Members];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		_temp.Dispose();
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private ISessionTranscriptSink? Resolve(ServiceProvider provider, string? key = null, Action<NetTillerOptions>? configure = null)
	{
		NetTillerOptions options = new() { SessionCloseTimeout = TimeSpan.FromSeconds(10) };
		configure?.Invoke(options);
		return TranscriptSinkServices.Resolve(provider, key, options, _time, logger: null);
	}

	#region Registration

	/// <summary>
	/// Verifies that a missing builder or sink is refused by both overloads.
	/// </summary>
	[Fact]
	public void AddTranscriptSink_RefusesNullArguments()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		Assert.Throws<ArgumentNullException>(static () => TelemetryBuilderExtensions.AddTranscriptSink<ProbeTranscriptSink>(null!));
		Assert.Throws<ArgumentNullException>(static () => TelemetryBuilderExtensions.AddTranscriptSink(null!, new ProbeTranscriptSink()));
		Assert.Throws<ArgumentNullException>(() => builder.ConfigureObservability(static observability => observability.AddTranscriptSink(null!)));
	}

	/// <summary>
	/// Verifies that both overloads return the builder, for chaining.
	/// </summary>
	[Fact]
	public void AddTranscriptSink_ReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		Assert.Same(builder, builder.ConfigureObservability(static observability => observability.AddTranscriptSink<ProbeTranscriptSink>()));
		Assert.Same(builder, builder.ConfigureObservability(static observability => observability.AddTranscriptSink(new MemorySessionTranscriptSink(new MemoryTranscriptStore()))));
	}

	/// <summary>
	/// Verifies that the default builder registers the sink for every domain (without a key) and a keyed builder for its own domain only (with its key), for the generic and the instance overload.
	/// </summary>
	[Fact]
	public void AddTranscriptSink_RegistersWithTheKeyOfTheBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink instance = new(new MemoryTranscriptStore());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddTranscriptSink<ProbeTranscriptSink>());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureObservability(observability => observability.AddTranscriptSink(instance));
		ServiceProvider provider = Build(services);

		// Assert
		Assert.IsType<ProbeTranscriptSink>(Assert.Single(provider.GetServices<ISessionTranscriptSink>()));
		Assert.Same(instance, Assert.Single(provider.GetKeyedServices<ISessionTranscriptSink>("lab")));
		Assert.Empty(provider.GetKeyedServices<ISessionTranscriptSink>("other"));
	}

	/// <summary>
	/// Verifies that a sink registered with the generic overload is a singleton.
	/// </summary>
	[Fact]
	public void AddTranscriptSink_Generic_RegistersASingleton()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddTranscriptSink<ProbeTranscriptSink>());
		ServiceProvider provider = Build(services);

		// Act and Assert
		Assert.Same(provider.GetServices<ISessionTranscriptSink>().Single(), provider.GetServices<ISessionTranscriptSink>().Single());
	}

	/// <summary>
	/// Verifies that a domain keeps one sink of each type, whichever overload added it and however often: the same type again, the same instance again, another instance of the type, the type after an instance, an instance after
	/// the type.
	/// </summary>
	[Fact]
	public void AddTranscriptSink_KeepsOneSinkOfEachTypePerDomain()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		MemorySessionTranscriptSink first = new(new MemoryTranscriptStore());

		// Act
		_ = builder.ConfigureObservability(static observability => observability.AddTranscriptSink<ProbeTranscriptSink>().AddTranscriptSink<ProbeTranscriptSink>().AddTranscriptSink(new ProbeTranscriptSink()));
		_ = builder.ConfigureObservability(observability => observability.AddTranscriptSink(first).AddTranscriptSink(first).AddTranscriptSink(new MemorySessionTranscriptSink(new MemoryTranscriptStore())));
		ServiceProvider provider = Build(services);

		// Assert
		ISessionTranscriptSink[] sinks = [.. provider.GetServices<ISessionTranscriptSink>()];
		Assert.Equal(2, sinks.Length);
		Assert.IsType<ProbeTranscriptSink>(sinks[0]);
		Assert.Same(first, sinks[1]);
	}

	/// <summary>
	/// Verifies that the one-sink-per-type rule is kept for each key on its own: the same type is registered once without a key and once for each key.
	/// </summary>
	[Fact]
	public void AddTranscriptSink_ForTheSameTypeInTwoDomains_RegistersItInEach()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddTranscriptSink<ProbeTranscriptSink>());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureObservability(static observability => observability.AddTranscriptSink<ProbeTranscriptSink>().AddTranscriptSink<ProbeTranscriptSink>());
		ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(provider.GetServices<ISessionTranscriptSink>());
		_ = Assert.Single(provider.GetKeyedServices<ISessionTranscriptSink>("lab"));
	}

	/// <summary>
	/// Verifies that a registration whose type cannot be told (a factory) does not keep a sink of that type from being added.
	/// </summary>
	[Fact]
	public void AddTranscriptSink_AfterAFactoryRegistration_StillRegistersTheSink()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<ISessionTranscriptSink>(static _ => new ProbeTranscriptSink());
		_ = services.AddKeyedSingleton<ISessionTranscriptSink>("lab", static (_, _) => new ProbeTranscriptSink());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddTranscriptSink<ProbeTranscriptSink>());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureObservability(static observability => observability.AddTranscriptSink<ProbeTranscriptSink>());
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(2, provider.GetServices<ISessionTranscriptSink>().Count());
		Assert.Equal(2, provider.GetKeyedServices<ISessionTranscriptSink>("lab").Count());
	}

	#endregion

	#region What the client is given

	/// <summary>
	/// Verifies that nothing registered gives nothing, with or without a session log directory: the client then does what it always did.
	/// </summary>
	/// <param name="withDirectory">Whether the options name a session log directory.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Resolve_WithNoSink_GivesNothing(bool withDirectory)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		ServiceProvider provider = Build(services);

		// Act
		ISessionTranscriptSink? sink = Resolve(provider, configure: options => options.SessionLogDirectory = withDirectory ? _temp.Path : null);

		// Assert
		Assert.Null(sink);
	}

	/// <summary>
	/// Verifies that a lone sink is given as it is, without a wrapper, so it keeps the contract of a sink of a session: a failure of it ends the session.
	/// </summary>
	[Fact]
	public void Resolve_WithOneSink_GivesTheSinkItself()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink sink = new(new MemoryTranscriptStore());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(observability => observability.AddTranscriptSink(sink));
		ServiceProvider provider = Build(services);

		// Act and Assert
		Assert.Same(sink, Resolve(provider));
	}

	/// <summary>
	/// Verifies that several sinks are given as one composite, in registration order, with the cut of the bound of the session of the options.
	/// </summary>
	[Fact]
	public void Resolve_WithSeveralSinks_GivesACompositeInRegistrationOrder()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink first = new(new MemoryTranscriptStore());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(observability => observability.AddTranscriptSink(first).AddTranscriptSink<ProbeTranscriptSink>());
		ServiceProvider provider = Build(services);

		// Act
		ISessionTranscriptSink? sink = Resolve(provider, configure: static options => options.SessionCloseTimeout = TimeSpan.FromSeconds(20));

		// Assert
		CompositeSessionTranscriptSink composite = Assert.IsType<CompositeSessionTranscriptSink>(sink);
		Assert.Same(first, composite.Members[0]);
		Assert.IsType<ProbeTranscriptSink>(composite.Members[1]);
		Assert.Equal(TimeSpan.FromSeconds(18), composite.Cut);
	}

	/// <summary>
	/// Verifies that a sink of the default builder serves every domain, that a sink of a keyed builder serves its own domain only, and that the sinks of both come in one composite for the keyed domain, the shared ones first.
	/// </summary>
	[Fact]
	public void Resolve_MergesTheSharedSinksWithThoseOfTheKeyedDomain_AndNoOtherKey()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink shared = new(new MemoryTranscriptStore());
		ProbeTranscriptSink labOnly = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(observability => observability.AddTranscriptSink(shared));
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureObservability(observability => observability.AddTranscriptSink(labOnly));
		ServiceProvider provider = Build(services);

		// Act
		ISessionTranscriptSink? forDefault = Resolve(provider);
		ISessionTranscriptSink? forLab = Resolve(provider, "lab");
		ISessionTranscriptSink? forOther = Resolve(provider, "other");

		// Assert
		Assert.Same(shared, forDefault);
		Assert.Equal([shared, labOnly], MembersOf(forLab));
		Assert.Same(shared, forOther);
	}

	/// <summary>
	/// Verifies that a keyed sink alone gives nothing to the default domain.
	/// </summary>
	[Fact]
	public void Resolve_ForTheDefaultDomain_IgnoresTheSinksOfAKeyedBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").ConfigureObservability(static observability => observability.AddTranscriptSink<ProbeTranscriptSink>());
		ServiceProvider provider = Build(services);

		// Act and Assert
		Assert.Null(Resolve(provider));
		Assert.IsType<ProbeTranscriptSink>(Resolve(provider, "lab"));
	}

	/// <summary>
	/// Verifies that the same type added through the default builder and a keyed builder reaches the keyed domain once, whether it was added as a type or as instances, so a plugin that is configured once for each
	/// domain does not write a transcript twice.
	/// </summary>
	[Fact]
	public void Resolve_ForTheSameTypeFromBothBuilders_GivesItOnce()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink same = new(new MemoryTranscriptStore());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(observability => observability.AddTranscriptSink<ProbeTranscriptSink>().AddTranscriptSink(same));
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureObservability(observability => observability.AddTranscriptSink<ProbeTranscriptSink>().AddTranscriptSink(same).AddTranscriptSink(new MemorySessionTranscriptSink(new MemoryTranscriptStore())));
		ServiceProvider provider = Build(services);

		// Act
		ISessionTranscriptSink[] members = MembersOf(Resolve(provider, "lab"));

		// Assert
		Assert.Equal(2, members.Length);
		Assert.IsType<ProbeTranscriptSink>(members[0]);
		Assert.Same(same, members[1]);
	}

	/// <summary>
	/// Verifies that a sink that the application registered directly as an <see cref="ISessionTranscriptSink"/> counts as a sink of every domain.
	/// </summary>
	[Fact]
	public void Resolve_CountsASinkRegisteredDirectlyInTheContainer()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink direct = new(new MemoryTranscriptStore());
		_ = services.AddSingleton<ISessionTranscriptSink>(direct);
		_ = services.AddNetTillerWithDefaultDrivers();
		ServiceProvider provider = Build(services);

		// Act and Assert
		Assert.Same(direct, Resolve(provider));
	}

	/// <summary>
	/// Verifies that with a session log directory the file sink joins the sinks of the plugins as a member, so setting a directory does not turn off by the presence of a plugin sink, and that it comes last.
	/// </summary>
	[Fact]
	public void Resolve_WithASessionLogDirectory_AddsTheFileSinkAsAMember()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink plugin = new(new MemoryTranscriptStore());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(observability => observability.AddTranscriptSink(plugin));
		ServiceProvider provider = Build(services);

		// Act
		ISessionTranscriptSink[] members = MembersOf(Resolve(provider, configure: options => options.SessionLogDirectory = _temp.Path));

		// Assert
		Assert.Equal(2, members.Length);
		Assert.Same(plugin, members[0]);
		Assert.IsType<FileSessionTranscriptSink>(members[1]);
	}

	/// <summary>
	/// Verifies that the file sink of the directory is not taken for a duplicate of a file sink that a plugin registered: they write to different places.
	/// </summary>
	[Fact]
	public void Resolve_WithAFileSinkOfAPluginAndADirectory_KeepsBoth()
	{
		// Arrange
		ServiceCollection services = new();
		FileSessionTranscriptSink pluginFiles = new(new SessionTranscriptFileOptions { Directory = _temp.Combine("plugin") }, _time);
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(observability => observability.AddTranscriptSink(pluginFiles));
		ServiceProvider provider = Build(services);

		// Act
		ISessionTranscriptSink[] members = MembersOf(Resolve(provider, configure: options => options.SessionLogDirectory = _temp.Combine("options")));

		// Assert
		Assert.Same(pluginFiles, members[0]);
		Assert.NotSame(pluginFiles, Assert.IsType<FileSessionTranscriptSink>(members[1]));
	}

	/// <summary>
	/// Verifies that a blank session log directory adds no file sink.
	/// </summary>
	[Fact]
	public void Resolve_WithABlankSessionLogDirectory_AddsNoFileSink()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink plugin = new(new MemoryTranscriptStore());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(observability => observability.AddTranscriptSink(plugin));
		ServiceProvider provider = Build(services);

		// Act and Assert
		Assert.Same(plugin, Resolve(provider, configure: static options => options.SessionLogDirectory = "  "));
	}

	#endregion
}
