// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class NetTillerStandaloneRuleTests
{
	/// <summary>
	/// Negative control for rule (f): the SSH library declared by the core, by a project the core reaches, by the Telnet package or injected by a shared build file is flagged for
	/// the roots that reach it, and is not flagged for the SSH package that is allowed to declare it.
	/// </summary>
	[Fact]
	public void SshLibraryRule_ShouldFlagTheLibraryOutsideTheSshPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "Core.Helper"), Node("Core.Helper"), Node(TELNET_PROTOCOL_NAME, "NetTiller.Core"), Node(SSH_PROTOCOL_NAME, "NetTiller.Core"));
		Dictionary<string, ProjectManifest> inCore = new() { ["NetTiller.Core"] = Packages(SSH_LIBRARY_PACKAGE) };
		Dictionary<string, ProjectManifest> inHelper = new() { ["Core.Helper"] = Packages("ssh.net") };
		Dictionary<string, ProjectManifest> inTelnet = new() { [TELNET_PROTOCOL_NAME] = Packages(SSH_LIBRARY_PACKAGE) };
		Dictionary<string, ProjectManifest> inSsh = new() { [SSH_PROTOCOL_NAME] = Packages(SSH_LIBRARY_PACKAGE) };
		CentralReferences injected = CentralReferences.Unconditional([], [SSH_LIBRARY_PACKAGE]);

		// Act
		List<string> core = NetTillerStandaloneRules.FindPackageInClosure(graph, [graph.Find("NetTiller.Core")!], CentralReferences.None, inCore, SSH_LIBRARY_PACKAGE);
		List<string> helper = NetTillerStandaloneRules.FindPackageInClosure(graph, [graph.Find("NetTiller.Core")!], CentralReferences.None, inHelper, SSH_LIBRARY_PACKAGE);
		List<string> telnet = NetTillerStandaloneRules.FindPackageInClosure(graph, [graph.Find(TELNET_PROTOCOL_NAME)!], CentralReferences.None, inTelnet, SSH_LIBRARY_PACKAGE);
		List<string> central = NetTillerStandaloneRules.FindPackageInClosure(graph, [graph.Find("NetTiller.Core")!], injected, new Dictionary<string, ProjectManifest>(), SSH_LIBRARY_PACKAGE);
		List<string> ssh = NetTillerStandaloneRules.FindPackageInClosure(graph, [graph.Find("NetTiller.Core")!], CentralReferences.None, inSsh, SSH_LIBRARY_PACKAGE);

		// Assert
		Assert.Equal([$"NetTiller.Core declares package {SSH_LIBRARY_PACKAGE}"], core);
		Assert.Equal([$"Core.Helper declares package {SSH_LIBRARY_PACKAGE}"], helper);
		Assert.Equal([$"{TELNET_PROTOCOL_NAME} declares package {SSH_LIBRARY_PACKAGE}"], telnet);
		Assert.Contains($"NetTiller.Core gets package {SSH_LIBRARY_PACKAGE} injected by the shared build files", central);
		Assert.Empty(ssh);
	}

	/// <summary>
	/// Negative control for the reference rule of the protocol packages and of their test projects: an extra or a missing reference is flagged, the exact set is not.
	/// </summary>
	[Fact]
	public void UnexpectedReferenceRule_ShouldFlagAnExtraAndAMissingReferenceOfAProtocolPackageAndItsTests()
	{
		// Arrange
		ProjectNode pluginExtra = Node(SSH_PROTOCOL_NAME, "NetTiller.Core", "NetTiller.Templates.TextExtract");
		ProjectNode pluginMissing = Node(TELNET_PROTOCOL_NAME);
		ProjectNode testsExtra = Node("NetTiller.Protocol.Telnet.Tests", TELNET_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME, SSH_PROTOCOL_NAME);
		ProjectNode testsExact = Node("NetTiller.Protocol.Ssh.Tests", "Berth", SSH_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME);

		// Act
		List<string> forPluginExtra = NetTillerStandaloneRules.FindUnexpectedReferences(pluginExtra, AllowedProtocolReferences);
		List<string> forPluginMissing = NetTillerStandaloneRules.FindUnexpectedReferences(pluginMissing, AllowedProtocolReferences);
		List<string> forTestsExtra = NetTillerStandaloneRules.FindUnexpectedReferences(testsExtra, AllowedTelnetProtocolTestsReferences);
		List<string> forTestsExact = NetTillerStandaloneRules.FindUnexpectedReferences(testsExact, AllowedSshProtocolTestsReferences);

		// Assert
		Assert.Equal([$"{SSH_PROTOCOL_NAME} references NetTiller.Templates.TextExtract"], forPluginExtra);
		Assert.Equal([$"{TELNET_PROTOCOL_NAME} does not reference NetTiller.Core"], forPluginMissing);
		Assert.Equal([$"NetTiller.Protocol.Telnet.Tests references {SSH_PROTOCOL_NAME}"], forTestsExtra);
		Assert.Empty(forTestsExact);
	}

	/// <summary>
	/// Negative control for rule (a): a chain <c>NetTiller -> NetTiller.Helper -> X</c> must be flagged for every
	/// forbidden <c>X</c>, including a <c>Workflow.Steps.*</c> project two hops away and the workflow engine's own
	/// contracts project.
	/// </summary>
	/// <param name="forbidden">The forbidden project the synthetic chain ends in.</param>
	[Theory]
	[InlineData("Workflow")]
	[InlineData("Workflow.Abstractions")]
	[InlineData("Workflow.Api")]
	[InlineData("Workflow.Steps.Data")]
	[InlineData("Workflow.Store.PostgreSQL")]
	[InlineData("DTFx")]
	[InlineData("DTFx.Core")]
	[InlineData("DTFx.Activities.Ssh")]
	[InlineData("NetTiller.DTFx")]
	[InlineData("NetTiller.DTFx.Activities")]
	[InlineData("ServiceNow.DTFx.Abstractions")]
	public void ForbiddenProjectRule_ShouldFlagATransitiveReference(string forbidden)
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "NetTiller.Helper"), Node("NetTiller.Helper", forbidden), Node(forbidden));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [graph.Find("NetTiller.Core")!], CentralReferences.None);

		// Assert
		Assert.Contains($"NetTiller.Core reaches {forbidden}", violations);
	}

	/// <summary>
	/// Negative control for rule (a): an injected project reference to a forbidden project is flagged even though it never
	/// appears in any project file's own <c>ProjectReference</c> items.
	/// </summary>
	[Fact]
	public void ForbiddenProjectRule_ShouldFlagACentrallyInjectedReference()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"));
		CentralReferences central = CentralReferences.Unconditional(["Workflow"], []);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [graph.Find("NetTiller.Core")!], central);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>
	/// Negative control for rule (a): a project reached only through a centrally injected project is still in the closure.
	/// </summary>
	[Fact]
	public void ForbiddenProjectRule_ShouldFlagAReferenceReachedThroughACentralInjection()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"), Node("NetTiller.Injected", "Workflow.Bad"), Node("Workflow.Bad"));
		CentralReferences central = CentralReferences.Unconditional(["NetTiller.Injected"], []);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [graph.Find("NetTiller.Core")!], central);

		// Assert
		Assert.Contains("NetTiller.Core reaches Workflow.Bad", violations);
	}

	/// <summary>
	/// Negative control for rule (b): a workflow-engine or Durable Task package is flagged whatever its casing, whether
	/// the root, a transitively referenced project, a project-local build file or a shared build file declares it.
	/// </summary>
	/// <param name="packageId">The forbidden package id.</param>
	[Theory]
	[InlineData("GoldBull.Workflow")]
	[InlineData("GoldBull.Workflow.Abstractions")]
	[InlineData("goldbull.workflow")]
	[InlineData("LLL.DurableTask.Worker")]
	[InlineData("lll.durabletask.core")]
	[InlineData("Microsoft.Azure.DurableTask.Core")]
	[InlineData("GoldBull.DTFx.Core")]
	public void ForbiddenPackageRule_ShouldFlagAnEnginePackageAnywhereInTheClosure(string packageId)
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "NetTiller.Helper"), Node("NetTiller.Helper"));
		ProjectNode root = graph.Find("NetTiller.Core")!;

		// Act
		List<string> inRoot = FindForbiddenPackages(graph, root, new() { ["NetTiller.Core"] = Packages(packageId) });
		List<string> inDependency = FindForbiddenPackages(graph, root, new() { ["NetTiller.Helper"] = Packages("SSH.NET", packageId) });
		List<string> inCentralFiles = NetTillerStandaloneRules.FindForbiddenPackageReferences(graph, [root], CentralReferences.Unconditional([], [packageId]), new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Single(inRoot);
		Assert.Single(inDependency);
		Assert.Contains($"NetTiller.Core gets package {packageId} injected by the shared build files", inCentralFiles);
	}

	/// <summary>
	/// Positive control for rule (b): ordinary packages, including the DI and Options abstractions the libraries do use,
	/// are not flagged.
	/// </summary>
	[Fact]
	public void ForbiddenPackageRule_ShouldAcceptOrdinaryPackages()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"));

		// Act
		List<string> violations = FindForbiddenPackages(
			graph,
			graph.Find("NetTiller.Core")!,
			new() { ["NetTiller.Core"] = Packages("SSH.NET", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Options", "Roslynator.Analyzers") });

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Negative control for rule (c): any declared package, however innocuous, makes the engine rule fail.
	/// </summary>
	[Fact]
	public void EngineRule_ShouldFlagAnyDeclaredPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("TextExtract"));
		Dictionary<string, ProjectManifest> manifests = new() { ["TextExtract"] = Packages("System.Memory") };

		// Act
		List<string> violations = NetTillerStandaloneRules.FindDeclaredPackageReferences([graph.Find("TextExtract")!], manifests);

		// Assert
		Assert.Equal(["TextExtract declares package System.Memory"], violations);
	}

	/// <summary>
	/// Negative control for rule (d): ASP.NET Core packages and the concrete hosting packages are flagged, case-insensitively.
	/// </summary>
	/// <param name="packageId">The offending package id.</param>
	[Theory]
	[InlineData("Microsoft.AspNetCore.Http")]
	[InlineData("microsoft.aspnetcore.http")]
	[InlineData("Microsoft.AspNetCore.Http.Abstractions")]
	[InlineData("Microsoft.Extensions.Hosting")]
	[InlineData("microsoft.extensions.hosting")]
	[InlineData("Microsoft.Extensions.Hosting.Systemd")]
	public void WebHostRule_ShouldFlagAspNetCoreAndConcreteHostingPackages(string packageId)
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "NetTiller.Helper"), Node("NetTiller.Helper"));
		ProjectNode root = graph.Find("NetTiller.Core")!;

		// Act
		List<string> inRoot = FindWebHost(graph, root, new() { ["NetTiller.Core"] = Packages(packageId) });
		List<string> inDependency = FindWebHost(graph, root, new() { ["NetTiller.Helper"] = Packages(packageId) });

		// Assert
		Assert.Single(inRoot);
		Assert.Single(inDependency);
	}

	/// <summary>
	/// Negative control for rule (d): the ASP.NET shared framework and the web, worker and Razor SDKs are flagged even
	/// though none of them is a <c>PackageReference</c>.
	/// </summary>
	[Fact]
	public void WebHostRule_ShouldFlagTheAspNetFrameworkReferenceAndWebSdks()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "NetTiller.Helper"), Node("NetTiller.Helper"));
		ProjectNode root = graph.Find("NetTiller.Core")!;

		// Act
		List<string> framework = FindWebHost(graph, root, new() { ["NetTiller.Helper"] = new([], ["Microsoft.AspNetCore.App"], null) });
		List<string> webSdk = FindWebHost(graph, root, new() { ["NetTiller.Core"] = new([], [], "Microsoft.NET.Sdk.Web") });
		List<string> workerSdk = FindWebHost(graph, root, new() { ["NetTiller.Helper"] = new([], [], "Microsoft.NET.Sdk.Worker") });

		// Assert
		Assert.Single(framework);
		Assert.Single(webSdk);
		Assert.Single(workerSdk);
	}

	/// <summary>
	/// Positive control for rule (d): the hosting and DI abstractions, plain SDK projects and the Serilog ASP.NET sink
	/// that shares an <c>AspNetCore</c> substring are not flagged.
	/// </summary>
	[Fact]
	public void WebHostRule_ShouldAcceptTheAbstractionsAndThePlainSdk()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"));
		Dictionary<string, ProjectManifest> manifests = new()
		{
			["NetTiller.Core"] = new(
				["Microsoft.Extensions.Hosting.Abstractions", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Logging.Abstractions", "Serilog.AspNetCore"],
				["Microsoft.NETCore.App"],
				"Microsoft.NET.Sdk"),
		};

		// Act
		List<string> violations = FindWebHost(graph, graph.Find("NetTiller.Core")!, manifests);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Negative control for rule (d): an ASP.NET package injected by the shared build files is flagged.
	/// </summary>
	[Fact]
	public void WebHostRule_ShouldFlagACentrallyInjectedAspNetCorePackage()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindWebHostReferences(
			graph,
			[graph.Find("NetTiller.Core")!],
			CentralReferences.Unconditional([], ["Microsoft.AspNetCore.App.Ref"]),
			new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Single(violations);
	}
}
