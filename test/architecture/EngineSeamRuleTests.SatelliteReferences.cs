// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class EngineSeamRuleTests
{
	#region Satellite reference sets

	/// <summary>
	/// Verifies that the engine layer of a pack is recognized by its name alone: <c>NetTiller.&lt;Pack&gt;.Workflow.Steps</c> and <c>NetTiller.&lt;Pack&gt;.DTFx.Activities</c> for a pack whose name holds no engine segment, and nothing else (the façade
	/// projects, the other layers of a pack, the test projects, the projects of other products, a layer of the wrong engine).
	/// </summary>
	[Fact]
	public void IsSatelliteLayer_ShouldRecognizeTheStepAndActivityLayersOfAPackByName()
	{
		// Arrange
		string[] satellites = ["NetTiller.Governance.Workflow.Steps", "NetTiller.Governance.DTFx.Activities", "NetTiller.Management.State.Workflow.Steps", "NetTiller.Protocol.NetConf.DTFx.Activities"];
		string[] others =
		[
			"NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities", "NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Abstractions", "NetTiller.Governance.Workflow.Steps.Tests", "NetTiller.Governance.Workflow.MySteps",
			"NetTiller.Governance.DTFx.Steps", "NetTiller.Governance.Workflow.Activities", "ServiceNow.Governance.Workflow.Steps", "Acme.NetTiller.Governance.Workflow.Steps", "NetTiller.DTFx.Governance.Workflow.Steps",
			"NetTiller.Governance.workflow.Steps", "NetTiller.Governance.Workflow.steps", "Workflow.Steps", "NetTiller.Core", "NetTiller..Workflow.Steps", "NetTiller..DTFx.Activities",
		];

		// Act
		string[] missed = [.. satellites.Where(static name => !EngineSeamRules.IsSatelliteLayer(name))];
		string[] wrong = [.. others.Where(static name => EngineSeamRules.IsSatelliteLayer(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies the closed set that a layer of a pack may reference, written out for one layer of each engine.
	/// </summary>
	[Fact]
	public void AllowedReferencesOf_ShouldListThePackTheEngineSeamAndTheCoreOnly()
	{
		// Arrange

		// Act
		IReadOnlyList<string> forSteps = EngineSeamRules.AllowedReferencesOf("NetTiller.Management.State.Workflow.Steps");
		IReadOnlyList<string> forActivities = EngineSeamRules.AllowedReferencesOf("NetTiller.Governance.DTFx.Activities");

		// Assert
		Assert.Equal(
			[
				"NetTiller.Management.State",
				"NetTiller.Management.State.Workflow.Abstractions",
				"NetTiller.Management.State.Workflow",
				"NetTiller.Workflow.Steps",
				"NetTiller.Workflow.Abstractions",
				"Workflow",
				"NetTiller.Core",
			],
			forSteps);
		Assert.Equal(
			[
				"NetTiller.Governance",
				"NetTiller.Governance.DTFx.Abstractions",
				"NetTiller.Governance.DTFx",
				"NetTiller.DTFx.Activities",
				"NetTiller.DTFx.Abstractions",
				"DTFx.Core",
				"NetTiller.Core",
			],
			forActivities);
	}

	/// <summary>
	/// Verifies that a name that is not the name of a layer of a pack is refused, so that a façade project, a body, a project of another product and a malformed name never get the closed set of a layer: the refusal names the
	/// project and the argument.
	/// </summary>
	[Fact]
	public void AllowedReferencesOf_ShouldRefuseTheNameOfAnythingThatIsNotALayerOfAPack()
	{
		// Arrange
		string[] names = ["NetTiller.Workflow.Steps", "NetTiller.Governance.Workflow", "ServiceNow.Governance.Workflow.Steps", "NetTiller..DTFx.Activities"];

		// Act
		ArgumentException[] refusals = [.. names.Select(static name => Assert.Throws<ArgumentException>("satelliteName", () => EngineSeamRules.AllowedReferencesOf(name)))];

		// Assert
		Assert.Equal(names.Length, refusals.Length);
		Assert.All(names.Zip(refusals), static pair => Assert.Contains($"'{pair.First}' is not the name of a layer of a pack.", pair.Second.Message, StringComparison.Ordinal));
	}

	/// <summary>
	/// Negative and positive control for the satellite rule: a layer that references exactly the pieces of its template is accepted, whatever it leaves out, and so is a reference to a foundation project (a project below
	/// <c>src/foundation</c>, which every project may reference and which the shared build files add to every project). A layer that references a protocol package other than its own pack core, a project of the other engine,
	/// the pieces of another pack, the profiles or template packages, the built-in bodies, or a project that only looks like a foundation project is flagged, in project order and then in the ordinal order of the referenced names;
	/// so is a reference that differs from an allowed one by its case. A project of that name outside <c>src/nettiller</c> and the façade projects are not judged.
	/// </summary>
	[Fact]
	public void SatelliteRule_ShouldAcceptTheEdgesOfTheTemplateAndFlagEveryOtherEdge()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Layer("NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.NetConf", "NetTiller.Protocol.Ssh", "NetTiller.Profiles", "NetTiller.Templates.TextExtract", "NetTiller.Workflow"),
			Layer("NetTiller.Governance.Workflow.Steps", "NetTiller.Protocol.Ssh", "NetTiller.Governance", "NetTiller.Core"),
			Layer("NetTiller.Governance.DTFx.Activities", "Workflow", "NetTiller.Workflow.Abstractions", "NetTiller.Core"),
			Layer("NetTiller.Management.State.Workflow.Steps", "NetTiller.Governance", "NetTiller.Governance.Workflow.Abstractions", "NetTiller.Governance.Workflow", "NetTiller.Management.State.DTFx.Abstractions", "NetTiller.DTFx.Activities", "DTFx.Core"),
			WithEdges(Layer("NetTiller.Mixed.Workflow.Steps", "NetTiller.Protocol.Ssh", "NetTiller.DTFx.Activities"), Foundation("Utils"), Foundation("Compliance.Abstractions")),
			WithEdges(Layer("NetTiller.Odd.Workflow.Steps"), Foundation("Utils"), At("Foundations.Lookalike", "src/foundations"), At("Upper.Lookalike", "src/Foundation"), At("Nested.Lookalike", "src/nettiller/Odd/src/foundation")),
			Layer("NetTiller.Cased.Workflow.Steps", "nettiller.core", "WORKFLOW"),
			Layer("NetTiller.Elsewhere.Workflow.Steps", "NetTiller.Protocol.Ssh") with { RelativePath = "src/servicenow/Elsewhere/NetTiller.Elsewhere.Workflow.Steps.csproj" },
			Layer("NetTiller.Workflow.Steps", "NetTiller.Protocol.Ssh", "NetTiller.Profiles"));
		ProjectReferenceGraph clean = GraphOf(
			Layer(
				"NetTiller.Governance.Workflow.Steps",
				"NetTiller.Governance",
				"NetTiller.Governance.Workflow.Abstractions",
				"NetTiller.Governance.Workflow",
				"NetTiller.Workflow.Steps",
				"NetTiller.Workflow.Abstractions",
				"Workflow",
				"NetTiller.Core"),
			Layer(
				"NetTiller.Governance.DTFx.Activities",
				"NetTiller.Governance",
				"NetTiller.Governance.DTFx.Abstractions",
				"NetTiller.Governance.DTFx",
				"NetTiller.DTFx.Activities",
				"NetTiller.DTFx.Abstractions",
				"DTFx.Core",
				"NetTiller.Core"),
			Layer("NetTiller.Management.State.Workflow.Steps", "NetTiller.Management.State", "NetTiller.Workflow.Steps"),
			Layer("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf", "NetTiller.Workflow.Steps", "Workflow"),
			WithEdges(Layer("NetTiller.Sample.Workflow.Steps", "NetTiller.Sample", "NetTiller.Workflow.Steps"), Foundation("Utils"), Foundation("Logging.Abstractions"), Foundation("Compliance.Abstractions")),
			WithEdges(Layer("NetTiller.Sample.DTFx.Activities", "NetTiller.Sample", "NetTiller.DTFx.Activities", "DTFx.Core"), Foundation("Utils"), Foundation("Logging.Abstractions")),
			Layer("NetTiller.Governance.Workflow"),
			Layer("NetTiller.Workflow.Steps", "NetTiller.Profiles", "NetTiller.Templates.TextExtract", "NetTiller.Core", "Workflow", "NetTiller.Workflow.Abstractions"),
			Layer("NetTiller.DTFx.Activities", "NetTiller.Protocol.Ssh"));

		// Act
		List<string> violations = EngineSeamRules.FindSatelliteReferenceViolations(dirty);
		List<string> accepted = EngineSeamRules.FindSatelliteReferenceViolations(clean);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Cased.Workflow.Steps references WORKFLOW",
				"NetTiller.Cased.Workflow.Steps references nettiller.core",
				"NetTiller.Governance.DTFx.Activities references NetTiller.Workflow.Abstractions",
				"NetTiller.Governance.DTFx.Activities references Workflow",
				"NetTiller.Governance.Workflow.Steps references NetTiller.Protocol.Ssh",
				"NetTiller.Management.State.Workflow.Steps references DTFx.Core",
				"NetTiller.Management.State.Workflow.Steps references NetTiller.DTFx.Activities",
				"NetTiller.Management.State.Workflow.Steps references NetTiller.Governance",
				"NetTiller.Management.State.Workflow.Steps references NetTiller.Governance.Workflow",
				"NetTiller.Management.State.Workflow.Steps references NetTiller.Governance.Workflow.Abstractions",
				"NetTiller.Management.State.Workflow.Steps references NetTiller.Management.State.DTFx.Abstractions",
				"NetTiller.Mixed.Workflow.Steps references NetTiller.DTFx.Activities",
				"NetTiller.Mixed.Workflow.Steps references NetTiller.Protocol.Ssh",
				"NetTiller.Odd.Workflow.Steps references Foundations.Lookalike",
				"NetTiller.Odd.Workflow.Steps references Nested.Lookalike",
				"NetTiller.Odd.Workflow.Steps references Upper.Lookalike",
				"NetTiller.Protocol.NetConf.DTFx.Activities references NetTiller.Profiles",
				"NetTiller.Protocol.NetConf.DTFx.Activities references NetTiller.Protocol.Ssh",
				"NetTiller.Protocol.NetConf.DTFx.Activities references NetTiller.Templates.TextExtract",
				"NetTiller.Protocol.NetConf.DTFx.Activities references NetTiller.Workflow",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Positive and negative control for the layers of the RESTCONF pack: they may reference the RESTCONF package, which is the core of the pack, and an activity or a step layer that reaches another protocol package, the SSH
	/// package here, is still flagged.
	/// </summary>
	[Fact]
	public void SatelliteRule_ShouldAllowTheRestConfLayersTheirOwnProtocolPackageOnly()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Layer("NetTiller.Protocol.RestConf.DTFx.Activities", "NetTiller.Protocol.RestConf", "NetTiller.Protocol.Ssh"),
			Layer("NetTiller.Protocol.RestConf.Workflow.Steps", "NetTiller.Protocol.RestConf", "NetTiller.Protocol.Ssh"));
		ProjectReferenceGraph clean = GraphOf(
			Layer("NetTiller.Protocol.RestConf.DTFx.Activities", "NetTiller.Protocol.RestConf", "NetTiller.Protocol.RestConf.DTFx.Abstractions", "NetTiller.DTFx.Activities", "DTFx.Core"),
			Layer("NetTiller.Protocol.RestConf.Workflow.Steps", "NetTiller.Protocol.RestConf", "NetTiller.Protocol.RestConf.Workflow.Abstractions", "NetTiller.Workflow.Steps", "Workflow"));

		// Act
		List<string> violations = EngineSeamRules.FindSatelliteReferenceViolations(dirty);
		List<string> accepted = EngineSeamRules.FindSatelliteReferenceViolations(clean);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Protocol.RestConf.DTFx.Activities references NetTiller.Protocol.Ssh",
				"NetTiller.Protocol.RestConf.Workflow.Steps references NetTiller.Protocol.Ssh",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Positive and negative control for the layers of the NETCONF pack: they may reference the NETCONF package, which is the core of the pack, and an activity or a step layer that reaches the SSH protocol package is still
	/// flagged, although NETCONF over SSH is a carrier that a later package may add.
	/// </summary>
	[Fact]
	public void SatelliteRule_ShouldAllowTheNetConfLayersTheirOwnProtocolPackageOnly()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Layer("NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.NetConf", "NetTiller.Protocol.Ssh"),
			Layer("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf", "NetTiller.Protocol.Ssh"));
		ProjectReferenceGraph clean = GraphOf(
			Layer("NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.NetConf", "NetTiller.Protocol.NetConf.DTFx.Abstractions", "NetTiller.DTFx.Activities", "DTFx.Core"),
			Layer("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf", "NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Workflow.Steps", "Workflow"));

		// Act
		List<string> violations = EngineSeamRules.FindSatelliteReferenceViolations(dirty);
		List<string> accepted = EngineSeamRules.FindSatelliteReferenceViolations(clean);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Protocol.NetConf.DTFx.Activities references NetTiller.Protocol.Ssh",
				"NetTiller.Protocol.NetConf.Workflow.Steps references NetTiller.Protocol.Ssh",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Positive and negative control for the layers of the gNMI pack: they may reference the gNMI package, which is the core of the pack, and an activity or a step layer that reaches the SSH protocol package is still flagged.
	/// </summary>
	[Fact]
	public void SatelliteRule_ShouldAllowTheGnmiLayersTheirOwnProtocolPackageOnly()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Layer("NetTiller.Protocol.Gnmi.DTFx.Activities", "NetTiller.Protocol.Gnmi", "NetTiller.Protocol.Ssh"),
			Layer("NetTiller.Protocol.Gnmi.Workflow.Steps", "NetTiller.Protocol.Gnmi", "NetTiller.Protocol.Ssh"));
		ProjectReferenceGraph clean = GraphOf(
			Layer("NetTiller.Protocol.Gnmi.DTFx.Activities", "NetTiller.Protocol.Gnmi", "NetTiller.Protocol.Gnmi.DTFx.Abstractions", "NetTiller.DTFx.Activities", "DTFx.Core"),
			Layer("NetTiller.Protocol.Gnmi.Workflow.Steps", "NetTiller.Protocol.Gnmi", "NetTiller.Protocol.Gnmi.Workflow.Abstractions", "NetTiller.Workflow.Steps", "Workflow"));

		// Act
		List<string> violations = EngineSeamRules.FindSatelliteReferenceViolations(dirty);
		List<string> accepted = EngineSeamRules.FindSatelliteReferenceViolations(clean);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Protocol.Gnmi.DTFx.Activities references NetTiller.Protocol.Ssh",
				"NetTiller.Protocol.Gnmi.Workflow.Steps references NetTiller.Protocol.Ssh",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Positive and negative control for the layers of the SNMP pack: they may reference the SNMP package, which is the core of the pack, and an activity or a step layer that reaches the SSH protocol package is still flagged.
	/// </summary>
	[Fact]
	public void SatelliteRule_ShouldAllowTheSnmpLayersTheirOwnProtocolPackageOnly()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Layer("NetTiller.Protocol.Snmp.DTFx.Activities", "NetTiller.Protocol.Snmp", "NetTiller.Protocol.Ssh"),
			Layer("NetTiller.Protocol.Snmp.Workflow.Steps", "NetTiller.Protocol.Snmp", "NetTiller.Protocol.Ssh"));
		ProjectReferenceGraph clean = GraphOf(
			Layer("NetTiller.Protocol.Snmp.DTFx.Activities", "NetTiller.Protocol.Snmp", "NetTiller.Protocol.Snmp.DTFx.Abstractions", "NetTiller.DTFx.Activities", "DTFx.Core"),
			Layer("NetTiller.Protocol.Snmp.Workflow.Steps", "NetTiller.Protocol.Snmp", "NetTiller.Protocol.Snmp.Workflow.Abstractions", "NetTiller.Workflow.Steps", "Workflow"));

		// Act
		List<string> violations = EngineSeamRules.FindSatelliteReferenceViolations(dirty);
		List<string> accepted = EngineSeamRules.FindSatelliteReferenceViolations(clean);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Protocol.Snmp.DTFx.Activities references NetTiller.Protocol.Ssh",
				"NetTiller.Protocol.Snmp.Workflow.Steps references NetTiller.Protocol.Ssh",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Verifies that no layer of a pack under <c>src/nettiller</c> references more than its template allows, and that the façade projects that the rule leaves to the other rules exist and are not taken for satellites,
	/// so that the rule does not pass because it recognizes nothing.
	/// </summary>
	[Fact]
	public void SatelliteRule_OnTheTree_ShouldFindNoViolation()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = EngineSeamRules.FindSatelliteReferenceViolations(graph);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Layers of a pack that reference more than the engine seam allows", violations));
		Assert.All(["NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities"], name => Assert.NotNull(graph.Find(name)));
		Assert.All(["NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities"], static name => Assert.False(EngineSeamRules.IsSatelliteLayer(name)));
	}

	#endregion
}
