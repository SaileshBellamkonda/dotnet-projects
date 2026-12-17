// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

using System.Text;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the small public pieces of the contract scenario sets that a consumer of the package meets before it runs a scenario: the scenario type, the capability defaults, the lookup of a scenario by its name,
/// the sample types and the flood of the transport scenarios.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContractSurfaceTests
{
	private static readonly Func<string, CancellationToken, Task> _noScenario = static (_, _) => Task.CompletedTask;

	#region ContractScenario

	/// <summary>
	/// Verifies that a scenario refuses a missing or blank name or clause and a missing body, naming the parameter.
	/// </summary>
	[Fact]
	public void ContractScenario_WithoutANameAClauseOrABody_RefusesThemNamingTheParameter()
	{
		// Arrange / Act
		ArgumentNullException nullName = Assert.Throws<ArgumentNullException>(static () => new ContractScenario<string>(null!, "clause", _noScenario));
		ArgumentException blankName = Assert.Throws<ArgumentException>(static () => new ContractScenario<string>(" ", "clause", _noScenario));
		ArgumentNullException nullClause = Assert.Throws<ArgumentNullException>(static () => new ContractScenario<string>("name", null!, _noScenario));
		ArgumentException blankClause = Assert.Throws<ArgumentException>(static () => new ContractScenario<string>("name", string.Empty, _noScenario));
		ArgumentNullException nullBody = Assert.Throws<ArgumentNullException>(static () => new ContractScenario<string>("name", "clause", null!));

		// Assert
		Assert.Equal("name", nullName.ParamName);
		Assert.Equal("name", blankName.ParamName);
		Assert.Equal("clause", nullClause.ParamName);
		Assert.Equal("clause", blankClause.ParamName);
		Assert.Equal("run", nullBody.ParamName);
	}

	/// <summary>
	/// Verifies that a scenario keeps its name and its clause, and that its text is its name.
	/// </summary>
	[Fact]
	public void ContractScenario_Built_KeepsTheNameAndTheClauseAndIsWrittenAsTheName()
	{
		// Arrange
		ContractScenario<string> scenario = new("Name_Condition_Result", "The clause that the scenario checks.", _noScenario);

		// Act
		string text = scenario.ToString();

		// Assert
		Assert.Equal("Name_Condition_Result", scenario.Name);
		Assert.Equal("The clause that the scenario checks.", scenario.Clause);
		Assert.Equal("Name_Condition_Result", text);
	}

	/// <summary>
	/// Verifies that a scenario refuses to run without a harness.
	/// </summary>
	[Fact]
	public async Task ContractScenario_RunWithoutAHarness_RefusesNamingTheParameter()
	{
		// Arrange
		ContractScenario<string> scenario = new("Name_Condition_Result", "The clause.", _noScenario);

		// Act
		ArgumentNullException refused = await Assert.ThrowsAsync<ArgumentNullException>(() => scenario.RunAsync(null!, TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("harness", refused.ParamName);
	}

	/// <summary>
	/// Verifies that a scenario that finds the contract broken fails with its own name in front of the message and keeps the violation of the body as the inner exception.
	/// </summary>
	[Fact]
	public async Task ContractScenario_RunOfABodyThatFails_PrefixesTheViolationWithTheNameOfTheScenario()
	{
		// Arrange
		ContractViolationException inner = new("the clause was broken");
		ContractScenario<string> scenario = new("Name_Condition_Result", "The clause.", (_, _) => throw inner);

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => scenario.RunAsync("harness", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("Name_Condition_Result: the clause was broken", violation.Message);
		Assert.Same(inner, violation.InnerException);
	}

	/// <summary>
	/// Verifies that a scenario that does not apply, and a cancellation, leave the scenario as they are, without the name in front.
	/// </summary>
	[Fact]
	public async Task ContractScenario_RunOfABodyThatDoesNotApplyOrIsCancelled_LeavesTheExceptionAsItIs()
	{
		// Arrange
		ContractNotApplicableException notApplicable = new("no second channel");
		OperationCanceledException cancelled = new();
		ContractScenario<string> notApplicableScenario = new("Name_Condition_Result", "The clause.", (_, _) => throw notApplicable);
		ContractScenario<string> cancelledScenario = new("Name_Condition_Result", "The clause.", (_, _) => throw cancelled);

		// Act
		ContractNotApplicableException sameReason = await Assert.ThrowsAsync<ContractNotApplicableException>(() => notApplicableScenario.RunAsync("harness", TestContext.Current.CancellationToken));
		OperationCanceledException sameCancellation = await Assert.ThrowsAsync<OperationCanceledException>(() => cancelledScenario.RunAsync("harness", TestContext.Current.CancellationToken));

		// Assert
		Assert.Same(notApplicable, sameReason);
		Assert.Same(cancelled, sameCancellation);
	}

	#endregion

	#region Find

	/// <summary>
	/// Verifies that the lookup of a scenario by name, of every set, refuses a name that no scenario of the set has and names it in the message.
	/// </summary>
	[Fact]
	public void Find_OfEverySet_RefusesAnUnknownNameAndNamesIt()
	{
		// Arrange
		(string Set, Func<string, object> Find)[] sets =
		[
			("approval hook", ApprovalHookContractScenarios.Find),
			("audit sink", AuditSinkContractScenarios.Find),
			("command policy", CommandPolicyContractScenarios.Find),
			("device capability provider", DeviceCapabilityProviderContractScenarios.Find<object>),
			("device credential provider", DeviceCredentialProviderContractScenarios.Find),
			("device inventory source", DeviceInventorySourceContractScenarios.Find),
			("driver", DriverContractScenarios.Find),
			("feature verb", FeatureVerbContractScenarios.Find),
			("lease coordinator", LeaseCoordinatorContractScenarios.Find),
			("lease store", LeaseStoreContractScenarios.Find),
			("secret decoder", SecretDecoderContractScenarios.Find),
			("state source", StateSourceContractScenarios.Find),
			("structured output parser", StructuredOutputParserContractScenarios.Find),
			("template source", TemplateSourceContractScenarios.Find),
			("transcript sink", SessionTranscriptSinkContractScenarios.Find),
			("transport", TransportContractScenarios.Find),
		];

		// Act
		string[] unnamed =
		[
			.. sets.Where(static set => !Assert.Throws<ArgumentException>(() => set.Find("no such scenario")).Message.Contains("no such scenario", StringComparison.Ordinal)).Select(static set => set.Set),
		];

		// Assert
		Assert.Empty(unnamed);
	}

	/// <summary>
	/// Verifies that the lookup of a scenario by name, of every set, refuses a missing or blank name.
	/// </summary>
	[Fact]
	public void Find_OfEverySet_RefusesAMissingOrABlankName()
	{
		// Arrange
		Func<string, object>[] finds =
		[
			ApprovalHookContractScenarios.Find,
			AuditSinkContractScenarios.Find,
			CommandPolicyContractScenarios.Find,
			DeviceCapabilityProviderContractScenarios.Find<object>,
			DeviceCredentialProviderContractScenarios.Find,
			DeviceInventorySourceContractScenarios.Find,
			DriverContractScenarios.Find,
			FeatureVerbContractScenarios.Find,
			LeaseCoordinatorContractScenarios.Find,
			LeaseStoreContractScenarios.Find,
			SecretDecoderContractScenarios.Find,
			StateSourceContractScenarios.Find,
			StructuredOutputParserContractScenarios.Find,
			TemplateSourceContractScenarios.Find,
			SessionTranscriptSinkContractScenarios.Find,
			TransportContractScenarios.Find,
		];

		// Act
		int refused = finds.Count(static find => Throws(() => find(null!)) && Throws(() => find(string.Empty)) && Throws(() => find("  ")));

		// Assert
		Assert.Equal(finds.Length, refused);
	}

	#endregion

	#region Capability defaults

	/// <summary>
	/// Verifies the defaults of the transport capabilities: a flipped default only turns scenarios into skips, so the defaults are pinned here.
	/// </summary>
	[Fact]
	public void TransportContractCapabilities_Default_DeclaresEveryBehaviourExceptTheCarriageReturnLineEnd()
	{
		// Arrange / Act
		TransportContractCapabilities capabilities = new();

		// Assert
		Assert.True(capabilities.WaitsInRealTime);
		Assert.True(capabilities.SupportsBinaryInput);
		Assert.True(capabilities.BoundsBufferedOutput);
		Assert.True(capabilities.IsAbortable);
		Assert.True(capabilities.SupportsStalledPeer);
		Assert.True(capabilities.SupportsConcurrentUse);
		Assert.False(capabilities.EndsLinesWithCarriageReturn);
		Assert.Equal(TimeSpan.FromSeconds(5), capabilities.CloseBound);
		Assert.True(capabilities.IsWriteAfterCloseFailure(new ObjectDisposedException("transport")));
		Assert.True(capabilities.IsWriteAfterCloseFailure(new DeviceConnectionException("closed")));
		Assert.False(capabilities.IsWriteAfterCloseFailure(new InvalidOperationException("other")));
		Assert.Null(new TransportContractOptions().MaxBufferedChars);
	}

	/// <summary>
	/// Verifies the defaults of the capabilities of the lease sets and of the capability provider set.
	/// </summary>
	[Fact]
	public void LeaseAndProviderCapabilities_Default_DeclareTheBehaviourOfAShardLeaseThatExpiresInRealTime()
	{
		// Arrange / Act
		LeaseStoreContractCapabilities store = new();
		LeaseCoordinatorContractCapabilities coordinator = new();
		DeviceCapabilityProviderContractCapabilities provider = new();

		// Assert
		Assert.True(store.IsSharedAcrossProcesses);
		Assert.True(store.ExpiresInRealTime);
		Assert.True(coordinator.HonoursTtl);
		Assert.True(coordinator.HonoursFailurePolicy);
		Assert.True(coordinator.CanLoseLease);
		Assert.True(coordinator.IsSharedAcrossProcesses);
		Assert.True(coordinator.WaitsInRealTime);
		Assert.True(provider.ReturnsTheSameFacilityPerLease);
		Assert.False(provider.ObservesCancellation);
	}

	/// <summary>
	/// Verifies the defaults of the capabilities of the sink sets, the governance sets and the source sets.
	/// </summary>
	[Fact]
	public void SinkGovernanceAndSourceCapabilities_Default_DeclareOrderAndPerCallDecisionsButNoFailure()
	{
		// Arrange / Act
		SessionTranscriptSinkContractCapabilities transcript = new();
		AuditSinkContractCapabilities audit = new();
		ApprovalHookContractCapabilities approval = new();
		CommandPolicyContractCapabilities policy = new();
		DeviceInventorySourceContractCapabilities inventory = new();
		SecretDecoderContractCapabilities decoder = new();
		TemplateSourceContractCapabilities templates = new();

		// Assert
		Assert.True(transcript.KeepsOrder);
		Assert.False(transcript.IsBounded);
		Assert.False(transcript.CanFailStore);
		Assert.True(audit.KeepsOrder);
		Assert.False(audit.IsBounded);
		Assert.True(approval.DecidesPerRequest);
		Assert.Equal(TimeSpan.FromSeconds(30), approval.AnswerBound);
		Assert.True(policy.JudgesEachCommandOnItsOwn);
		Assert.True(policy.DecidesPerCall);
		Assert.False(inventory.CanFail);
		Assert.False(decoder.CanFail);
		Assert.False(templates.CanBeEmpty);
	}

	/// <summary>
	/// Verifies the defaults of the driver capabilities, which a harness must state for templates and file transfer, and of the samples of the driver set.
	/// </summary>
	[Fact]
	public void DriverCapabilitiesAndSamples_Default_DeclareASpecificDriverWithoutExtensionsAndASessionOverSsh()
	{
		// Arrange / Act
		DriverContractCapabilities capabilities = new() { HasTemplates = true, HasFileTransfer = false };
		DriverPromptSample prompt = new() { Text = "router#" };
		DriverSetupSample setup = new() { DeviceType = "acme_os", Command = "show version", OpenDevice = static _ => throw new NotSupportedException() };

		// Assert
		Assert.False(capabilities.IsGeneric);
		Assert.Empty(capabilities.ExtensionKeys);
		Assert.True(capabilities.HasTemplates);
		Assert.False(capabilities.HasFileTransfer);
		Assert.True(prompt.IsPrompt);
		Assert.Null(prompt.Mode);
		Assert.Same(ContractProtocols.SshLike, setup.Protocol);
		Assert.False(setup.HasConfigMode);
		Assert.Equal("login-p4ssword", setup.Password);
		Assert.Equal("s3cret", setup.PrivilegedModeSecret);
		Assert.Equal(new DriverSetupBudget(), setup.Budget);
	}

	/// <summary>
	/// Verifies that a set of verbs of a seam states only what it is given: every optional part is missing until the set says so.
	/// </summary>
	[Fact]
	public void FeatureVerbSet_WithOnlyTheRequiredMembers_HasNoOptionalPart()
	{
		// Arrange / Act
		FeatureVerbSet set = new() { Seam = "governance", Scope = FeatureScope.Domain, Keys = ["first", "second"] };

		// Assert
		Assert.Null(set.Use);
		Assert.Null(set.Add);
		Assert.Null(set.Remove);
		Assert.Null(set.Update);
		Assert.Null(set.AddOverload);
		Assert.Null(set.Owner);
		Assert.Null(set.Owns);
		Assert.Null(set.Configure);
		Assert.Null(set.LogBlock);
		Assert.Null(set.LogEventIds);
	}

	#endregion

	#region Samples

	/// <summary>
	/// Verifies that the known credentials of a device keep the target and the credentials they were given and compare by value.
	/// </summary>
	[Fact]
	public void KnownDeviceCredentials_Built_KeepsTheTargetAndTheCredentialsAndComparesByValue()
	{
		// Arrange
		DeviceTarget target = new("router.example.com", 22, "cisco_ios");
		DeviceCredentials credentials = new("netops", "p4ssword");

		// Act
		KnownDeviceCredentials known = new(target, credentials);

		// Assert
		Assert.Same(target, known.Target);
		Assert.Same(credentials, known.Credentials);
		Assert.Equal(new KnownDeviceCredentials(target, credentials), known);
	}

	/// <summary>
	/// Verifies that a known secret is written as a fixed text, so that a failure message never carries the reference or the value.
	/// </summary>
	[Fact]
	public void KnownSecret_WrittenAsText_HidesTheReferenceAndTheValue()
	{
		// Arrange
		KnownSecret secret = new("vault:db/password", "hunter2-correct-horse");

		// Act
		string text = secret.ToString();

		// Assert
		Assert.Equal("KnownSecret { redacted }", text);
		Assert.DoesNotContain("vault", text, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the sample of a structured parser call keeps the call and has no host name or template name unless it is given one.
	/// </summary>
	[Fact]
	public void StructuredParserContractSample_WithTheCallOnly_HasNoHostnameAndNoTemplateName()
	{
		// Arrange / Act
		StructuredParserContractSample sample = new("linux", "uname -a", "Linux router 6.6");

		// Assert
		Assert.Equal("linux", sample.Platform);
		Assert.Equal("uname -a", sample.Command);
		Assert.Equal("Linux router 6.6", sample.RawOutput);
		Assert.Null(sample.Hostname);
		Assert.Null(sample.TemplateName);
	}

	#endregion

	#region Flood

	/// <summary>
	/// Verifies that the flood of the transport scenarios cuts a count of units into packets of at most the size it was given, the last one shorter, and sends nothing for a count of nothing.
	/// </summary>
	/// <param name="count">The number of units.</param>
	/// <param name="expectedPacketLengths">The lengths of the packets, separated by commas.</param>
	[Theory]
	[InlineData(0L, "")]
	[InlineData(1L, "2")]
	[InlineData(2L, "4")]
	[InlineData(5L, "4,4,2")]
	[InlineData(6L, "4,4,4")]
	public void Packets_OfACountOfUnits_AreCutToTheSizeOfAPacketTheLastOneShorter(long count, string expectedPacketLengths)
	{
		// Arrange / Act
		byte[][] packets = [.. TransportContractFlood.Packets("ab", count, 5)];

		// Assert
		Assert.Equal(expectedPacketLengths, string.Join(',', packets.Select(static packet => packet.Length)));
		Assert.All(packets, static packet => Assert.Equal("ab", Encoding.ASCII.GetString(packet, 0, 2)));
	}

	/// <summary>
	/// Verifies that the flood refuses a missing or empty unit, a unit that is not ASCII, a negative count and a packet that cannot hold one unit, before it sends anything.
	/// </summary>
	[Fact]
	public void Packets_WithAnInvalidArgument_RefusesItNamingTheParameter()
	{
		// Arrange / Act
		ArgumentNullException nullUnit = Assert.Throws<ArgumentNullException>(static () => TransportContractFlood.Packets(null!, 1, 4));
		ArgumentException emptyUnit = Assert.Throws<ArgumentException>(static () => TransportContractFlood.Packets(string.Empty, 1, 4));
		ArgumentException notAscii = Assert.Throws<ArgumentException>(static () => TransportContractFlood.Packets("café", 1, 16));
		ArgumentOutOfRangeException negative = Assert.Throws<ArgumentOutOfRangeException>(static () => TransportContractFlood.Packets("ab", -1, 4));
		ArgumentOutOfRangeException tooSmall = Assert.Throws<ArgumentOutOfRangeException>(static () => TransportContractFlood.Packets("abcd", 1, 3));

		// Assert
		Assert.Equal("unit", nullUnit.ParamName);
		Assert.Equal("unit", emptyUnit.ParamName);
		Assert.Equal("unit", notAscii.ParamName);
		Assert.Equal("count", negative.ParamName);
		Assert.Equal("maxPacketBytes", tooSmall.ParamName);
	}

	#endregion

	private static bool Throws(Action action)
	{
		ArgumentException? refused = Record.Exception(action) as ArgumentException;
		return refused is not null;
	}
}
