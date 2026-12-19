// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

/// <content>The verbs of the gate (<c>AddSessionWriteGate</c> and <c>RemoveSessionWriteGate</c>), the feature-verb contract run against them, and the composition of several gates into the one a session is given.</content>
public sealed partial class SessionWriteGateTests
{
	private const string EVERY_DOMAIN_TEXT = "The call belongs to the whole container, so it applies to every credential domain, not only to the one of this builder.";

	private static string KeyOf(string typeName) => "session-write-gate." + typeName;

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	#region The verbs

	/// <summary>
	/// Verifies that the verb records an addition on the governance seam with the container scope, under the owner of the core, with the key of the kind and the type, and writes no finding; as a type and as an instance.
	/// </summary>
	/// <param name="asInstance">Whether the gate is added as an instance.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddSessionWriteGate_OnTheDefaultBuilder_RecordsTheContainerScope(bool asInstance)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(governance => _ = asInstance ? governance.AddSessionWriteGate(new FirstGate()) : governance.AddSessionWriteGate<FirstGate>());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureRecord record = Assert.Single(catalog.History);
		Assert.Equal(new FeatureRecord(FeatureSeams.GOVERNANCE, KeyOf(nameof(FirstGate)), FeatureAction.Added, FeatureScope.Container, null, FeatureOwners.CORE), record);
		Assert.Empty(catalog.Findings);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ISessionWriteGate));
	}

	/// <summary>
	/// Verifies that adding the same type again, with either overload, registers nothing and records nothing again.
	/// </summary>
	[Fact]
	public void AddSessionWriteGate_ForTheSameTypeTwice_RegistersAndRecordsOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddSessionWriteGate<FirstGate>().AddSessionWriteGate<FirstGate>().AddSessionWriteGate(new FirstGate()));
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ISessionWriteGate));
		Assert.Single(catalog.History);
	}

	/// <summary>
	/// Verifies that the verb called from the builder of a credential domain registers for the whole container and is information that it applies to every domain, never a problem.
	/// </summary>
	[Fact]
	public void AddSessionWriteGate_OnAKeyedBuilder_IsInformationThatItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddSessionWriteGate<FirstGate>());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, KeyOf(nameof(FirstGate)), "lab", FeatureSeverity.Information, EVERY_DOMAIN_TEXT, FeatureOwners.CORE), finding);
		Assert.Equal(FeatureScope.Container, Assert.Single(catalog.Effective).Scope);
		Assert.True(catalog.Has(FeatureSeams.GOVERNANCE, KeyOf(nameof(FirstGate)), null));
	}

	/// <summary>
	/// Verifies that removing a gate removes every registration of its type, whoever made it and as a type or as an instance, records the removal, and leaves the other gates in their order.
	/// </summary>
	/// <param name="asInstance">Whether the gate is removed by an instance of its type.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RemoveSessionWriteGate_OfARegisteredGate_RemovesItAndKeepsTheOthers(bool asInstance)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddSessionWriteGate<FirstGate>().AddSessionWriteGate<SecondGate>().AddSessionWriteGate<ThirdGate>());
		_ = services.AddSingleton<ISessionWriteGate>(new FirstGate());

		// Act
		_ = builder.ConfigureGovernance(governance => _ = asInstance ? governance.RemoveSessionWriteGate(new FirstGate()) : governance.RemoveSessionWriteGate<FirstGate>());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([typeof(SecondGate), typeof(ThirdGate)], services.Where(static descriptor => descriptor.ServiceType == typeof(ISessionWriteGate)).Select(static descriptor => descriptor.ImplementationType));
		Assert.False(catalog.Has(FeatureSeams.GOVERNANCE, KeyOf(nameof(FirstGate)), null));
		Assert.True(catalog.Has(FeatureSeams.GOVERNANCE, KeyOf(nameof(SecondGate)), null));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that removing a gate that is not there is information and not a problem, with either overload.
	/// </summary>
	/// <param name="asInstance">Whether the gate is removed by an instance of its type.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RemoveSessionWriteGate_OfAnAbsentGate_IsInformationNotAProblem(bool asInstance)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(governance => _ = asInstance ? governance.RemoveSessionWriteGate(new FirstGate()) : governance.RemoveSessionWriteGate<FirstGate>());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(KeyOf(nameof(FirstGate)), finding.Key);
		Assert.Empty(catalog.Effective);
	}

	/// <summary>
	/// Verifies the argument checks of the four verbs.
	/// </summary>
	[Fact]
	public void TheVerbs_RejectNullArguments()
	{
		// Arrange
		IGovernanceBuilder? captured = null;
		_ = new ServiceCollection().AddNetTillerWithoutDefaultRecords().ConfigureGovernance(builder => captured = builder);

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.AddSessionWriteGate<FirstGate>(null!));
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.AddSessionWriteGate(null!, new FirstGate()));
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.AddSessionWriteGate(captured!, null!));
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.RemoveSessionWriteGate<FirstGate>(null!));
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.RemoveSessionWriteGate(null!, new FirstGate()));
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.RemoveSessionWriteGate(captured!, null!));
	}

	#endregion

	#region The feature-verb contract

	/// <summary>
	/// Verifies, with the contract scenarios of the feature verbs, that adding the same gate twice changes nothing the second time.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task SessionWriteGateVerbs_AddingTheSameGateTwice_ChangesNothingTheSecondTime() => RunScenarioAsync("Add_TheSameItemTwice_ChangesNothingTheSecondTime");

	/// <summary>
	/// Verifies, with the contract scenarios of the feature verbs, that removing a gate that is not there is information, not a problem.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task SessionWriteGateVerbs_RemovingAnAbsentGate_RecordsInformationNotAProblem() => RunScenarioAsync("Remove_OfAnAbsentItem_RecordsInformationNotAProblem");

	/// <summary>
	/// Verifies, with the contract scenarios of the feature verbs, that the verbs called from a keyed builder are information that they apply to every domain.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task SessionWriteGateVerbs_FromAKeyedBuilder_RecordInformation() => RunScenarioAsync("ContainerVerb_FromAKeyedBuilder_RecordsInformation");

	private static Task RunScenarioAsync(string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(new GateVerbHarness(), Ct);

	private sealed class GateVerbHarness : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Keys = [KeyOf(nameof(FirstGate)), KeyOf(nameof(SecondGate))],
				Add = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = key.EndsWith(nameof(FirstGate), StringComparison.Ordinal) ? governance.AddSessionWriteGate<FirstGate>() : governance.AddSessionWriteGate<SecondGate>()),
				Remove = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = key.EndsWith(nameof(FirstGate), StringComparison.Ordinal) ? governance.RemoveSessionWriteGate<FirstGate>() : governance.RemoveSessionWriteGate<SecondGate>()),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTillerWithoutDefaultRecords(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services) => CatalogOf(services);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstGate : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondGate : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class ThirdGate : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	#endregion

	#region The composition of the registered gates

	private static WriteGateRequest Request(string text = "show clock") =>
		new() { Writes = [new GatedWrite { Kind = WriteKind.Command, Text = text }], DeviceType = "cisco_ios" };

	private static ISessionWriteGate? Compose(params IReadOnlyList<ISessionWriteGate> gates)
	{
		ServiceCollection services = new();
		foreach (ISessionWriteGate gate in gates)
		{
			_ = services.AddSingleton(gate);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return GovernanceServices.ComposeWriteGate(provider);
	}

	/// <summary>
	/// Verifies that a container with no gate gives the sessions none, so that an unregistered gate costs a session one null check.
	/// </summary>
	[Fact]
	public void ComposeWriteGate_WithNoGate_GivesNone() => Assert.Null(Compose());

	/// <summary>
	/// Verifies that a container with one gate gives the sessions that gate itself, with no wrapper.
	/// </summary>
	[Fact]
	public void ComposeWriteGate_WithOneGate_GivesThatGate()
	{
		// Arrange
		RecordingGate only = new();

		// Act
		ISessionWriteGate? composed = Compose(only);

		// Assert
		Assert.Same(only, composed);
	}

	/// <summary>
	/// Verifies that several gates are asked in registration order, that all must allow, and that an allowed request answers with the default allowance.
	/// </summary>
	[Fact]
	public async Task TheCompositionOfSeveralGates_AsksThemInOrderAndAllowsWhenAllAllow()
	{
		// Arrange
		List<string> order = [];
		RecordingGate first = new((_, _) => { order.Add("first"); return ValueTask.FromResult(CommandPolicyDecision.Allow("first.allowed")); });
		RecordingGate second = new((_, _) => { order.Add("second"); return ValueTask.FromResult(CommandPolicyDecision.Allow("second.allowed")); });
		ISessionWriteGate? composed = Compose(first, second);

		// Act
		CommandPolicyDecision decision = await composed!.EvaluateAsync(Request(), Ct);

		// Assert
		Assert.IsType<CompositeSessionWriteGate>(composed);
		Assert.Equal(["first", "second"], order);
		Assert.True(decision.Allowed);
		Assert.Equal(CommandPolicyDecision.ALLOWED_CODE, decision.ReasonCode);
	}

	/// <summary>
	/// Verifies that the first denial wins and stops the chain: the gates after it are not asked, and the answer is its decision.
	/// </summary>
	[Fact]
	public async Task TheCompositionOfSeveralGates_StopsAtTheFirstDenial()
	{
		// Arrange
		RecordingGate first = new();
		RecordingGate second = RecordingGate.Denying("second.denied");
		RecordingGate third = RecordingGate.Denying("third.denied");
		ISessionWriteGate? composed = Compose(first, second, third);

		// Act
		CommandPolicyDecision decision = await composed!.EvaluateAsync(Request(), Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal("second.denied", decision.ReasonCode);
		Assert.Single(first.Requests);
		Assert.Single(second.Requests);
		Assert.Empty(third.Requests);
	}

	/// <summary>
	/// Verifies that in a composition a gate that throws, or answers nothing, denies with <c>gate.failed</c> and the gates after it are not asked.
	/// </summary>
	/// <param name="throws">Whether the gate throws; otherwise it answers <see langword="null"/>.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TheCompositionOfSeveralGates_ADenyingFailure_StopsTheChain(bool throws)
	{
		// Arrange
		RecordingGate failing = new((_, _) => throws ? throw new InvalidOperationException("quotes the command") : ValueTask.FromResult<CommandPolicyDecision>(null!));
		RecordingGate after = new();
		ISessionWriteGate? composed = Compose(new RecordingGate(), failing, after);

		// Act
		CommandPolicyDecision decision = await composed!.EvaluateAsync(Request(), Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(SessionWriteGates.FAILED_CODE, decision.ReasonCode);
		Assert.Empty(after.Requests);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller passes through the composition as a cancellation, while a gate that cancels itself denies.
	/// </summary>
	[Fact]
	public async Task TheCompositionOfSeveralGates_PassesOnTheCancellationOfTheCaller()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		RecordingGate canceling = new(
			async (_, token) =>
			{
				await cancel.CancelAsync();
				token.ThrowIfCancellationRequested();
				return CommandPolicyDecision.Allow();
			});
		ISessionWriteGate? composed = Compose(new RecordingGate(), canceling);

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await composed!.EvaluateAsync(Request(), cancel.Token));
	}

	/// <summary>
	/// Verifies the argument checks of the composition and of the helpers it is built from.
	/// </summary>
	[Fact]
	public async Task TheCompositionAndItsHelpers_RejectNullArguments()
	{
		// Arrange
		CompositeSessionWriteGate composed = new([new RecordingGate()]);

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => new CompositeSessionWriteGate(null!));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await composed.EvaluateAsync(null!, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await SessionWriteGates.AskAsync(null!, Request(), Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await SessionWriteGates.AskAsync(new RecordingGate(), null!, Ct));
		Assert.Throws<ArgumentNullException>(() => SessionWriteGates.Refusal(null!, earlierLinesWritten: false));
		Assert.Throws<ArgumentNullException>(() => GovernanceServices.ComposeWriteGate(null!));
	}

	#endregion

	#region The types of the contract

	/// <summary>
	/// Verifies that the text of a write is not in what a <see cref="GatedWrite"/> prints, because it can hold a secret.
	/// </summary>
	[Fact]
	public void GatedWrite_ToString_NeverPrintsTheText()
	{
		// Arrange
		GatedWrite write = new() { Kind = WriteKind.ConfigLine, Text = "enable secret hunter2" };

		// Act
		string text = write.ToString();

		// Assert
		Assert.Equal("GatedWrite { ConfigLine }", text);
		Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the numeric values of the kinds are fixed, because a gate may store or compare them.
	/// </summary>
	[Fact]
	public void WriteKind_HasTheFixedValues()
	{
		// Act and Assert
		Assert.Equal(
			[(WriteKind.Command, 0), (WriteKind.ConfigLine, 1), (WriteKind.ConfigModeCommand, 2), (WriteKind.Commit, 3), (WriteKind.Raw, 4), (WriteKind.Save, 5), (WriteKind.FileTransfer, 6), (WriteKind.Operation, 7)],
			Enum.GetValues<WriteKind>().Select(static kind => (kind, (int)kind)));
	}

	/// <summary>
	/// Verifies that the refusal of a write is fixed text with the reason code and nothing else, in both forms.
	/// </summary>
	/// <param name="earlierLinesWritten">Whether lines of the same send were already written.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Refusal_IsFixedTextWithTheReasonCodeOnly(bool earlierLinesWritten)
	{
		// Arrange
		CommandPolicyDecision denial = CommandPolicyDecision.Deny("change-window.closed");

		// Act
		DeviceUnsupportedException refusal = SessionWriteGates.Refusal(denial, earlierLinesWritten);

		// Assert
		Assert.Contains("reason code: change-window.closed", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(earlierLinesWritten, refusal.Message.Contains("partly applied", StringComparison.Ordinal));
		Assert.Equal(NetTillerFailureKind.Unsupported, refusal.FailureKind);
	}

	#endregion
}
