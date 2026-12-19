// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of what each guard verb of the package does to the feature log and to the container when it is called alone, and that no aggregate verb exists in the package or in the four governance projects: one verb for each project, and a verb registers only what its guard owns.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GuardVerbCatalogTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Resilience";

	private static readonly string[] _forbiddenAggregates = ["AddGovernance", "RemoveGovernance", "UpdateGovernance", "AddResilience", "RemoveResilience", "UpdateResilience"];

	/// <summary>Comments, string literals and character literals: what a scan of the declarations must not read.</summary>
	private static readonly Regex _noise = new(@"//[^\n]*|/\*[\s\S]*?\*/|@""(?:[^""]|"""")*""|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])'", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

	/// <summary>A member that is declared with an access modifier and the name of an aggregate: the classic <c>public static ... Name(this ...)</c> and the member of a C# 14 <c>extension(...)</c> block, which has no <c>this</c> and no <c>static</c>.</summary>
	private static readonly Regex _declaration = new(@"\b(?:public|internal|private|protected)\b[^;{}()=]*?\b(" + string.Join('|', _forbiddenAggregates) + @")\s*(?:<[^>\r\n]*>)?\s*\(", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

	private static void Apply(string verb, IGovernanceBuilder governance)
	{
		switch (verb)
		{
			case "token-bucket":
				_ = governance.AddTokenBucket();
				break;
			case "circuit-breaker":
				_ = governance.AddCircuitBreaker();
				break;
			default:
				_ = governance.AddLockoutGuard();
				break;
		}
	}

	/// <summary>Finds the aggregate names that a source declares, after comments and literals are removed.</summary>
	private static string[] DeclaredAggregates(string text) => [.. _declaration.Matches(_noise.Replace(text, " ")).Select(static match => match.Groups[1].Value)];

	private static string Name(Type type) =>
		type.IsGenericType ? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(',', type.GetGenericArguments().Select(Name))}>" : type.Name;

	private static string Describe(ServiceDescriptor descriptor) =>
		$"{descriptor.Lifetime} {Name(descriptor.ServiceType)} => {(descriptor.ImplementationType is { } implementation ? Name(implementation) : descriptor.ImplementationInstance is { } instance ? instance.GetType().Name : "factory")}";

	/// <summary>The registrations that each verb makes on a container that has only <c>AddNetTiller</c>, in the order they are made: the options and their validation at start, the validator, the record of the registrations (and for the lockout guard the guard as a service of its own and its control surface), and the one connection guard. Nothing else, and nothing of another guard.</summary>
	private static string[] ExpectedRegistrations(string verb) => verb switch
	{
		"token-bucket" =>
		[
			"Transient IConfigureOptions<StartupValidatorOptions> => factory",
			"Singleton IValidateOptions<TokenBucketOptions> => TokenBucketOptionsValidator",
			"Transient IConfigureOptions<StartupValidatorOptions> => factory",
			"Singleton IValidateOptions<TokenBucketProtocolOptions> => TokenBucketProtocolOptionsValidator",
			"Singleton IConnectionGuard => factory",
			"Singleton BucketRegistrations => BucketRegistrations",
		],
		"circuit-breaker" =>
		[
			"Transient IConfigureOptions<StartupValidatorOptions> => factory",
			"Singleton IValidateOptions<CircuitBreakerOptions> => CircuitBreakerOptionsValidator",
			"Singleton IConnectionGuard => factory",
			"Singleton CircuitBreakerRegistrations => CircuitBreakerRegistrations",
		],
		_ =>
		[
			"Transient IConfigureOptions<StartupValidatorOptions> => factory",
			"Singleton IValidateOptions<LockoutGuardOptions> => LockoutGuardOptionsValidator",
			"Singleton DeviceLockoutGuard => factory",
			"Singleton IConnectionGuard => factory",
			"Singleton ILockoutGuard => factory",
			"Singleton LockoutRegistrations => LockoutRegistrations",
		],
	};

	/// <summary>
	/// Verifies that each guard verb, called alone on a container, adds exactly one record to the feature log (the governance seam, the container scope, the owner of the package, the key of its guard) and no finding, puts exactly one connection guard of its own type in the container and none of the other two,
	/// and registers exactly the pinned list of services, in order: each verb registers only what it owns, and an extra registration, whatever it is named, fails the list.
	/// </summary>
	/// <param name="verb">The key of the guard whose verb is called.</param>
	/// <param name="guardType">The type of the guard that the verb registers.</param>
	/// <param name="otherKey1">The key of the first other guard.</param>
	/// <param name="otherKey2">The key of the second other guard.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("token-bucket", typeof(TokenBucketGuard), "circuit-breaker", "lockout-guard")]
	[InlineData("circuit-breaker", typeof(CircuitBreakerGuard), "token-bucket", "lockout-guard")]
	[InlineData("lockout-guard", typeof(DeviceLockoutGuard), "token-bucket", "circuit-breaker")]
	public async Task EachVerb_Alone_RegistersOnlyWhatItsGuardOwns(string verb, Type guardType, string otherKey1, string otherKey2)
	{
		// Arrange
		ServiceCollection baseline = new();
		_ = baseline.AddNetTiller();
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		HashSet<ServiceDescriptor> before = [.. services];
		int recordsBefore;
		await using (ServiceProvider baselineProvider = baseline.BuildServiceProvider())
		{
			recordsBefore = baselineProvider.GetRequiredService<FeatureCatalog>().History.Count;
		}

		// Act
		_ = nettiller.ConfigureGovernance(governance => Apply(verb, governance));
		ServiceDescriptor[] added = [.. services.Where(descriptor => !before.Contains(descriptor))];
		await using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		IConnectionGuard[] guards = [.. provider.GetServices<IConnectionGuard>()];

		// Assert
		FeatureRecord[] records = [.. catalog.History.Where(static record => record.Owner == PACKAGE)];
		FeatureRecord record = Assert.Single(records);
		Assert.Equal(new FeatureRecord("governance", verb, FeatureAction.Added, FeatureScope.Container, null, PACKAGE), record);
		Assert.Equal(recordsBefore + 1, catalog.History.Count);
		Assert.Equal(record, Assert.Single(catalog.Effective, static effective => effective.Owner == PACKAGE));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.True(catalog.Has("governance", verb));
		Assert.False(catalog.Has("governance", otherKey1));
		Assert.False(catalog.Has("governance", otherKey2));
		Assert.Single(guards, guard => guard.GetType() == guardType);
		Assert.Equal(1, guards.Count(guard => guard.GetType().Namespace!.StartsWith("GoldBull.NetTiller.Resilience", StringComparison.Ordinal)));
		Assert.Equal(ExpectedRegistrations(verb), added.Select(Describe).ToArray());
	}

	/// <summary>
	/// Verifies that no aggregate verb exists: the extension methods that the package and the four governance projects declare (read from their sources) include none of the names of an aggregate, and the scan finds the verbs it is meant to find in each project, so it is not a scan of nothing.
	/// </summary>
	[Fact]
	public void NoAggregateVerb_ExistsInTheResilienceOrTheFourGovernanceProjects()
	{
		// Arrange
		(string Folder, string Known)[] projects =
		[
			("Resilience", "AddCircuitBreaker"),
			("Governance/Approval", "AddCallbackApproval"),
			("Governance/AuditChain", "AddHashChainedAudit"),
			("Governance/DenyLists", "AddDangerousCommandLists"),
			("Governance/PolicyEngine", "AddPolicyEngine"),
		];
		Regex verb = new(@"public\s+static\s+[^\r\n(]*?\b(\w+)\s*(?:<[^>\r\n]*>)?\s*\(\s*(?:\r?\n\s*)?this\s", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

		// Act
		Dictionary<string, HashSet<string>> names = [];
		foreach ((string folder, string _) in projects)
		{
			names[folder] = [.. ResilienceSources.Of(folder).SelectMany(source => verb.Matches(source.Text).Select(static match => match.Groups[1].Value))];
		}

		string[] declared = [.. projects.SelectMany(project => ResilienceSources.Of(project.Folder).SelectMany(source => DeclaredAggregates(source.Text).Select(name => $"{project.Folder}/{source.Relative}: {name}")))];

		// Assert
		Assert.Empty(declared);
		Assert.All(projects, project => Assert.Contains(project.Known, names[project.Folder]));
		Assert.Contains("AddTokenBucket", names["Resilience"]);
		Assert.Contains("AddLockoutGuard", names["Resilience"]);
		Assert.Contains("UseConnectRetryPolicy", names["Resilience"]);
		Assert.All(names, pair => Assert.Empty(pair.Value.Intersect(_forbiddenAggregates)));
	}

	/// <summary>
	/// Verifies, as a control of the scan above, that it finds an aggregate wherever C# lets it be declared (a classic extension method, a generic one, a member of a C# 14 <c>extension</c> block, an internal one) and does not find a mention in a comment, in a string, a call, or a verb that is not an aggregate.
	/// </summary>
	/// <param name="source">A synthetic source text.</param>
	/// <param name="expected">The aggregate names that the scan must find in it.</param>
	[Theory]
	[InlineData("public static class X { public static IGovernanceBuilder AddResilience(this IGovernanceBuilder builder) => builder; }", "AddResilience")]
	[InlineData("public static class X { public static IGovernanceBuilder AddGovernance<T>(this IGovernanceBuilder builder) => builder; }", "AddGovernance")]
	[InlineData("public static class X { extension(IGovernanceBuilder builder) { public IGovernanceBuilder AddGovernance() => builder; } }", "AddGovernance")]
	[InlineData("public static class X { extension(IGovernanceBuilder builder)\n{\n\t/// <summary>x</summary>\n\tpublic IGovernanceBuilder RemoveGovernance(Action<int> configure) => builder;\n} }", "RemoveGovernance")]
	[InlineData("static class X { internal static IGovernanceBuilder UpdateResilience(this IGovernanceBuilder builder) => builder; }", "UpdateResilience")]
	[InlineData("// public static IGovernanceBuilder AddGovernance(this IGovernanceBuilder builder)\npublic static class X { }", "")]
	[InlineData("public static class X { /* public IGovernanceBuilder AddResilience() */ }", "")]
	[InlineData("public static class X { const string T = \"public static IGovernanceBuilder AddGovernance(this IGovernanceBuilder b)\"; }", "")]
	[InlineData("public static class X { void Y(IGovernanceBuilder builder) { _ = builder.AddGovernance(); } }", "")]
	[InlineData("public static class X { public static IGovernanceBuilder AddTokenBucket(this IGovernanceBuilder builder) => builder; }", "")]
	public void TheDeclarationScan_FindsAnAggregateWhereverItIsDeclared_AndNothingElse(string source, string expected)
	{
		// Act
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(expected);
		string[] found = DeclaredAggregates(source);

		// Assert
		string[] wanted = expected.Length == 0 ? [] : [expected];
		Assert.Equal(wanted, found);
	}

	/// <summary>
	/// Verifies, from the compiled package, that the verbs it exports are the ones its guards and its connect retry need, and that no exported static method has the name of an aggregate.
	/// </summary>
	[Fact]
	public void TheExportedVerbsOfThePackage_IncludeNoAggregate()
	{
		// Act
		string[] exported = [.. typeof(TokenBucketBuilderExtensions).Assembly.GetExportedTypes()
			.SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
			.Select(static method => method.Name)
			.Distinct(StringComparer.Ordinal)
			.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			["AddCircuitBreaker", "AddLockoutGuard", "AddTokenBucket", "RemoveCircuitBreaker", "RemoveLockoutGuard", "RemoveTokenBucket", "UpdateCircuitBreaker", "UpdateConnectRetry", "UpdateLockoutGuard", "UpdateTokenBucket", "UseConnectRetryPolicy"],
			exported);
		Assert.Empty(exported.Intersect(_forbiddenAggregates));
	}
}
