// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// Which code the rules apply to: every member of a type that derives from <c>WorkflowDefinition</c>, every method with a
/// <c>WorkflowRunContext</c> parameter, and the lambdas and local functions inside them. Steps and entities are left out.
/// Each test marks places with <c>Marks.Probe</c> and asks the scope about each mark.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowScopeTests
{
	private const string MARKS = """

		public static class Marks
		{
			public static int Probe(string name) => 0;
		}
		""";

	/// <summary>
	/// Every kind of member of a workflow type is workflow code, as are the lambdas and local functions in it.
	/// </summary>
	[Fact]
	public void MembersOfAWorkflowType_AreInScope()
	{
		IReadOnlyList<string> inScope = MarksInScope("""
			public sealed class Order : WorkflowBase<Payload, Answer>
			{
				private readonly int _field = Marks.Probe("field initializer");

				public Order() => Marks.Probe("constructor");

				private int Property => Marks.Probe("property");

				private static void Helper() => Marks.Probe("helper");

				protected override Task<Answer> ExecuteAsync(WorkflowRunContext context, Payload input)
				{
					Marks.Probe("execute");
					Action lambda = () => Marks.Probe("lambda");
					void Local() => Marks.Probe("local function");
					return Task.FromResult(new Answer());
				}
			}

			public sealed class Raw : WorkflowDefinition
			{
				public override Task<string?> Execute(WorkflowRunContext context, string? input)
				{
					Marks.Probe("definition");
					return Task.FromResult(input);
				}
			}
			""");

		Assert.Equal(
			["field initializer", "constructor", "property", "helper", "execute", "lambda", "local function", "definition"],
			inScope);
	}

	/// <summary>
	/// A method with a context parameter is workflow code wherever it stands, and so are a lambda and a local function
	/// that take one.
	/// </summary>
	[Fact]
	public void CodeWithAContextParameter_IsInScope()
	{
		IReadOnlyList<string> inScope = MarksInScope("""
			public static class Helpers
			{
				public static void Wait(WorkflowRunContext context)
				{
					Marks.Probe("method");
					Action lambda = () => Marks.Probe("lambda");
					void Local() => Marks.Probe("local function");
				}

				public static void Outside()
				{
					Marks.Probe("outside");
					void Local(WorkflowRunContext context) => Marks.Probe("local function with context");
					Action<WorkflowRunContext> lambda = context => Marks.Probe("lambda with context");
				}
			}

			public sealed class Annotated
			{
				[Workflow(Name = "Annotated", Version = "1.0")]
				public Task<string> Run(WorkflowRunContext context, string input)
				{
					Marks.Probe("annotated workflow");
					return Task.FromResult(input);
				}
			}
			""");

		Assert.Equal(
			["method", "lambda", "local function", "local function with context", "lambda with context", "annotated workflow"],
			inScope);
	}

	/// <summary>
	/// Steps, entities and ordinary classes are not workflow code. A step method stays a step inside a workflow class.
	/// </summary>
	[Fact]
	public void StepsEntitiesAndOrdinaryCode_AreNotInScope()
	{
		IReadOnlyList<string> inScope = MarksInScope("""
			public sealed class Charge : StepBase<Payload, Answer>
			{
				protected override Task<Answer> RunAsync(StepRunContext context, Payload input)
				{
					Marks.Probe("step");
					return Task.FromResult(new Answer());
				}
			}

			public sealed class Steps
			{
				[Step(Name = "Send", Version = "1.0")]
				public void Send() => Marks.Probe("step method");
			}

			public sealed class State;

			public sealed class Counter : EntityBase<State>
			{
				protected override Task<object?> ExecuteOperationAsync(string operationName, string? input)
				{
					Marks.Probe("entity");
					return Task.FromResult<object?>(null);
				}
			}

			public sealed class Ordinary
			{
				private readonly int _field = Marks.Probe("ordinary field");

				public void Run()
				{
					Action lambda = () => Marks.Probe("ordinary lambda");
				}
			}

			public sealed class Mixed : WorkflowBase<Payload, Answer>
			{
				[Step(Name = "Audit", Version = "1.0")]
				public void Audit()
				{
					Action lambda = () => Marks.Probe("step method in a workflow");
				}

				protected override Task<Answer> ExecuteAsync(WorkflowRunContext context, Payload input)
					=> Task.FromResult(new Answer());
			}
			""");

		Assert.Empty(inScope);
	}

	/// <summary>
	/// A class or struct nested in a workflow that holds the context is part of the workflow, as the push run of the
	/// NetTiller configuration workflow is. Other nested types, and step code, are not.
	/// </summary>
	[Fact]
	public void NestedHelpersThatHoldTheContext_AreInScope()
	{
		IReadOnlyList<string> inScope = MarksInScope("""
			public sealed class Order : WorkflowBase<Payload, Answer>
			{
				protected override Task<Answer> ExecuteAsync(WorkflowRunContext context, Payload input)
					=> Task.FromResult(new Answer());

				private sealed class Run
				{
					private readonly WorkflowRunContext _context;

					public Run(WorkflowRunContext context) => _context = context;

					public void Guard()
					{
						Marks.Probe("field holder");
						Action lambda = () => Marks.Probe("lambda in a holder");
					}

					[Step(Name = "Send", Version = "1.0")]
					public void Send() => Marks.Probe("step method in a holder");

					private sealed class Inner
					{
						public void Go() => Marks.Probe("nested in a holder");
					}
				}

				private sealed class Primary(WorkflowRunContext context)
				{
					public DateTime Now => context.CurrentUtcDateTime;

					public void Go() => Marks.Probe("primary constructor holder");
				}

				private class Base
				{
					protected WorkflowRunContext? Context { get; set; }
				}

				private sealed class Derived : Base
				{
					public void Go() => Marks.Probe("inherited holder");
				}

				private sealed class Unrelated
				{
					public void Go() => Marks.Probe("unrelated nested type");
				}

				private sealed class Charge : StepBase<Payload, Answer>
				{
					protected override Task<Answer> RunAsync(StepRunContext context, Payload input)
					{
						Marks.Probe("nested step");
						return Task.FromResult(new Answer());
					}
				}

				[Step(Name = "Audit", Version = "1.0")]
				private sealed class Audit
				{
					private WorkflowRunContext? _context;

					public void Go() => Marks.Probe("nested step class");
				}
			}
			""");

		Assert.Equal(
			["field holder", "lambda in a holder", "nested in a holder", "primary constructor holder", "inherited holder"],
			inScope);
	}

	/// <summary>
	/// A compilation that does not reference GoldBull.Workflow has no workflow code.
	/// </summary>
	[Fact]
	public void CompilationWithoutTheWorkflowPackage_HasNoScope()
	{
		CSharpCompilation compilation = AnalyzerHarness.CreateCompilation(
			"public sealed class Ordinary;",
			static file => !file.StartsWith("GoldBull.", StringComparison.Ordinal));

		Assert.Null(WorkflowScope.TryCreate(compilation));
	}

	private static List<string> MarksInScope(string source)
	{
		CSharpCompilation compilation = AnalyzerHarness.CreateSourceCompilation(source + MARKS, TestContext.Current.CancellationToken);
		WorkflowScope? scope = WorkflowScope.TryCreate(compilation);
		Assert.NotNull(scope);

		SyntaxTree tree = compilation.SyntaxTrees[0];
		SemanticModel model = compilation.GetSemanticModel(tree);
		List<string> inScope = [];

		foreach (InvocationExpressionSyntax invocation in tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<InvocationExpressionSyntax>())
		{
			if (invocation.Expression.ToString() != "Marks.Probe")
			{
				continue;
			}

			// The member an analyzer action gets: lambdas and local functions belong to the member around them.
			ISymbol? member = model.GetEnclosingSymbol(invocation.SpanStart, TestContext.Current.CancellationToken);

			while (member is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction })
			{
				member = member.ContainingSymbol;
			}

			IOperation? operation = model.GetOperation(invocation, TestContext.Current.CancellationToken);

			if (scope.Contains(operation!, member!))
			{
				inScope.Add(((LiteralExpressionSyntax)invocation.ArgumentList.Arguments[0].Expression).Token.ValueText);
			}
		}

		return inScope;
	}
}
