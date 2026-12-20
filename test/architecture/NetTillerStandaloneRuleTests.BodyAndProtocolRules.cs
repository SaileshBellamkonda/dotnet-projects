// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class NetTillerStandaloneRuleTests
{
	/// <summary>
	/// Negative control for rule (i): a body that references the core, the profiles package, a step layer or a protocol package, directly, through a helper or through a central injection is flagged, a body of a protocol pack
	/// (its contracts and its bodies, which may not reach the core, the protocol package of the pack or a step layer) included, while the step and activity layers that do reference the core and the profiles package, the
	/// step layer and the activity layer of a protocol pack (governed by rule (g) for the protocol package they are paired with) and bodies that reach nothing of the kind, the engine and the foundation included, are not.
	/// </summary>
	[Fact]
	public void BodyReachRule_ShouldFlagABodyThatReachesTheCoreOrTheProfilesAndAcceptTheStepLayers()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Node("NetTiller.Governance.Workflow.Abstractions", "NetTiller.Governance"),
			Node("NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Abstractions", "NetTiller.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			Node("NetTiller.Management.State.DTFx", "NetTiller.Helper"),
			Node("NetTiller.Protocol.NetConf.Workflow", "NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Core"),
			Node("NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Workflow.Steps"),
			Node("NetTiller.Protocol.NetConf.DTFx", "NetTiller.Protocol.NetConf.DTFx.Abstractions"),
			Node("NetTiller.Protocol.NetConf.DTFx.Abstractions", "NetTiller.Protocol.NetConf"),
			Node("NetTiller.Workflow", "NetTiller.Workflow.Abstractions"),
			Node("NetTiller.Workflow.Abstractions", PROFILES_PROJECT_NAME),
			Node("NetTiller.Helper", "NetTiller.Core"),
			Node("NetTiller.Governance", "NetTiller.Core"),
			Node("NetTiller.Protocol.NetConf", "NetTiller.Core"),
			Node("NetTiller.Workflow.Steps", "NetTiller.Core"),
			Node(PROFILES_PROJECT_NAME, "NetTiller.Core"),
			Node("NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node("NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Abstractions", "Workflow"),
			Node("NetTiller.Governance.Workflow.Abstractions", "NetTiller.Workflow.Abstractions", "Workflow", "Utils"),
			Node("NetTiller.Governance.Workflow.Steps", "NetTiller.Governance.Workflow.Abstractions", "NetTiller.Governance", "NetTiller.Workflow.Steps", "NetTiller.Core", "Workflow"),
			Node("NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.NetConf", "NetTiller.DTFx.Activities", "DTFx.Core"),
			Node("NetTiller.Protocol.NetConf.DTFx.Abstractions", "DTFx.Core"),
			Node("NetTiller.Protocol.NetConf.Workflow", "NetTiller.Protocol.NetConf.Workflow.Abstractions", "Workflow"),
			Node("NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Workflow.Abstractions", "Workflow"),
			Node(
				"NetTiller.Protocol.NetConf.Workflow.Steps",
				"NetTiller.Protocol.NetConf",
				"NetTiller.Protocol.NetConf.Workflow.Abstractions",
				"NetTiller.Protocol.NetConf.Workflow",
				"NetTiller.Workflow.Steps",
				"NetTiller.Workflow.Abstractions",
				"NetTiller.Core",
				"Workflow"),
			Node("NetTiller.Workflow", "NetTiller.Workflow.Abstractions", "Workflow"),
			Node("NetTiller.Workflow.Abstractions", "Workflow"),
			Node("NetTiller.Workflow.Steps", "NetTiller.Workflow.Abstractions", "NetTiller.Core", PROFILES_PROJECT_NAME),
			Node("NetTiller.DTFx", "NetTiller.DTFx.Abstractions", "DTFx.Core"),
			Node("NetTiller.DTFx.Abstractions", "DTFx.Core"),
			Node("NetTiller.DTFx.Activities", "NetTiller.DTFx.Abstractions", "NetTiller.Core", PROFILES_PROJECT_NAME),
			Node("ServiceNow.Workflow", "NetTiller.Core"),
			Node("NetTiller.Governance", "NetTiller.Core"),
			Node("NetTiller.Protocol.NetConf", "NetTiller.Core"),
			Node(PROFILES_PROJECT_NAME, "NetTiller.Core"),
			Node("NetTiller.Core"),
			Node("DTFx.Core"),
			Node("Utils"),
			Node("Workflow"));
		CentralReferences injected = CentralReferences.Unconditional([PROFILES_PROJECT_NAME], []);
		ProjectReferenceGraph untouched = GraphOf(Node("NetTiller.DTFx.Abstractions"), Node(PROFILES_PROJECT_NAME, "NetTiller.Core"), Node("NetTiller.Core"));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindBodyReaches(dirty, CentralReferences.None);
		List<string> accepted = NetTillerStandaloneRules.FindBodyReaches(clean, CentralReferences.None);
		List<string> central = NetTillerStandaloneRules.FindBodyReaches(untouched, injected);

		// Assert
		AssertLines(
			[
				"NetTiller.Governance.Workflow reaches NetTiller.Core",
				"NetTiller.Governance.Workflow reaches NetTiller.Governance",
				"NetTiller.Governance.Workflow reaches NetTiller.Protocol.NetConf",
				"NetTiller.Governance.Workflow reaches NetTiller.Workflow.Steps",
				"NetTiller.Governance.Workflow.Abstractions reaches NetTiller.Core",
				"NetTiller.Governance.Workflow.Abstractions reaches NetTiller.Governance",
				"NetTiller.Management.State.DTFx reaches NetTiller.Core",
				"NetTiller.Management.State.DTFx reaches NetTiller.Helper",
				"NetTiller.Protocol.NetConf.DTFx reaches NetTiller.Core",
				"NetTiller.Protocol.NetConf.DTFx reaches NetTiller.Protocol.NetConf",
				"NetTiller.Protocol.NetConf.DTFx.Abstractions reaches NetTiller.Core",
				"NetTiller.Protocol.NetConf.DTFx.Abstractions reaches NetTiller.Protocol.NetConf",
				"NetTiller.Protocol.NetConf.Workflow reaches NetTiller.Core",
				"NetTiller.Protocol.NetConf.Workflow reaches NetTiller.Workflow.Steps",
				"NetTiller.Protocol.NetConf.Workflow.Abstractions reaches NetTiller.Core",
				"NetTiller.Protocol.NetConf.Workflow.Abstractions reaches NetTiller.Workflow.Steps",
				"NetTiller.Workflow reaches NetTiller.Core",
				$"NetTiller.Workflow reaches {PROFILES_PROJECT_NAME}",
				"NetTiller.Workflow.Abstractions reaches NetTiller.Core",
				$"NetTiller.Workflow.Abstractions reaches {PROFILES_PROJECT_NAME}",
			],
			violations);
		Assert.Empty(accepted);
		Assert.Equal(["NetTiller.DTFx.Abstractions reaches NetTiller.Core", $"NetTiller.DTFx.Abstractions reaches {PROFILES_PROJECT_NAME}"], central);
	}

	/// <summary>
	/// Positive and negative control for the RESTCONF pack under the protocol rules: the package is a protocol package and its engine twins are not, its step and activity layers may reference it and no other protocol package,
	/// its contracts may not reference it, are bodies and may not reach the core, and neither it nor another protocol package may reach the other.
	/// </summary>
	[Fact]
	public void RestConfPack_ShouldBeJudgedLikeAnyProtocolPack()
	{
		// Arrange
		const string NETCONF = "NetTiller.Protocol.NetConf";
		const string RESTCONF = "NetTiller.Protocol.RestConf";
		string[] contracts = [$"{RESTCONF}.Workflow.Abstractions", $"{RESTCONF}.DTFx.Abstractions"];
		string[] layers = [$"{RESTCONF}.Workflow.Steps", $"{RESTCONF}.DTFx.Activities"];
		ProjectReferenceGraph dirty = GraphOf(
			Node(layers[0], RESTCONF, SSH_PROTOCOL_NAME),
			Node(layers[1], NETCONF),
			Node(contracts[0], RESTCONF),
			Node(contracts[1], "NetTiller.Core"),
			Node(RESTCONF, "NetTiller.Core", SSH_PROTOCOL_NAME),
			Node(NETCONF, "NetTiller.Core", RESTCONF),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"),
			Node("NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node(layers[0], RESTCONF, contracts[0], "NetTiller.Workflow.Steps", "NetTiller.Core"),
			Node(layers[1], RESTCONF, contracts[1], "NetTiller.DTFx.Activities", "NetTiller.Core"),
			Node(contracts[0], "NetTiller.Workflow.Abstractions"),
			Node(contracts[1], "DTFx.Core"),
			Node(RESTCONF, "NetTiller.Core"),
			Node("NetTiller.Workflow.Abstractions"),
			Node("NetTiller.Workflow.Steps", "NetTiller.Core"),
			Node("NetTiller.DTFx.Activities", "NetTiller.Core"),
			Node("DTFx.Core"),
			Node("NetTiller.Core"));

		// Act
		List<string> referrers = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(dirty);
		List<string> reaches = NetTillerStandaloneRules.FindProtocolPackageReaches(dirty, dirty.Projects.Where(static project => NetTillerStandaloneRules.IsProtocolProject(project.Name)), CentralReferences.None);
		List<string> bodies = NetTillerStandaloneRules.FindBodyReaches(dirty, CentralReferences.None);
		List<string> acceptedReferrers = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(clean);
		List<string> acceptedReaches = NetTillerStandaloneRules.FindProtocolPackageReaches(clean, clean.Projects.Where(static project => NetTillerStandaloneRules.IsProtocolProject(project.Name)), CentralReferences.None);
		List<string> acceptedBodies = NetTillerStandaloneRules.FindBodyReaches(clean, CentralReferences.None);

		// Assert
		Assert.True(NetTillerStandaloneRules.IsProtocolProject(RESTCONF));
		Assert.All(contracts.Concat(layers), static twin => Assert.False(NetTillerStandaloneRules.IsProtocolProject(twin)));
		Assert.All(layers, static layer => Assert.True(NetTillerStandaloneRules.IsProtocolPackSatellite(layer)));
		Assert.All(contracts, static contract => Assert.True(NetTillerStandaloneRules.IsBodyProject(contract)));
		Assert.Contains($"{layers[0]} references {SSH_PROTOCOL_NAME}", referrers);
		Assert.Contains($"{layers[1]} references {NETCONF}", referrers);
		Assert.Contains($"{contracts[0]} references {RESTCONF}", referrers);
		Assert.DoesNotContain($"{layers[0]} references {RESTCONF}", referrers);
		Assert.Contains($"{RESTCONF} reaches {SSH_PROTOCOL_NAME}", reaches);
		Assert.Contains($"{NETCONF} reaches {RESTCONF}", reaches);
		Assert.Contains($"{contracts[1]} reaches NetTiller.Core", bodies);
		Assert.Empty(acceptedReferrers);
		Assert.Empty(acceptedReaches);
		Assert.Empty(acceptedBodies);
	}

	/// <summary>
	/// Verifies that a body is recognized by its name alone: a NetTiller project with a <c>Workflow</c> or <c>DTFx</c> segment that is not a step or an activity layer is a body, whichever pack it belongs to, and nothing
	/// else is (the step and activity layers, the standalone projects, a name that only starts like an engine or a layer, the step layer and the activity layer of a protocol pack, which rule (g) governs, and the projects of other products).
	/// In a protocol pack only <c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> and <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c> are such layers: its contracts and bodies, and a name that only ends like a layer or holds a second
	/// engine segment, are bodies.
	/// </summary>
	[Fact]
	public void IsBodyProject_ShouldRecognizeTheBodiesOfAnyPackByName()
	{
		// Arrange
		string[] bodies =
		[
			"NetTiller.Workflow", "NetTiller.Workflow.Abstractions", "NetTiller.DTFx", "NetTiller.DTFx.Abstractions", "NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Abstractions", "NetTiller.Management.State.DTFx",
			"NetTiller.Workflow.MySteps", "NetTiller.DTFx.MyActivities", "NetTiller.Protocol.Workflow", "NetTiller.Protocol.Workflow.Steps",
			"NetTiller.Protocol.NetConf.Workflow", "NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Protocol.NetConf.DTFx", "NetTiller.Protocol.NetConf.DTFx.Abstractions",
			"NetTiller.Protocol.NetConf.Workflow.Activities", "NetTiller.Protocol.NetConf.DTFx.Steps", "NetTiller.Protocol.NetConf.Workflow.Steps.Extra", "NetTiller.Protocol.NetConf.DTFx.Workflow.Steps",
		];
		string[] others =
		[
			"NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities", "NetTiller.Governance.Workflow.Steps", "NetTiller.Core", "NetTiller.Governance", "NetTiller.WorkflowLike", "NetTiller.Protocol.NetConf", "NetTiller.Protocol.NetConf.Workflowish",
			"NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.Net.Workflow.Steps", "NetTiller.Protocol.NetConf.Tools.DTFx.Activities", "NetTiller.ProtocolLike.Workflow.Steps",
			"Workflow", "DTFx.Core", "ServiceNow.Workflow", "ServiceNow.DTFx.Abstractions", "Acme.NetTiller.Workflow", "NetTillerLike.Workflow",
		];

		// Act
		string[] notRecognized = [.. bodies.Where(static name => !NetTillerStandaloneRules.IsBodyProject(name))];
		string[] wronglyRecognized = [.. others.Where(static name => NetTillerStandaloneRules.IsBodyProject(name))];

		// Assert
		Assert.Empty(notRecognized);
		Assert.Empty(wronglyRecognized);
	}

	/// <summary>
	/// Verifies the projects that a body must not reach, by name: every <c>NetTiller</c> project without an engine segment (the core, the profiles package, a protocol package, the core of a pack) and every step or activity layer, whichever
	/// pack it belongs to, and nothing else: the engine, the engine contracts, the bodies, the foundation and the projects of other products.
	/// </summary>
	[Fact]
	public void IsForbiddenForBody_ShouldNameTheProjectsOnlyTheStepAndActivityLayersMayReach()
	{
		// Arrange
		string[] forbidden =
		[
			"NetTiller.Core", PROFILES_PROJECT_NAME, "NetTiller.Governance", "NetTiller.Management.State", "NetTiller.Protocol.NetConf", "NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities",
			"NetTiller.Governance.Workflow.Steps", "NetTiller.Governance.DTFx.Activities", "NetTiller.WorkflowLike", "NetTiller.Workflowish",
		];
		string[] accepted =
		[
			"Workflow", "DTFx.Core", "Utils", "Logging.Abstractions", "NetTiller.Workflow.Abstractions", "NetTiller.DTFx.Abstractions", "NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Abstractions",
			"NetTiller.Workflow.MySteps", "NetTiller.DTFx.MyActivities", "ServiceNow.Workflow.Steps", "ServiceNow.DTFx.Activities", "Workflow.Steps", "Acme.Core",
		];

		// Act
		string[] notForbidden = [.. forbidden.Where(static name => !NetTillerStandaloneRules.IsForbiddenForBody(name))];
		string[] wronglyForbidden = [.. accepted.Where(static name => NetTillerStandaloneRules.IsForbiddenForBody(name))];

		// Assert
		Assert.Empty(notForbidden);
		Assert.Empty(wronglyForbidden);
	}

	/// <summary>
	/// Verifies that an engine segment is a whole dot-separated part of the name and is written exactly <c>Workflow</c> or <c>DTFx</c>: a name that only contains the word, or spells it in another case, has none.
	/// </summary>
	[Fact]
	public void HasEngineSegment_ShouldMatchWholeSegmentsOfTheExactCaseOnly()
	{
		// Arrange
		string[] withSegment = ["Workflow", "DTFx", "Workflow.Abstractions", "DTFx.Core", "NetTiller.Workflow", "NetTiller.Governance.DTFx.Activities", "Acme.Workflow.Steps"];
		string[] without = ["NetTiller.Core", "NetTiller.Workflowish", "NetTiller.WorkflowLike", "NetTiller.XWorkflow", "NetTiller.DTFx2", "DTFxCore", "NetTiller.workflow", "NetTiller.dtfx.Steps", "NetTiller.WORKFLOW", "NetTiller.Dtfx"];

		// Act
		string[] missed = [.. withSegment.Where(static name => !NetTillerStandaloneRules.HasEngineSegment(name))];
		string[] wrong = [.. without.Where(static name => NetTillerStandaloneRules.HasEngineSegment(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies that the step layer and the activity layer of a protocol pack are recognized by their names alone: <c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> and <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c>, with at least
	/// one segment for the protocol between <c>Protocol</c> and the engine, and nothing else: not the contracts or the bodies of the pack, not a layer of the other engine, not a name with more segments after the layer.
	/// </summary>
	[Fact]
	public void IsProtocolPackSatellite_ShouldRecognizeTheStepAndActivityLayersOfAProtocolPackByName()
	{
		// Arrange
		string[] satellites =
		[
			"NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.Net.Workflow.Steps", "NetTiller.Protocol.NetConf.Tools.Workflow.Steps", "NetTiller.Protocol.NetConf.Tools.DTFx.Activities",
		];
		string[] others =
		[
			"NetTiller.Protocol.NetConf", "NetTiller.Protocol.Workflow", "NetTiller.Protocol.Workflow.Steps", "NetTiller.Protocol.NetConf.Workflowish", "NetTiller.Protocol.NetConf.workflow.Steps", "NetTiller.Protocol.NetConf.Workflow.steps",
			"NetTiller.Protocol.NetConf.Workflow", "NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Protocol.NetConf.DTFx", "NetTiller.Protocol.NetConf.DTFx.Abstractions", "NetTiller.Protocol.NetConf.Workflow.Activities",
			"NetTiller.Protocol.NetConf.DTFx.Steps", "NetTiller.Protocol.NetConf.Workflow.Steps.Extra", "NetTiller.Protocol.NetConf.Workflow.Steps.Tests", "NetTiller.Protocol.NetConf.DTFx.Workflow.Steps", "NetTiller.Protocol.NetConf.Workflow.DTFx.Activities",
			"NetTiller.Protocols.NetConf.Workflow.Steps", "NetTiller.Governance.Workflow.Steps", "NetTiller.Governance.Tools.Workflow.Steps", "NetTiller.Workflow.Steps", "Protocol.NetConf.Workflow.Steps", "Acme.Protocol.NetConf.Workflow.Steps",
			"Acme.NetTiller.Protocol.NetConf.Workflow.Steps", "nettiller.Protocol.NetConf.Workflow.Steps", "NetTiller.protocol.NetConf.Workflow.Steps",
		];

		// Act
		string[] missed = [.. satellites.Where(static name => !NetTillerStandaloneRules.IsProtocolPackSatellite(name))];
		string[] wrong = [.. others.Where(static name => NetTillerStandaloneRules.IsProtocolPackSatellite(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Negative control for rule (e): a core project that reaches a protocol package, a protocol package that reaches another one (directly or through a helper) and a template
	/// package that reaches a plugin are flagged, while a plugin that references the core, and the core that references nothing of the kind, are not.
	/// </summary>
	[Fact]
	public void ProtocolReachRule_ShouldFlagACoreOrPluginThatReachesAPluginAndAcceptTheDirectionFromPluginToCore()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Node("NetTiller.Core", SSH_PROTOCOL_NAME),
			Node("NetTiller.Templates.TextExtract", "NetTiller.Core", "NetTiller.Core.Helper"),
			Node("NetTiller.Core.Helper", TELNET_PROTOCOL_NAME),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core", TELNET_PROTOCOL_NAME),
			Node(TELNET_PROTOCOL_NAME, "NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node("NetTiller.Core", "Telemetry"),
			Node("NetTiller.Templates.TextExtract", "NetTiller.Core"),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"),
			Node(TELNET_PROTOCOL_NAME, "NetTiller.Core"),
			Node("Telemetry"));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindProtocolPackageReaches(dirty, dirty.Projects.Where(static project => NetTillerStandaloneRules.IsNetTillerProject(project.Name)), CentralReferences.None);
		List<string> accepted = NetTillerStandaloneRules.FindProtocolPackageReaches(clean, clean.Projects.Where(static project => NetTillerStandaloneRules.IsNetTillerProject(project.Name)), CentralReferences.None);

		// Assert
		Assert.Contains($"NetTiller.Core reaches {SSH_PROTOCOL_NAME}", violations);
		Assert.Contains($"NetTiller.Core reaches {TELNET_PROTOCOL_NAME}", violations);
		Assert.Contains($"NetTiller.Templates.TextExtract reaches {SSH_PROTOCOL_NAME}", violations);
		Assert.Contains($"NetTiller.Templates.TextExtract reaches {TELNET_PROTOCOL_NAME}", violations);
		Assert.Contains($"{SSH_PROTOCOL_NAME} reaches {TELNET_PROTOCOL_NAME}", violations);
		Assert.Contains($"{TELNET_PROTOCOL_NAME} reaches {SSH_PROTOCOL_NAME}", violations);
		Assert.Empty(accepted);
		Assert.True(NetTillerStandaloneRules.IsProtocolProject(SSH_PROTOCOL_NAME));
		Assert.True(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Protocol.NetConf"));
		Assert.False(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Core"));
		Assert.False(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Protocol.NetConf.Workflow.Steps"));
		Assert.False(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Protocol.NetConf.DTFx.Activities"));
		Assert.False(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Protocol.Workflow"));
		Assert.False(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Protocols.Ssh"));
	}

	/// <summary>
	/// Negative control for rule (g): a planner, a contract project, the orchestrations, the workflow steps and the DTFx activities that reference a protocol package are flagged, while
	/// an <c>Apps.*</c> composition root is not.
	/// </summary>
	[Fact]
	public void ProtocolReferrerRule_ShouldFlagEveryLibraryAndAcceptTheHosts()
	{
		// Arrange
		ProjectNode host = Node("Apps.Cli", SSH_PROTOCOL_NAME, TELNET_PROTOCOL_NAME) with { Tier = ProjectTier.App };
		ProjectReferenceGraph dirty = GraphOf(
			Node("NetTiller.DTFx", SSH_PROTOCOL_NAME),
			Node("NetTiller.DTFx.Abstractions", TELNET_PROTOCOL_NAME),
			Node("ServiceNow.DTFx", SSH_PROTOCOL_NAME, "NetTiller.Core"),
			Node("NetTiller.DTFx.Activities", SSH_PROTOCOL_NAME),
			Node("NetTiller.Workflow.Steps", SSH_PROTOCOL_NAME, TELNET_PROTOCOL_NAME),
			host,
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node("NetTiller.DTFx", "NetTiller.DTFx.Activities"),
			Node("NetTiller.DTFx.Activities", "NetTiller.Core"),
			Node("NetTiller.Workflow.Steps", "NetTiller.Core"),
			host,
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"),
			Node(TELNET_PROTOCOL_NAME, "NetTiller.Core"));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(dirty);
		List<string> accepted = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(clean);

		// Assert
		Assert.Equal(
			[
				$"NetTiller.DTFx references {SSH_PROTOCOL_NAME}",
				$"NetTiller.DTFx.Abstractions references {TELNET_PROTOCOL_NAME}",
				$"NetTiller.DTFx.Activities references {SSH_PROTOCOL_NAME}",
				$"NetTiller.Workflow.Steps references {SSH_PROTOCOL_NAME}",
				$"NetTiller.Workflow.Steps references {TELNET_PROTOCOL_NAME}",
				$"ServiceNow.DTFx references {SSH_PROTOCOL_NAME}",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Verifies that a step or activity layer is paired with a protocol package by whole name segments: <c>NetTiller.Protocol.&lt;X&gt;</c> followed by <c>Workflow.Steps</c> or <c>DTFx.Activities</c>, for a protocol package and
	/// nothing else; the contracts and the bodies of the pack are not paired with anything.
	/// </summary>
	[Fact]
	public void IsPairedProtocolSatellite_ShouldMatchTheStepAndActivityLayersOfTheNamedProtocolPackageOnly()
	{
		// Arrange
		(string Referrer, string Protocol)[] paired =
		[
			("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.Net.Workflow.Steps", "NetTiller.Protocol.Net"),
			("NetTiller.Protocol.NetConf.Tools.DTFx.Activities", "NetTiller.Protocol.NetConf.Tools"),
		];
		(string Referrer, string Protocol)[] notPaired =
		[
			("NetTiller.Protocol.NetConf.Workflow", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.DTFx", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.DTFx.Abstractions", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflow.Activities", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.DTFx.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflow.Steps.Extra", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.DTFx.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.Net.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflowish", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.netconf"),
			("NetTiller.Protocol.NetConfLike.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Extras", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Tools.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.Ssh"),
			("NetTiller.Governance.Workflow.Steps", "NetTiller.Governance"),
			("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf.Workflow.Steps"),
		];

		// Act
		string[] missed = [.. paired.Where(static pair => !NetTillerStandaloneRules.IsPairedProtocolSatellite(pair.Referrer, pair.Protocol)).Select(static pair => $"{pair.Referrer} -> {pair.Protocol}")];
		string[] wrong = [.. notPaired.Where(static pair => NetTillerStandaloneRules.IsPairedProtocolSatellite(pair.Referrer, pair.Protocol)).Select(static pair => $"{pair.Referrer} -> {pair.Protocol}")];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Negative and positive control for rule (g) and the pairing it allows: the step layer and the activity layer of a protocol pack (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c>, <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c>) may
	/// reference the protocol package <c>NetTiller.Protocol.&lt;X&gt;</c> and no other protocol package; the contracts and the bodies of the protocol pack, a layer of the other engine, a name that holds a second engine segment, and the
	/// engine layers of every other pack, of a pack whose name only starts like it, and of the built-in layers may not reference one at all.
	/// </summary>
	[Fact]
	public void ProtocolReferrerRule_ShouldAcceptAnEngineLayerOfAPackForItsOwnProtocolPackageOnly()
	{
		// Arrange
		const string NETCONF = "NetTiller.Protocol.NetConf";
		ProjectReferenceGraph dirty = GraphOf(
			Node("NetTiller.Protocol.NetConf.Workflow.Steps", NETCONF, SSH_PROTOCOL_NAME),
			Node("NetTiller.Protocol.NetConf.DTFx.Activities", SSH_PROTOCOL_NAME),
			Node("NetTiller.Protocol.Net.Workflow.Steps", NETCONF),
			Node("NetTiller.Protocol.NetConf.Extras", NETCONF),
			Node("NetTiller.Protocol.NetConf.Workflow", NETCONF),
			Node("NetTiller.Protocol.NetConf.Workflow.Abstractions", NETCONF),
			Node("NetTiller.Protocol.NetConf.DTFx", NETCONF),
			Node("NetTiller.Protocol.NetConf.DTFx.Abstractions", NETCONF),
			Node("NetTiller.Protocol.NetConf.Workflow.Activities", NETCONF),
			Node("NetTiller.Protocol.NetConf.DTFx.Workflow.Steps", NETCONF),
			Node("NetTiller.Protocol.NetConf.Workflowish", NETCONF),
			Node("NetTiller.Protocol.NetConf.workflow.Steps", NETCONF),
			Node("NetTiller.Governance.Workflow.Steps", SSH_PROTOCOL_NAME, NETCONF),
			Node("NetTiller.Workflow.Steps", NETCONF),
			Node(NETCONF, "NetTiller.Core"),
			Node("NetTiller.Protocol.Net", "NetTiller.Core"),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node("NetTiller.Protocol.NetConf.Workflow.Steps", NETCONF),
			Node("NetTiller.Protocol.NetConf.DTFx.Activities", NETCONF),
			Node("NetTiller.Protocol.Net.Workflow.Steps", "NetTiller.Protocol.Net"),
			Node(NETCONF, "NetTiller.Core"),
			Node("NetTiller.Protocol.Net", "NetTiller.Core"),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(dirty);
		List<string> accepted = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(clean);

		// Assert
		AssertLines(
			[
				$"NetTiller.Governance.Workflow.Steps references {NETCONF}",
				$"NetTiller.Governance.Workflow.Steps references {SSH_PROTOCOL_NAME}",
				$"NetTiller.Protocol.Net.Workflow.Steps references {NETCONF}",
				$"NetTiller.Protocol.NetConf.DTFx references {NETCONF}",
				$"NetTiller.Protocol.NetConf.DTFx.Abstractions references {NETCONF}",
				$"NetTiller.Protocol.NetConf.DTFx.Activities references {SSH_PROTOCOL_NAME}",
				$"NetTiller.Protocol.NetConf.DTFx.Workflow.Steps references {NETCONF}",
				$"NetTiller.Protocol.NetConf.Extras references {NETCONF}",
				$"NetTiller.Protocol.NetConf.Workflow references {NETCONF}",
				$"NetTiller.Protocol.NetConf.Workflow.Abstractions references {NETCONF}",
				$"NetTiller.Protocol.NetConf.Workflow.Activities references {NETCONF}",
				$"NetTiller.Protocol.NetConf.Workflow.Steps references {SSH_PROTOCOL_NAME}",
				$"NetTiller.Protocol.NetConf.Workflowish references {NETCONF}",
				$"NetTiller.Protocol.NetConf.workflow.Steps references {NETCONF}",
				$"NetTiller.Workflow.Steps references {NETCONF}",
			],
			violations);
		Assert.Empty(accepted);
	}
}
