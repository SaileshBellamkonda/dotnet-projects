// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Tests for <see cref="AddMissingEffectCodeFixProvider"/> in an in-memory workspace.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class AddMissingEffectCodeFixTests
{
	private const string HEADER = """
		using System;
		using GoldBull.AgentDotNet.Annotations;

		""";

	[Theory]
	[InlineData("EffectKinds.None", "EffectKinds.Randomness")]
	[InlineData("EffectKinds.Clock", "EffectKinds.Clock | EffectKinds.Randomness")]
	[InlineData("EffectKinds.Clock | EffectKinds.Database", "EffectKinds.Clock | EffectKinds.Database | EffectKinds.Randomness")]
	public async Task Fix_AddsTheKindAndKeepsTheOthers(string before, string after)
	{
		string fixedSource = await FixFirstAsync($$"""
			public sealed class Order
			{
				[Effects({{before}})]
				public Guid Create() => Guid.NewGuid();
			}
			""");

		Assert.Contains($"[Effects({after})]", fixedSource, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Fix_DeclarationOnTheType_IsTheOneChanged()
	{
		string fixedSource = await FixFirstAsync("""
			[Effects(EffectKinds.Clock)]
			public sealed class Order
			{
				public Guid Create() => Guid.NewGuid();
			}
			""");

		Assert.Contains("[Effects(EffectKinds.Clock | EffectKinds.Randomness)]", fixedSource, StringComparison.Ordinal);
		Assert.Single(fixedSource.Split("[Effects(").Skip(1));
	}

	[Fact]
	public async Task FixAll_SeveralUsesUnderOneDeclaration_AddsEveryKind()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using AdhocWorkspace workspace = new();
		Document document = AddDocument(workspace, """
			[Effects(EffectKinds.None)]
			public sealed class Order
			{
				public Guid Create() => Guid.NewGuid();

				public DateTime Stamp() => DateTime.UtcNow;

				public DateTime Again() => DateTime.Now;
			}
			""");
		ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(document, cancellationToken);
		AddMissingEffectCodeFixProvider provider = new();
		FixAllContext context = new(
			document,
			provider,
			FixAllScope.Document,
			AddMissingEffectCodeFixProvider.EQUIVALENCE_KEY,
			provider.FixableDiagnosticIds,
			new FixedDiagnostics(diagnostics),
			cancellationToken);

		FixAllProvider? fixAll = provider.GetFixAllProvider();
		Assert.NotNull(fixAll);
		CodeAction? action = await fixAll.GetFixAsync(context);

		Assert.NotNull(action);
		string fixedSource = await ApplyAsync(action, document.Id, cancellationToken);
		Assert.Contains("[Effects(EffectKinds.Clock | EffectKinds.Randomness)]", fixedSource, StringComparison.Ordinal);
	}

	private static Document AddDocument(AdhocWorkspace workspace, string source)
	{
		ProjectId projectId = ProjectId.CreateNewId();
		DocumentId documentId = DocumentId.CreateNewId(projectId);
		string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
		Solution solution = workspace.CurrentSolution
			.AddProject(ProjectInfo.Create(
				projectId,
				VersionStamp.Create(),
				"Fix",
				"Fix",
				LanguageNames.CSharp,
				compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
				metadataReferences: trusted.Split(System.IO.Path.PathSeparator).Select(static path => MetadataReference.CreateFromFile(path))))
			.AddDocument(documentId, "File.cs", SourceText.From(HEADER + source), filePath: "/src/File.cs");

		return solution.GetDocument(documentId)!;
	}

	private static async Task<ImmutableArray<Diagnostic>> DiagnoseAsync(Document document, CancellationToken cancellationToken)
	{
		Compilation compilation = (await document.Project.GetCompilationAsync(cancellationToken))!;

		return await compilation
			.WithAnalyzers([new EffectAnalyzer()], new AnalyzerOptions([]))
			.GetAnalyzerDiagnosticsAsync(cancellationToken);
	}

	private static async Task<string> FixFirstAsync(string source)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using AdhocWorkspace workspace = new();
		Document document = AddDocument(workspace, source);
		Diagnostic diagnostic = (await DiagnoseAsync(document, cancellationToken))[0];
		List<CodeAction> actions = [];

		await new AddMissingEffectCodeFixProvider().RegisterCodeFixesAsync(
			new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), cancellationToken));

		return await ApplyAsync(Assert.Single(actions), document.Id, cancellationToken);
	}

	private static async Task<string> ApplyAsync(CodeAction action, DocumentId documentId, CancellationToken cancellationToken)
	{
		ImmutableArray<CodeActionOperation> operations = await action.GetOperationsAsync(cancellationToken);
		Solution changed = Assert.Single(operations.OfType<ApplyChangesOperation>()).ChangedSolution;

		return (await changed.GetDocument(documentId)!.GetTextAsync(cancellationToken)).ToString();
	}

	private sealed class FixedDiagnostics(ImmutableArray<Diagnostic> diagnostics) : FixAllContext.DiagnosticProvider
	{
		public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
			Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);

		public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken) =>
			Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);

		public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
			Task.FromResult<IEnumerable<Diagnostic>>([]);
	}
}
