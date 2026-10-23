// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the registration of secret decoders: the domains a decoder serves (the default builder: every domain; a keyed builder: its own), the merge of the two, the registration that is idempotent, and the problems that are
/// reported when the options are validated (two decoders for one scheme in one domain, a scheme that breaks the grammar).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretDecoderRegistrationTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private const string REFERENCE = "secret:vault:ref-fake-0001";

	private static readonly DeviceTarget _target = new("device.example.com");

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly ManualTimeProvider _time = new();

	private readonly TelemetryMeterFactory _meters = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		_meters.Dispose();
	}

	private ServiceProvider Build(Action<IServiceCollection> register)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		register(services);
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private ScriptedTransportFactory Scripted() => new("ssh", _time)
	{
		ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
	};

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = REFERENCE;

		// A busy device fails at once: nothing advances the fake clock that a wait would be measured on.
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	private static OptionsValidationException Validate(ServiceProvider provider, string? key = null) =>
		Assert.Throws<OptionsValidationException>(() => _ = key is null ? provider.GetRequiredService<IOptions<NetTillerOptions>>().Value : provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(key));

	private static void AssertValid(ServiceProvider provider, string? key = null) =>
		_ = key is null ? provider.GetRequiredService<IOptions<NetTillerOptions>>().Value : provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(key);

	private static int Count<T>(IServiceCollection services, string? key = null) =>
		services.Count(descriptor => descriptor.ServiceType == typeof(T) && descriptor.IsKeyedService == (key is not null) && (key is null || Equals(descriptor.ServiceKey, key)));

	#region Which domains a decoder serves

	/// <summary>
	/// Verifies that a decoder added through the default builder serves every credential domain: the default one and the keyed ones.
	/// </summary>
	[Fact]
	public async Task AddSecretDecoder_OnTheDefaultBuilder_ServesEveryDomain()
	{
		// Arrange
		ScriptedTransportFactory fallback = Scripted();
		ScriptedTransportFactory lab = Scripted();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o)).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), fallback).AddSecretDecoder<VaultDecoder>();
			_ = services.AddNetTiller(static o => Domain(o), "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), lab);
		});

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(VaultDecoder.VALUE, Assert.Single(fallback.Requests).Password);
		Assert.Equal(VaultDecoder.VALUE, Assert.Single(lab.Requests).Password);
	}

	/// <summary>
	/// Verifies that a decoder added through a keyed builder is invisible to every other domain: they fail as if the scheme did not exist, before they connect, so a vault identity does not leak between domains.
	/// </summary>
	[Fact]
	public async Task AddSecretDecoder_OnAKeyedBuilder_IsInvisibleToTheOtherDomains()
	{
		// Arrange
		ScriptedTransportFactory fallback = Scripted();
		ScriptedTransportFactory lab = Scripted();
		ScriptedTransportFactory prod = Scripted();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o)).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), fallback);
			_ = services.AddNetTiller(static o => Domain(o), "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), lab).AddSecretDecoder<VaultDecoder>();
			_ = services.AddNetTiller(static o => Domain(o), "prod").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), prod);
		});

		// Act
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		DeviceAuthenticationException viaDefault = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct));
		DeviceAuthenticationException viaProd = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => provider.GetRequiredKeyedService<INetTillerClient>("prod").SendCommandAsync(_target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(VaultDecoder.VALUE, Assert.Single(lab.Requests).Password);
		Assert.Equal(SecretDecoders.UnavailableMessage("vault", SecretMember.Password), viaDefault.Message);
		Assert.Equal(viaDefault.Message, viaProd.Message);
		Assert.Empty(fallback.Requests);
		Assert.Empty(prod.Requests);
	}

	/// <summary>
	/// Verifies that the decoders of the default builder and of a keyed builder merge, and that a keyed decoder shadows the shared decoder of its scheme in its own domain only, without a problem being reported.
	/// </summary>
	[Fact]
	public async Task AddSecretDecoder_ASharedAndAKeyedDecoder_MergeAndTheKeyedOneShadowsInItsOwnDomain()
	{
		// Arrange
		ScriptedTransportFactory fallback = Scripted();
		ScriptedTransportFactory lab = Scripted();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o)).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), fallback).AddSecretDecoder<VaultDecoder>().AddSecretDecoder<EnvDecoder>();
			_ = services.AddNetTiller(static o => Domain(o), "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), lab).AddSecretDecoder<OtherVaultDecoder>();
		});

		// Act
		AssertValid(provider);
		AssertValid(provider, "lab");
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(VaultDecoder.VALUE, Assert.Single(fallback.Requests).Password);
		Assert.Equal(OtherVaultDecoder.VALUE, Assert.Single(lab.Requests).Password);
		SecretDecoders labSet = SecretDecoders.Of(provider, "lab");
		Assert.Equal(EnvDecoder.VALUE, await labSet.ResolveAsync("secret:env:x", SecretMember.Password, Ct));
	}

	/// <summary>
	/// Verifies that a decoder type added from the builder of each credential domain is no conflict with itself: the same type is shared by the default builder and keyed for the other domain.
	/// </summary>
	[Fact]
	public async Task AddSecretDecoder_TheSameTypeFromTwoDomains_WorksInBothWithoutAProblem()
	{
		// Arrange
		ScriptedTransportFactory fallback = Scripted();
		ScriptedTransportFactory lab = Scripted();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o)).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), fallback).AddSecretDecoder<VaultDecoder>();
			_ = services.AddNetTiller(static o => Domain(o), "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), lab).AddSecretDecoder<VaultDecoder>();
		});

		// Act
		AssertValid(provider);
		AssertValid(provider, "lab");
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(VaultDecoder.VALUE, Assert.Single(fallback.Requests).Password);
		Assert.Equal(VaultDecoder.VALUE, Assert.Single(lab.Requests).Password);
	}

	#endregion

	#region Registration

	/// <summary>
	/// Verifies that a type is registered once for a domain however often it is added, that an instance is registered once by reference, that two instances of one type are both registered, and that one validator serves all of them.
	/// </summary>
	[Fact]
	public void AddSecretDecoder_IsIdempotent_ByTypeAndByReference()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: "lab");
		VaultDecoder instance = new();

		// Act
		_ = builder.AddSecretDecoder<EnvDecoder>().AddSecretDecoder<EnvDecoder>().AddSecretDecoder(instance).AddSecretDecoder(instance).AddSecretDecoder(new VaultDecoder());
		_ = lab.AddSecretDecoder<EnvDecoder>().AddSecretDecoder<EnvDecoder>().AddSecretDecoder(instance).AddSecretDecoder(instance);

		// Assert
		Assert.Equal(1 + 2, Count<ISecretDecoder>(services));
		Assert.Equal(1 + 1, Count<ISecretDecoder>(services, "lab"));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && descriptor.ImplementationType == typeof(SecretDecoderValidator));
	}

	/// <summary>
	/// Verifies that the arguments are checked.
	/// </summary>
	[Fact]
	public void AddSecretDecoder_RefusesNulls()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => SecretDecoderBuilderExtensions.AddSecretDecoder<VaultDecoder>(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => SecretDecoderBuilderExtensions.AddSecretDecoder(null!, new VaultDecoder()));
		_ = Assert.Throws<ArgumentNullException>(() => builder.AddSecretDecoder(null!));
	}

	#endregion

	#region Problems

	/// <summary>
	/// Verifies that two decoder types for one scheme in the shared layer are reported when the options are validated, for the default domain and for every keyed one, with fixed text that names the scheme.
	/// </summary>
	[Fact]
	public void Validation_WithTwoDecodersForOneScheme_ReportsItInEveryDomain()
	{
		// Arrange
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o)).AddSecretDecoder<VaultDecoder>().AddSecretDecoder<OtherVaultDecoder>();
			_ = services.AddNetTiller(static o => Domain(o), "lab");
		});

		// Act
		OptionsValidationException viaDefault = Validate(provider);
		OptionsValidationException viaLab = Validate(provider, "lab");

		// Assert
		Assert.Equal([SecretDecoders.ConflictMessage("vault")], viaDefault.Failures);
		Assert.Equal(viaDefault.Failures, viaLab.Failures);
	}

	/// <summary>
	/// Verifies that two decoders for one scheme in a keyed layer are reported for that domain only: the other domains are valid.
	/// </summary>
	[Fact]
	public void Validation_WithTwoDecodersForOneSchemeInAKeyedDomain_ReportsItForThatDomainOnly()
	{
		// Arrange
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o));
			_ = services.AddNetTiller(static o => Domain(o), "lab").AddSecretDecoder<VaultDecoder>().AddSecretDecoder<OtherVaultDecoder>();
			_ = services.AddNetTiller(static o => Domain(o), "prod").AddSecretDecoder<VaultDecoder>();
		});

		// Act
		OptionsValidationException viaLab = Validate(provider, "lab");

		// Assert
		Assert.Equal([SecretDecoders.ConflictMessage("vault")], viaLab.Failures);
		AssertValid(provider);
		AssertValid(provider, "prod");
	}

	/// <summary>
	/// Verifies that two instances of one scheme are reported like two types, and that two instances of one type with different schemes are not.
	/// </summary>
	[Fact]
	public void Validation_WithInstances_ReportsOnlyTheSchemeThatTwoOfThemShare()
	{
		// Arrange
		using ServiceProvider conflicting = Build(services => services.AddNetTillerWithDefaultDrivers(static o => Domain(o)).AddSecretDecoder(new VaultDecoder()).AddSecretDecoder(new VaultDecoder()));
		using ServiceProvider different = Build(services => services.AddNetTillerWithDefaultDrivers(static o => Domain(o)).AddSecretDecoder(new SchemeDecoder("one")).AddSecretDecoder(new SchemeDecoder("two")));

		// Act
		OptionsValidationException failure = Validate(conflicting);

		// Assert
		Assert.Equal([SecretDecoders.ConflictMessage("vault")], failure.Failures);
		AssertValid(different);
	}

	/// <summary>
	/// Verifies that a decoder whose scheme breaks the grammar is reported without the scheme being quoted.
	/// </summary>
	[Fact]
	public void Validation_WithASchemeThatBreaksTheGrammar_ReportsItWithoutQuotingIt()
	{
		// Arrange
		using ServiceProvider provider = Build(services => services.AddNetTillerWithDefaultDrivers(static o => Domain(o)).AddSecretDecoder(new SchemeDecoder("Bad_Scheme")));

		// Act
		OptionsValidationException failure = Validate(provider);

		// Assert
		Assert.Equal([SecretDecoders.SchemeMessage(nameof(SchemeDecoder))], failure.Failures);
		Assert.DoesNotContain("Bad_Scheme", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the problems of the decoders join the problems of the features in the one failure of the validation, so a host sees all of them at once.
	/// </summary>
	[Fact]
	public void Validation_JoinsTheProblemsOfTheDecodersAndOfTheFeatures()
	{
		// Arrange
		using ServiceProvider provider = Build(services => services.AddNetTillerWithDefaultDrivers(static o => Domain(o))
			.RecordFinding(FeatureSeams.DRIVER, "acme-os", FeatureSeverity.Problem, "A package could not register its driver.", OWNER)
			.AddSecretDecoder<VaultDecoder>()
			.AddSecretDecoder<OtherVaultDecoder>());

		// Act
		OptionsValidationException failure = Validate(provider);

		// Assert
		Assert.Equal(2, failure.Failures.Count());
		Assert.Contains("NetTiller feature problem on the seam 'driver' (key 'acme-os'): A package could not register its driver.", failure.Failures);
		Assert.Contains(SecretDecoders.ConflictMessage("vault"), failure.Failures);
	}

	/// <summary>
	/// Verifies that a host that validates on start fails to start when two decoders share a scheme.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ValidateOnStart_WithTwoDecodersForOneScheme_FailsTheStartOfTheHost()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Host"] = "device.example.com" }).Build();
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices((context, services) =>
			{
				_ = services.AddSingleton(configuration);
				_ = services.AddNetTillerWithDefaultDrivers("NetTiller", validateOptionsOnStart: true).AddSecretDecoder<VaultDecoder>().AddSecretDecoder<OtherVaultDecoder>();
			})
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		_ = Assert.Single(failure.Failures);
	}

	#endregion

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class VaultDecoder : ISecretDecoder
	{
		public const string VALUE = "from-vault-fake-1";

		public string Scheme => "vault";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(VALUE);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class OtherVaultDecoder : ISecretDecoder
	{
		public const string VALUE = "from-other-vault-fake-1";

		public string Scheme => "vault";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(VALUE);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class EnvDecoder : ISecretDecoder
	{
		public const string VALUE = "from-env-fake-1";

		public string Scheme => "env";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(VALUE);
	}

	private sealed class SchemeDecoder(string scheme) : ISecretDecoder
	{
		public string Scheme => scheme;

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("from-scheme-fake-1");
	}
}
