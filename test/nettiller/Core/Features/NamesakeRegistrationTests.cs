// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests that the verbs which keep an item once by its type register two different types that share a simple name: a closed generic type with another argument, a type of another namespace, and two types whose long names are
/// cut at the same place. The registration is decided by the type, so the record of the feature log must not make a second type look like the first one, which would drop a deny policy, an approval or an audit trail without a finding.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NamesakeRegistrationTests
{
	private static List<Type> RegisteredOf<TService>(IServiceCollection services) => [.. services.Where(static descriptor => descriptor.ServiceType == typeof(TService) && !descriptor.IsKeyedService).Select(static descriptor => descriptor.ImplementationInstance?.GetType() ?? descriptor.ImplementationType!)];

	private static List<string> KeysOf(IServiceCollection services, string seam) => [.. FeatureLog.Find(services)!.History.Where(record => record.Seam == seam).Select(static record => record.Key)];

	private static Type[] Namesakes() =>
	[
		typeof(Alpha.Dup),
		typeof(Beta.Dup),
		typeof(Generic<FirstTag>),
		typeof(Generic<SecondTag>),
		typeof(NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeOne),
		typeof(NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeTwo),
	];

	/// <summary>
	/// Verifies that audit sinks that share a simple name are all registered, added by type and as instances, and that each has a key of its own in the feature log.
	/// </summary>
	[Fact]
	public void AddAuditSink_ForTypesThatShareASimpleName_RegistersEachOfThem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance
			.AddAuditSink<Alpha.Dup>()
			.AddAuditSink<Beta.Dup>()
			.AddAuditSink<Generic<FirstTag>>()
			.AddAuditSink(new Generic<SecondTag>())
			.AddAuditSink<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeOne>()
			.AddAuditSink(new NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeTwo()));

		// Assert
		Assert.Equal(Namesakes(), RegisteredOf<IAuditSink>(services));
		Assert.Equal(6, KeysOf(services, FeatureSeams.GOVERNANCE).Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	/// <summary>
	/// Verifies that adding a namesake again, by type or as an instance, still changes nothing: the registration is once for each type.
	/// </summary>
	[Fact]
	public void AddAuditSink_ForNamesakesAddedTwice_RegistersEachTypeOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance
			.AddAuditSink<Alpha.Dup>()
			.AddAuditSink<Beta.Dup>()
			.AddAuditSink(new Alpha.Dup())
			.AddAuditSink<Beta.Dup>()
			.AddAuditSink<Alpha.Dup>());

		// Assert
		Assert.Equal([typeof(Alpha.Dup), typeof(Beta.Dup)], RegisteredOf<IAuditSink>(services));
		Assert.Equal(2, KeysOf(services, FeatureSeams.GOVERNANCE).Count);
	}

	/// <summary>
	/// Verifies that approval hooks that share a simple name are all registered.
	/// </summary>
	[Fact]
	public void AddApprovalHook_ForTypesThatShareASimpleName_RegistersEachOfThem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance
			.AddApprovalHook<Alpha.Dup>()
			.AddApprovalHook<Beta.Dup>()
			.AddApprovalHook<Generic<FirstTag>>()
			.AddApprovalHook(new Generic<SecondTag>())
			.AddApprovalHook<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeOne>()
			.AddApprovalHook(new NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeTwo()));

		// Assert
		Assert.Equal(Namesakes(), RegisteredOf<IApprovalHook>(services));
		Assert.Equal(6, KeysOf(services, FeatureSeams.GOVERNANCE).Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	/// <summary>
	/// Verifies that command policies that share a simple name are all registered, so a deny policy is not dropped because another policy has the same name.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_ForTypesThatShareASimpleName_RegistersEachOfThem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance
			.AddCommandPolicy<Alpha.Dup>()
			.AddCommandPolicy<Beta.Dup>()
			.AddCommandPolicy<Generic<FirstTag>>()
			.AddCommandPolicy(new Generic<SecondTag>())
			.AddCommandPolicy<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeOne>()
			.AddCommandPolicy(new NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeTwo()));

		// Assert
		Assert.Equal(Namesakes(), RegisteredOf<ICommandPolicy>(services));
		Assert.Equal(6, KeysOf(services, FeatureSeams.GOVERNANCE).Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	/// <summary>
	/// Verifies that operation filters that share a simple name are all registered.
	/// </summary>
	[Fact]
	public void AddOperationFilter_ForTypesThatShareASimpleName_RegistersEachOfThem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance
			.AddOperationFilter<Alpha.Dup>()
			.AddOperationFilter<Beta.Dup>()
			.AddOperationFilter<Generic<FirstTag>>()
			.AddOperationFilter<Generic<SecondTag>>()
			.AddOperationFilter<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeOne>()
			.AddOperationFilter<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeTwo>());

		// Assert
		Assert.Equal(Namesakes(), RegisteredOf<INetTillerOperationFilter>(services));
		Assert.Equal(6, KeysOf(services, FeatureSeams.GOVERNANCE).Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	/// <summary>
	/// Verifies that transcript sinks that share a simple name are all registered for a domain.
	/// </summary>
	[Fact]
	public void AddTranscriptSink_ForTypesThatShareASimpleName_RegistersEachOfThem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureObservability(static observability => observability
			.AddTranscriptSink<Alpha.Dup>()
			.AddTranscriptSink<Beta.Dup>()
			.AddTranscriptSink<Generic<FirstTag>>()
			.AddTranscriptSink(new Generic<SecondTag>())
			.AddTranscriptSink<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeOne>()
			.AddTranscriptSink(new NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeTwo()));

		// Assert
		Assert.Equal(Namesakes(), RegisteredOf<ISessionTranscriptSink>(services));
		Assert.Equal(6, KeysOf(services, FeatureSeams.TRANSCRIPT_SINK).Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	/// <summary>
	/// Verifies that state sources that share a simple name are all registered.
	/// </summary>
	[Fact]
	public void AddStateSource_ForTypesThatShareASimpleName_RegistersEachOfThem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(static state => state
			.AddStateSource<Alpha.Dup>()
			.AddStateSource<Beta.Dup>()
			.AddStateSource<Generic<FirstTag>>()
			.AddStateSource<Generic<SecondTag>>()
			.AddStateSource<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeOne>()
			.AddStateSource<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeTwo>());

		// Assert
		Assert.Equal(Namesakes(), RegisteredOf<IStateSource>(services));
		Assert.Equal(6, KeysOf(services, FeatureSeams.STATE_SOURCE).Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	/// <summary>
	/// Verifies that inventory sources that share a simple name are all registered.
	/// </summary>
	[Fact]
	public void AddInventorySource_ForTypesThatShareASimpleName_RegistersEachOfThem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(static state => state
			.AddInventorySource<Alpha.Dup>()
			.AddInventorySource<Beta.Dup>()
			.AddInventorySource<Generic<FirstTag>>()
			.AddInventorySource<Generic<SecondTag>>()
			.AddInventorySource<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeOne>()
			.AddInventorySource<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeTwo>());

		// Assert
		Assert.Equal(Namesakes(), RegisteredOf<IDeviceInventorySource>(services));
		Assert.Equal(6, KeysOf(services, FeatureSeams.INVENTORY_SOURCE).Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	/// <summary>
	/// Verifies that structured output parsers that share a simple name are all registered.
	/// </summary>
	[Fact]
	public void AddStructuredOutputParser_ForTypesThatShareASimpleName_RegistersEachOfThem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords()
			.AddStructuredOutputParser<Alpha.Dup>()
			.AddStructuredOutputParser<Beta.Dup>()
			.AddStructuredOutputParser<Generic<FirstTag>>()
			.AddStructuredOutputParser<Generic<SecondTag>>()
			.AddStructuredOutputParser<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeOne>()
			.AddStructuredOutputParser<NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeTwo>();

		// Assert
		Assert.Equal(Namesakes(), RegisteredOf<IStructuredOutputParser>(services));
		Assert.Equal(6, KeysOf(services, FeatureSeams.STRUCTURED_PARSER).Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	/// <summary>
	/// Verifies that capability providers that share a simple name are all registered.
	/// </summary>
	[Fact]
	public void AddCapabilityProvider_ForTypesThatShareASimpleName_RegistersEachOfThem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureCapabilities(static capabilities => capabilities
			.AddCapabilityProvider<Facility, Alpha.Provider>()
			.AddCapabilityProvider<Facility, Beta.Provider>());

		// Assert
		Assert.Equal([typeof(Alpha.Provider), typeof(Beta.Provider)], RegisteredOf<IDeviceCapabilityProvider<Facility>>(services));
		Assert.Equal(2, KeysOf(services, FeatureSeams.CAPABILITY_PROVIDER).Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	/// <summary>
	/// Verifies that removing one of two namesakes removes the registration and the record of that type only: the other one stays registered and stays in force in the catalog.
	/// </summary>
	[Fact]
	public void RemoveAuditSink_OfOneNamesake_LeavesTheOtherRegisteredAndInForce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddAuditSink<Alpha.Dup>().AddAuditSink<Beta.Dup>());
		List<string> keys = KeysOf(services, FeatureSeams.GOVERNANCE);

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.RemoveAuditSink<Alpha.Dup>());

		// Assert
		Assert.Equal([typeof(Beta.Dup)], RegisteredOf<IAuditSink>(services));
		FeatureRecord inForce = Assert.Single(FeatureLog.Find(services)!.Effective(), static record => record.Seam == FeatureSeams.GOVERNANCE);
		Assert.Equal(keys[1], inForce.Key);
	}

	/// <summary>
	/// Verifies that removing a namesake that was never added does not remove the registration or the record of the type that was.
	/// </summary>
	[Fact]
	public void RemoveAuditSink_OfANamesakeThatWasNeverAdded_LeavesTheOtherOneAlone()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddAuditSink<Alpha.Dup>());

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.RemoveAuditSink<Beta.Dup>());

		// Assert
		Assert.Equal([typeof(Alpha.Dup)], RegisteredOf<IAuditSink>(services));
		Assert.Single(FeatureLog.Find(services)!.Effective(), static record => record.Seam == FeatureSeams.GOVERNANCE);
	}

	/// <summary>
	/// Verifies that a type keeps the plain key when no other type holds its name, so the keys that people read in the catalog do not change.
	/// </summary>
	[Fact]
	public void AddAuditSink_ForTheFirstOfTwoNamesakes_KeepsThePlainKey()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddAuditSink<Alpha.Dup>().AddAuditSink<Beta.Dup>());

		// Assert
		List<string> keys = KeysOf(services, FeatureSeams.GOVERNANCE);
		Assert.Equal("audit-sink.Dup", keys[0]);
		Assert.StartsWith("audit-sink.Dup-", keys[1], StringComparison.Ordinal);
		Assert.True(FeatureNames.IsValidName(keys[1]), keys[1]);
	}

	/// <summary>
	/// Verifies that the keys of two seams do not claim each other: different types that share a simple name keep the plain key when they are on different seams, because a key is only judged within its seam.
	/// </summary>
	[Fact]
	public void Add_ForNamesakesOnDifferentSeams_KeepsThePlainKeyOnEach()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(static state => state.AddStateSource<Alpha.Dup>().AddInventorySource<Beta.Dup>());

		// Assert
		Assert.Equal(["Dup"], KeysOf(services, FeatureSeams.STATE_SOURCE));
		Assert.Equal(["Dup"], KeysOf(services, FeatureSeams.INVENTORY_SOURCE));
	}

	private static class Alpha
	{
		[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
		internal sealed class Dup : NamesakeBase
		{
		}

		[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
		internal sealed class Provider : IDeviceCapabilityProvider<Facility>
		{
			public ValueTask<Facility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<Facility?>(null);
		}
	}

	private static class Beta
	{
		[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
		internal sealed class Dup : NamesakeBase
		{
		}

		[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
		internal sealed class Provider : IDeviceCapabilityProvider<Facility>
		{
			public ValueTask<Facility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<Facility?>(null);
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only a type argument.")]
	private sealed class FirstTag;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only a type argument.")]
	private sealed class SecondTag;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only a type argument.")]
	private sealed class Facility;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class Generic<TTag> : NamesakeBase;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeOne : NamesakeBase;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class NamesakeWithALongNameThatIsCutAtTheSamePlaceAsItsNamesakeTwo : NamesakeBase;

	private abstract class NamesakeBase : IAuditSink, IApprovalHook, ICommandPolicy, INetTillerOperationFilter, ISessionTranscriptSink, IStateSource, IDeviceInventorySource, IStructuredOutputParser
	{
		public string Name => "namesake";

		public int Priority => 0;

		public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken) => ValueTask.FromResult(ApprovalDecision.Allow());

		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands) => CommandPolicyDecision.Allow();

		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) => continuation(cancellationToken);

		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
