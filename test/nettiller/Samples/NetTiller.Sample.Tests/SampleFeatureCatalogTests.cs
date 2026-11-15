// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// What the verbs of the sample leave in the feature catalog that a host reads: the owner, the seam and the key of each item, the repeat of a verb that changes nothing, the information that a verb of the whole
/// container gives when the builder of a credential domain calls it, and the replacement of the session protocol.
/// </summary>
public sealed class SampleFeatureCatalogTests
{
	private const string LAB = "lab";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	// The items the sample records itself, with the seam, the key and the scope of each: the secret decoders are recorded by the core verb that registers them.
	private static readonly (string Seam, string Key, FeatureScope Scope)[] _items =
	[
		(FeatureSeams.DRIVER, SampleNames.PLATFORM, FeatureScope.Container),
		(FeatureSeams.STRUCTURED_PARSER, SampleNames.TEMPLATES_KEY, FeatureScope.Domain),
		(FeatureSeams.CONFIG_RULE, SampleNames.CONFIG_RULES_KEY, FeatureScope.Container),
		(FeatureSeams.TRANSCRIPT_SINK, SampleNames.TRANSCRIPT_SINK_KEY, FeatureScope.Domain),
		(FeatureSeams.GOVERNANCE, SampleNames.AUDIT_SINK_KEY, FeatureScope.Container),
		(FeatureSeams.GOVERNANCE, SampleNames.APPROVAL_HOOK_KEY, FeatureScope.Container),
		(FeatureSeams.GOVERNANCE, SampleNames.COMMAND_POLICY_KEY, FeatureScope.Container),
		(FeatureSeams.INVENTORY_SOURCE, SampleNames.INVENTORY_SOURCE_KEY, FeatureScope.Container),
	];

	// The gate and the guard are recorded by the core verbs that register them, under the owner of the core, with the kind of the item and the name of its type as the key.
	private static readonly string[] _coreKeys = ["session-write-gate." + nameof(LoopbackWriteGate), "connection-guard." + nameof(LoopbackConnectionGuard)];

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	[Fact]
	public void Owner_IsTheFullNameOfTheAssemblyThatDeclaresTheVerbs() =>
		Assert.Equal(SampleNames.OWNER, typeof(SampleBuilderExtensions).Assembly.GetName().Name);

	[Fact]
	public void AddSample_RecordsEveryItemItRegisters_WithTheOwnerOfTheSample()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().AddSample();

		FeatureCatalog catalog = CatalogOf(services);

		foreach ((string seam, string key, FeatureScope scope) in _items)
		{
			FeatureRecord record = Assert.Single(catalog.Effective, item => item.Seam == seam && item.Key == key);
			Assert.Equal(FeatureAction.Added, record.Action);
			Assert.Equal(scope, record.Scope);
			Assert.Equal(SampleNames.OWNER, record.Owner);
			Assert.Null(record.Domain);
		}

		FeatureRecord protocol = Assert.Single(catalog.Effective, static item => item.Seam == FeatureSeams.SESSION_PROTOCOL);
		Assert.Equal(SampleTransportFactory.TRANSPORT_NAME, protocol.Key);
		Assert.Equal(FeatureAction.Selected, protocol.Action);
		Assert.Equal(FeatureScope.Domain, protocol.Scope);
		Assert.Equal(SampleNames.OWNER, protocol.Owner);
		Assert.Empty(catalog.Findings);
	}

	[Fact]
	public void AddSample_RecordsTheSecretDecodersOnlyThroughTheCoreVerbThatRegistersThem()
	{
		SampleParts sample = new(secretsDirectory: Path.GetTempPath());
		ServiceCollection services = new();
		_ = services.AddNetTiller().AddSampleParts(sample);

		FeatureCatalog catalog = CatalogOf(services);

		FeatureRecord[] decoders = [.. catalog.Effective.Where(static item => item.Seam == FeatureSeams.SECRET_DECODER)];
		Assert.Equal(2, decoders.Length);
		Assert.All(decoders, static decoder => Assert.Equal(CORE_OWNER, decoder.Owner));
	}

	[Fact]
	public void AddSample_RecordsTheWriteGateAndTheConnectionGuardOnlyThroughTheCoreVerbsThatRegisterThem()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().AddSample();

		FeatureCatalog catalog = CatalogOf(services);

		foreach (string key in _coreKeys)
		{
			FeatureRecord record = Assert.Single(catalog.History, item => item.Seam == FeatureSeams.GOVERNANCE && item.Key == key);
			Assert.Equal(FeatureAction.Added, record.Action);
			Assert.Equal(FeatureScope.Container, record.Scope);
			Assert.Equal(CORE_OWNER, record.Owner);
			Assert.Null(record.Domain);
			Assert.True(catalog.Has(FeatureSeams.GOVERNANCE, key, null));
		}

		Assert.Empty(catalog.Findings);
	}

	[Fact]
	public void AddSample_CalledTwice_ChangesNothingButTheReplacementOfTheProtocol()
	{
		SampleParts sample = new();
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		_ = builder.AddSampleParts(sample);
		int records = CatalogOf(services).History.Count;
		int registrations = services.Count;

		_ = builder.AddSampleParts(sample);
		FeatureCatalog second = CatalogOf(services);

		foreach ((string seam, string key, _) in _items)
		{
			Assert.Single(second.History, item => item.Seam == seam && item.Key == key);
		}

		Assert.Equal(records + 1, second.History.Count);
		Assert.Equal(FeatureAction.Replaced, second.History[^1].Action);
		Assert.Equal(FeatureSeams.SESSION_PROTOCOL, second.History[^1].Seam);
		FeatureFinding replaced = Assert.Single(second.Findings);
		Assert.Equal(FeatureSeverity.Information, replaced.Severity);
		Assert.Equal(FeatureSeams.SESSION_PROTOCOL, replaced.Seam);
		Assert.Equal(registrations, services.Count);
	}

	[Fact]
	public void UseSampleProtocol_CalledTwice_ReplacesTheDeviceAndRecordsTheReplacementAsInformation()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().UseSampleProtocol().UseSampleProtocol();

		FeatureCatalog catalog = CatalogOf(services);

		Assert.Equal([FeatureAction.Selected, FeatureAction.Replaced], catalog.History.Where(static record => record.Seam == FeatureSeams.SESSION_PROTOCOL).Select(static record => record.Action));
		Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.SESSION_PROTOCOL);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(SampleNames.OWNER, finding.Owner);
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(IDeviceTransportFactory)));
	}

	[Fact]
	public void AddSample_FromTheBuilderOfACredentialDomain_SaysThatTheItemsOfTheWholeContainerApplyToEveryDomain()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(serviceKey: LAB).AddSample();

		FeatureCatalog catalog = CatalogOf(services);

		foreach ((string seam, string key, FeatureScope scope) in _items)
		{
			FeatureFinding[] about = [.. catalog.Findings.Where(finding => finding.Seam == seam && finding.Key == key)];
			if (scope == FeatureScope.Container)
			{
				FeatureFinding finding = Assert.Single(about);
				Assert.Equal(FeatureSeverity.Information, finding.Severity);
				Assert.Equal(LAB, finding.Domain);
				Assert.Equal(SampleNames.OWNER, finding.Owner);
				Assert.True(catalog.Has(seam, key, null) && catalog.Has(seam, key, "other-domain"));
			}
			else
			{
				Assert.Empty(about);
				Assert.True(catalog.Has(seam, key, LAB));
				Assert.False(catalog.Has(seam, key, null));
			}
		}

		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	[Fact]
	public void AddSample_FromTheBuilderOfACredentialDomain_SaysThatTheWriteGateAndTheConnectionGuardApplyToEveryDomain()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(serviceKey: LAB).AddSample();

		FeatureCatalog catalog = CatalogOf(services);

		foreach (string key in _coreKeys)
		{
			FeatureFinding finding = Assert.Single(catalog.Findings, item => item.Seam == FeatureSeams.GOVERNANCE && item.Key == key);
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(LAB, finding.Domain);
			Assert.Equal(CORE_OWNER, finding.Owner);
			Assert.True(catalog.Has(FeatureSeams.GOVERNANCE, key, null) && catalog.Has(FeatureSeams.GOVERNANCE, key, "other-domain"));
		}
	}

	[Fact]
	public void AddSample_ForTwoCredentialDomains_RegistersTheWriteGateAndTheConnectionGuardOnce()
	{
		SampleParts sample = new();
		ServiceCollection services = new();
		_ = services.AddNetTiller().AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: LAB).AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		foreach (string key in _coreKeys)
		{
			Assert.Single(catalog.History, item => item.Seam == FeatureSeams.GOVERNANCE && item.Key == key);
		}

		Assert.IsType<LoopbackWriteGate>(Assert.Single(provider.GetServices<ISessionWriteGate>()));
		Assert.IsType<LoopbackConnectionGuard>(Assert.Single(provider.GetServices<IConnectionGuard>()));
	}

	[Fact]
	public void AddSampleWriteGateAndAddSampleConnectionGuard_CalledOnTheirOwn_RegisterOnlyTheirItem()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static scope => scope.AddSampleWriteGate());
		using ServiceProvider gateOnly = services.BuildServiceProvider();
		ServiceCollection other = new();
		_ = other.AddNetTiller().ConfigureGovernance(static scope => scope.AddSampleConnectionGuard());
		using ServiceProvider guardOnly = other.BuildServiceProvider();

		Assert.IsType<LoopbackWriteGate>(Assert.Single(gateOnly.GetServices<ISessionWriteGate>()));
		Assert.Empty(gateOnly.GetServices<IConnectionGuard>());
		Assert.IsType<LoopbackConnectionGuard>(Assert.Single(guardOnly.GetServices<IConnectionGuard>()));
		Assert.Empty(guardOnly.GetServices<ISessionWriteGate>());
	}

	[Fact]
	public void AddSample_ForTwoCredentialDomains_RecordsTheItemsOfEachDomainOnceAndTheItemsOfTheContainerOnce()
	{
		SampleParts sample = new();
		ServiceCollection services = new();
		_ = services.AddNetTiller().AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: LAB).AddSampleParts(sample);

		FeatureCatalog catalog = CatalogOf(services);

		foreach ((string seam, string key, FeatureScope scope) in _items)
		{
			FeatureRecord[] records = [.. catalog.History.Where(item => item.Seam == seam && item.Key == key)];
			Assert.Equal(scope == FeatureScope.Container ? 1 : 2, records.Length);
		}

		Assert.True(catalog.Has(FeatureSeams.SESSION_PROTOCOL, SampleTransportFactory.TRANSPORT_NAME, null));
		Assert.True(catalog.Has(FeatureSeams.SESSION_PROTOCOL, SampleTransportFactory.TRANSPORT_NAME, LAB));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	[Fact]
	public void AddSample_ToAHostThatAlreadyAddedTheSinkOfTheSample_RegistersItOnce()
	{
		RecordingTranscriptSink sink = new();
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureObservability(scope => scope.AddSampleTranscriptSink(sink)).AddSample(transcripts: new RecordingTranscriptSink());
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(sink, Assert.Single(provider.GetServices<ISessionTranscriptSink>()));
		Assert.Single(provider.GetRequiredService<FeatureCatalog>().History, static record => record.Seam == FeatureSeams.TRANSCRIPT_SINK && record.Key == SampleNames.TRANSCRIPT_SINK_KEY);
	}
}
