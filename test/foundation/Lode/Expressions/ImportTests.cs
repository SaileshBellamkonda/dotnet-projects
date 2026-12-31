// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Testing;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Host functions and imports.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ImportTests
{
	/// <summary>A registered function is called.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-001")]
	public Task Evaluate_ShouldCallAHostFunction()
	{
		LodeEvaluationOptions options = new()
		{
			HostFunctions = Evaluation.Functions("host.env", static (_, _) => ValueTask.FromResult<LodeNode>(new LodeString("prod"))),
		};
		return Evaluation.AssertDataAsync(
			"env: (host.env(\"DEPLOY_ENV\") ?? \"dev\")\nreplicas: (env == \"prod\" ? 3 : 1)",
			"env: \"prod\"\nreplicas: 3",
			options);
	}

	/// <summary>A name without the host prefix is refused.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[Trait("Case", "TC-IMPORT-002")]
	[InlineData("env")]
	[InlineData("host.")]
	[InlineData("len")]
	public void Register_ShouldRefuseANameWithoutTheHostPrefix(string name)
	{
		// Arrange
		LodeHostFunctions functions = new();

		// Act
		Exception? exception = Record.Exception(() => functions.Register(name, static (_, _) => ValueTask.FromResult<LodeNode>(new LodeNull())));

		// Assert
		Assert.IsType<ArgumentException>(exception, exactMatch: false);
	}

	/// <summary>A function that is not registered is refused, also in a skipped branch.</summary>
	/// <param name="document">The document.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-IMPORT-003")]
	[InlineData("a: (host.env(\"X\"))", 5)]
	[InlineData("a: (false ? host.env(\"X\") : 1)", 13)]
	public Task Evaluate_ShouldRefuseAnUnregisteredFunction(string document, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0405", 1, column);

	/// <summary>A function that fails is reported without its failure text.</summary>
	/// <param name="throws">Whether the function throws; otherwise it returns no value.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-IMPORT-004")]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Evaluate_ShouldHideTheFailureOfAFunction(bool throws)
	{
		// Arrange
		LodeHostFunction function = throws
			? static (_, _) => throw new InvalidOperationException("secret-token")
			: static (_, _) => ValueTask.FromResult<LodeNode>(null!); // A function that breaks the contract of the delegate.
		LodeEvaluationOptions options = new() { HostFunctions = Evaluation.Functions("host.f", function) };

		// Act
		LodeDiagnostic diagnostic = await Evaluation.AssertCodeAsync("a: (host.f())", "GBLD0415", options);

		// Assert
		Assert.DoesNotContain("secret-token", diagnostic.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-token", diagnostic.Excerpt, StringComparison.Ordinal);
	}

	/// <summary>What a function returns counts towards the limits.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-005")]
	public Task Evaluate_ShouldBoundWhatAFunctionReturns()
	{
		LodeEvaluationOptions options = new()
		{
			Limits = new LodeLimits { MaxStringBytes = 4 },
			HostFunctions = Evaluation.Functions("host.f", static (_, _) => ValueTask.FromResult<LodeNode>(new LodeString("abcde"))),
		};
		return Evaluation.AssertCodeAsync("a: (host.f())", "GBLD0013", options);
	}

	/// <summary>The time of host functions is bounded, and the token is cancelled.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-006")]
	public async Task Evaluate_ShouldCancelASlowFunction()
	{
		// Arrange
		bool cancelled = false;
		LodeEvaluationOptions options = new()
		{
			Limits = new LodeLimits { HostTimeout = TimeSpan.FromMilliseconds(100) },
			HostFunctions = Evaluation.Functions("host.slow", (_, token) => WaitForCancellationAsync(() => cancelled = true, token)),
		};

		// Act
		await Evaluation.AssertErrorAsync("a: (host.slow())", "GBLD0029", 1, 5, options);

		// Assert
		Assert.True(cancelled);
	}

	/// <summary>An import binds the evaluated value, which is left out.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-007")]
	public Task Evaluate_ShouldBindTheEvaluatedImport()
		=> Evaluation.AssertDataAsync(
			"import \"./defaults.lode\" as d\nservice { ...d; name: \"o\" }",
			"service: { port: 81; name: \"o\" }",
			Imports(Resolver(("./defaults.lode", "port: (80 + 1)"))));

	/// <summary>A reference that cannot be loaded is reported at it.</summary>
	/// <param name="registered">Whether a resolver is registered.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-IMPORT-008")]
	[InlineData(false)]
	[InlineData(true)]
	public Task Evaluate_ShouldReportAnImportThatCannotBeResolved(bool registered)
		=> Evaluation.AssertErrorAsync(
			"import \"a.lode\" as a",
			"GBLD0410",
			1,
			8,
			Imports(registered ? Resolver(("a.lode", null)) : null));

	/// <summary>A reference outside the allow-list is blocked and nothing is loaded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-009")]
	public async Task Evaluate_ShouldBlockAReferenceOutsideTheAllowList()
	{
		// Arrange
		FakeImportResolver resolver = new();

		// Act
		await Evaluation.AssertErrorAsync("import \"a.lode\" as a", "GBLD0413", 1, 8, Imports(resolver));

		// Assert
		Assert.Empty(resolver.Loads);
	}

	/// <summary>An imported document sees no name of the importer.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-010")]
	public async Task Evaluate_ShouldNotShowTheImporterToAnImport()
	{
		// Act
		LodeDiagnostic diagnostic = await Evaluation.AssertCodeAsync(
			"x: 1\nimport \"b.lode\" as b",
			"GBLD0401",
			Imports(Resolver(("b.lode", "v: (x)"))));

		// Assert
		Assert.Equal("b.lode", diagnostic.Source);
	}

	/// <summary>Only the data of an import is visible.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-011")]
	public Task Evaluate_ShouldShowOnlyTheDataOfAnImport()
		=> Evaluation.AssertCodeAsync(
			"import \"b.lode\" as b\nv: (b.h)",
			"GBLD0408",
			Imports(Resolver(("b.lode", "let h: 1\nk: 2"))));

	/// <summary>An import cycle is refused.</summary>
	/// <param name="document">The document.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-IMPORT-012")]
	[InlineData("import \"b.lode\" as b")]
	[InlineData("import \"a.lode\" as a2")]
	public Task Evaluate_ShouldRefuseAnImportCycle(string document)
	{
		LodeEvaluationOptions options = new()
		{
			SourceName = "a.lode",
			ImportResolver = Resolver(("a.lode", "import \"b.lode\" as b"), ("b.lode", "import \"a.lode\" as a")),
		};
		return Evaluation.AssertCodeAsync(document, "GBLD0411", options);
	}

	/// <summary>The number of imports is bounded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-013")]
	public async Task Evaluate_ShouldBoundTheNumberOfImports()
	{
		// Arrange
		FakeImportResolver resolver = Resolver(("a.lode", "k: 1"));
		LodeEvaluationOptions options = new() { Limits = new LodeLimits { MaxImports = 2 }, ImportResolver = resolver };

		// Act
		LodeDiagnostic diagnostic = await Evaluation.AssertCodeAsync(
			"import \"a.lode\" as a\nimport \"a.lode\" as b\nimport \"a.lode\" as c",
			"GBLD0017",
			options);

		// Assert
		Assert.Equal((3, 1), (diagnostic.Line, diagnostic.Column));
		Assert.InRange(resolver.Loads.Count, 0, 2);
	}

	/// <summary>The depth of imports is bounded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-014")]
	public async Task Evaluate_ShouldBoundTheDepthOfImports()
	{
		// Arrange
		FakeImportResolver resolver = Resolver(("a.lode", "import \"b.lode\" as b"), ("b.lode", "import \"c.lode\" as c"), ("c.lode", "k: 1"));
		LodeEvaluationOptions options = new() { Limits = new LodeLimits { MaxImportDepth = 2 }, ImportResolver = resolver };

		// Act
		await Evaluation.AssertCodeAsync("import \"a.lode\" as a", "GBLD0018", options);

		// Assert
		Assert.DoesNotContain("c.lode", resolver.Loads);
	}

	/// <summary>The bytes of all inputs are bounded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-015")]
	public async Task Evaluate_ShouldBoundTheBytesOfAllInputs()
	{
		// Arrange
		LodeEvaluationOptions options = new()
		{
			Limits = new LodeLimits { MaxTotalBytes = 100 },
			ImportResolver = Resolver(("a.lode", "k: \"" + new string('x', 196) + "\"")),
		};

		// Act
		LodeDiagnostic diagnostic = await Evaluation.AssertCodeAsync("import \"a.lode\" as a", "GBLD0019", options);

		// Assert
		Assert.Equal((1, 1), (diagnostic.Line, diagnostic.Column));
	}

	/// <summary>A resolver is told the most bytes that the evaluator accepts for one document.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-017")]
	public async Task Evaluate_ShouldTellTheResolverTheMostBytes()
	{
		// Arrange
		FakeImportResolver resolver = Resolver(("a.lode", "k: \"" + new string('x', 145) + "\""), ("b.lode", "k: 1"));
		LodeEvaluationOptions options = new()
		{
			Limits = new LodeLimits { MaxDocumentBytes = 200, MaxTotalBytes = 300 },
			ImportResolver = resolver,
		};

		// Act
		await LodeEvaluator.EvaluateAsync(
			Encoding.UTF8.GetBytes("import \"a.lode\" as a\nimport \"b.lode\" as b"),
			options,
			TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([200, 109], resolver.MaxBytes);
	}

	/// <summary>An answer above the limit of a document is refused as that, before it counts towards the total.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-017")]
	public async Task Evaluate_ShouldRefuseAnAnswerAboveTheMostBytes()
	{
		// Arrange
		LodeEvaluationOptions options = new()
		{
			Limits = new LodeLimits { MaxDocumentBytes = 100, MaxTotalBytes = 300 },
			ImportResolver = Resolver(("a.lode", "k: \"" + new string('x', 395) + "\"")),
		};

		// Act
		LodeDiagnostic diagnostic = await Evaluation.AssertCodeAsync("import \"a.lode\" as a", "GBLD0010", options);

		// Assert
		Assert.Equal("a.lode", diagnostic.Source);
	}

	/// <summary>The time of resolvers is bounded, and the token is cancelled.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-016")]
	public async Task Evaluate_ShouldCancelASlowResolver()
	{
		// Arrange
		FakeImportResolver resolver = new() { Waits = true };
		resolver.Documents.Add("a.lode", "k: 1");
		LodeEvaluationOptions options = new()
		{
			Limits = new LodeLimits { ResolveTimeout = TimeSpan.FromMilliseconds(100) },
			ImportResolver = resolver,
		};

		// Act
		await Evaluation.AssertErrorAsync("import \"a.lode\" as a", "GBLD0025", 1, 8, options);

		// Assert
		Assert.True(resolver.Cancelled);
	}

	private static FakeImportResolver Resolver(params (string Reference, string? Document)[] documents)
	{
		FakeImportResolver resolver = new();
		foreach ((string reference, string? document) in documents)
		{
			resolver.Documents.Add(reference, document);
		}

		return resolver;
	}

	private static LodeEvaluationOptions Imports(ILodeImportResolver? resolver)
		=> new() { ImportResolver = resolver };

	// Waits until the evaluation gives up, and reports that it did.
	private static async ValueTask<LodeNode> WaitForCancellationAsync(Action onCancelled, CancellationToken cancellationToken)
	{
		try
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			onCancelled();
			throw;
		}

		return new LodeNull();
	}
}
