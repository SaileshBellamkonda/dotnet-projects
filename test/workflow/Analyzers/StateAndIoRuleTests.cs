// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// The rules about what lies outside the recorded history: access to files, the network, databases, processes, the
/// console and the environment (GBWF007), static state (GBWF008) and values that differ per process (GBWF009). The
/// types of GBWF007 are a list; other types of the same namespaces are not judged.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StateAndIoRuleTests
{
	/// <summary>
	/// Static members of every kind, and methods that hand out objects a statement cannot create.
	/// </summary>
	private const string MEMBERS = """
		private const int LIMIT = 3;
		private static int Counter;
		private static readonly string Fixed = "a";
		private static readonly int[] Table = [1];
		private static readonly List<int> Cache = [];
		private static readonly Queue<int> Waiting = new();
		private static readonly System.Collections.Immutable.ImmutableArray<int> Values = [1];
		private static readonly System.Collections.Frozen.FrozenSet<int> Allowed = System.Collections.Frozen.FrozenSet<int>.Empty;
		private static readonly IReadOnlyList<int> Listed = [1];
		private static readonly Func<int> Factory = () => 1;
		private static readonly Options Defaults = new(3);
		private static readonly Holder Held = new();

		private static string Setting { get; set; } = "";
		private static string Name { get; } = "n";
		private static List<string> Names { get; } = [];
		private static string Computed => "c";
		private static event EventHandler? Changed;

		private static int Twice(int value) => value * 2;
		private static System.Net.Http.HttpClient Client() => throw new NotSupportedException();
		private static System.Data.Common.DbConnection Connection() => throw new NotSupportedException();
		private static System.Data.Common.DbCommand Command() => throw new NotSupportedException();
		private static System.Diagnostics.Process Current() => throw new NotSupportedException();

		private sealed record Options(int Retries);

		private sealed class Holder
		{
			public int Value;
		}
		""";

	/// <summary>
	/// Each listed construct in workflow code is reported once, at its use.
	/// </summary>
	/// <param name="statement">The statement in the workflow.</param>
	/// <param name="id">The expected diagnostic id.</param>
	/// <param name="code">The source text the diagnostic points at.</param>
	[Theory]
	[InlineData("string value = System.IO.File.ReadAllText(\"a\");", "GBWF007", "System.IO.File.ReadAllText(\"a\")")]
	[InlineData("bool value = System.IO.File.Exists(\"a\");", "GBWF007", "System.IO.File.Exists(\"a\")")]
	[InlineData("System.IO.Directory.CreateDirectory(\"a\");", "GBWF007", "System.IO.Directory.CreateDirectory(\"a\")")]
	[InlineData("var value = new System.Net.Http.HttpClient();", "GBWF007", "new System.Net.Http.HttpClient()")]
	[InlineData("var value = Client().GetStringAsync(\"a\");", "GBWF007", "Client().GetStringAsync(\"a\")")]
	[InlineData("var value = new System.Net.Sockets.Socket(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);", "GBWF007", "new System.Net.Sockets.Socket(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp)")]
	[InlineData("Connection().Open();", "GBWF007", "Connection().Open()")]
	[InlineData("int value = Command().ExecuteNonQuery();", "GBWF007", "Command().ExecuteNonQuery()")]
	[InlineData("var value = System.Diagnostics.Process.Start(\"a\");", "GBWF007", "System.Diagnostics.Process.Start(\"a\")")]
	[InlineData("var value = System.Diagnostics.Process.GetCurrentProcess();", "GBWF007", "System.Diagnostics.Process.GetCurrentProcess()")]
	[InlineData("int value = Current().ExitCode;", "GBWF007", "Current().ExitCode")]
	[InlineData("Console.WriteLine(\"a\");", "GBWF007", "Console.WriteLine(\"a\")")]
	[InlineData("Console.Out.WriteLine(\"a\");", "GBWF007", "Console.Out")]
	[InlineData("string? value = Environment.GetEnvironmentVariable(\"a\");", "GBWF007", "Environment.GetEnvironmentVariable(\"a\")")]
	[InlineData("string value = Environment.MachineName;", "GBWF007", "Environment.MachineName")]
	[InlineData("var value = new System.IO.FileStream(\"a\", System.IO.FileMode.Open);", "GBWF007", "new System.IO.FileStream(\"a\", System.IO.FileMode.Open)")]
	[InlineData("bool value = new System.IO.FileInfo(\"a\").Exists;", "GBWF007", "new System.IO.FileInfo(\"a\").Exists")]
	[InlineData("long value = new System.IO.FileInfo(\"a\").Length;", "GBWF007", "new System.IO.FileInfo(\"a\").Length")]
	[InlineData("new System.IO.FileInfo(\"a\").Delete();", "GBWF007", "new System.IO.FileInfo(\"a\").Delete()")]
	[InlineData("var value = new System.IO.DirectoryInfo(\"a\").GetFiles();", "GBWF007", "new System.IO.DirectoryInfo(\"a\").GetFiles()")]
	[InlineData("var value = new System.IO.StreamReader(\"a\");", "GBWF007", "new System.IO.StreamReader(\"a\")")]
	[InlineData("var value = new System.IO.StreamWriter(\"a\");", "GBWF007", "new System.IO.StreamWriter(\"a\")")]
	[InlineData("var value = new System.Net.Sockets.TcpClient();", "GBWF007", "new System.Net.Sockets.TcpClient()")]
	[InlineData("var value = new System.Net.Sockets.UdpClient();", "GBWF007", "new System.Net.Sockets.UdpClient()")]
	[InlineData("var value = System.Net.Dns.GetHostName();", "GBWF007", "System.Net.Dns.GetHostName()")]
	[InlineData("int value = StringComparer.Ordinal.GetHashCode(\"a\");", "GBWF009", "StringComparer.Ordinal.GetHashCode(\"a\")")]
	[InlineData("int value = StringComparer.OrdinalIgnoreCase.GetHashCode((object)\"a\");", "GBWF009", "StringComparer.OrdinalIgnoreCase.GetHashCode((object)\"a\")")]
	[InlineData("int value = EqualityComparer<string>.Default.GetHashCode(\"a\");", "GBWF009", "EqualityComparer<string>.Default.GetHashCode(\"a\")")]
	[InlineData("int value = ((IEqualityComparer<string>)StringComparer.Ordinal).GetHashCode(\"a\");", "GBWF009", "((IEqualityComparer<string>)StringComparer.Ordinal).GetHashCode(\"a\")")]
	[InlineData("Counter = 1;", "GBWF008", "Counter")]
	[InlineData("Counter++;", "GBWF008", "Counter")]
	[InlineData("Counter += 1;", "GBWF008", "Counter")]
	[InlineData("bool parsed = int.TryParse(\"1\", out Counter);", "GBWF008", "Counter")]
	[InlineData("(Counter, _) = (1, 2);", "GBWF008", "Counter")]
	[InlineData("int value = Counter;", "GBWF008", "Counter")]
	[InlineData("int value = Table[0];", "GBWF008", "Table")]
	[InlineData("Cache.Add(1);", "GBWF008", "Cache")]
	[InlineData("int value = Waiting.Count;", "GBWF008", "Waiting")]
	[InlineData("int value = Held.Value;", "GBWF008", "Held")]
	[InlineData("string value = Setting;", "GBWF008", "Setting")]
	[InlineData("Setting = \"b\";", "GBWF008", "Setting")]
	[InlineData("Setting ??= \"b\";", "GBWF008", "Setting")]
	[InlineData("int value = Names.Count;", "GBWF008", "Names")]
	[InlineData("Changed += null;", "GBWF008", "Changed")]
	[InlineData("var value = System.Globalization.CultureInfo.CurrentCulture;", "GBWF008", "System.Globalization.CultureInfo.CurrentCulture")]
	[InlineData("int value = input.ToString().GetHashCode();", "GBWF009", "input.ToString().GetHashCode()")]
	[InlineData("int value = \"a\".GetHashCode(StringComparison.Ordinal);", "GBWF009", "\"a\".GetHashCode(StringComparison.Ordinal)")]
	[InlineData("int value = string.GetHashCode(\"a\".AsSpan());", "GBWF009", "string.GetHashCode(\"a\".AsSpan())")]
	[InlineData("int value = HashCode.Combine(1, 2);", "GBWF009", "HashCode.Combine(1, 2)")]
	[InlineData("int value = new HashCode().ToHashCode();", "GBWF009", "new HashCode().ToHashCode()")]
	[InlineData("int value = Environment.ProcessId;", "GBWF009", "Environment.ProcessId")]
	[InlineData("int value = Environment.CurrentManagedThreadId;", "GBWF009", "Environment.CurrentManagedThreadId")]
	[InlineData("int value = Thread.CurrentThread.ManagedThreadId;", "GBWF009", "Thread.CurrentThread.ManagedThreadId")]
	[InlineData("int value = Thread.GetCurrentProcessorId();", "GBWF009", "Thread.GetCurrentProcessorId()")]
	[InlineData("int value = Current().Id;", "GBWF009", "Current().Id")]
	public async Task ListedConstruct_InWorkflow_IsReportedAtItsUse(string statement, string id, string code)
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			AnalyzerHarness.InWorkflow(statement, MEMBERS),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Finding finding = Assert.Single(findings);
		Assert.Equal((id, code), (finding.Id, finding.Code));
	}

	/// <summary>
	/// The message of each rule names what to do instead.
	/// </summary>
	/// <param name="statement">The statement in the workflow.</param>
	/// <param name="message">The expected message.</param>
	[Theory]
	[InlineData("Console.WriteLine(1);", "'Console.WriteLine' reaches outside the workflow; do it in a step")]
	[InlineData("Counter = 1;", "'Order.Counter' is static state that can differ on replay; pass the value in as input or as a step result")]
	[InlineData("int value = Environment.ProcessId;", "'Environment.ProcessId' differs from process to process; use context.HashAsync for a value that stays the same")]
	public async Task Message_NamesTheSubstitute(string statement, string message)
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			AnalyzerHarness.InWorkflow(statement, MEMBERS),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(message, Assert.Single(findings).Message);
	}

	/// <summary>
	/// Constants, static state that cannot change, static methods, path string work and members that reach nothing are
	/// not reported.
	/// </summary>
	/// <param name="statement">The statement in the workflow.</param>
	[Theory]
	[InlineData("int value = LIMIT;")]
	[InlineData("string value = Fixed;")]
	[InlineData("int value = Values[0];")]
	[InlineData("bool value = Allowed.Contains(1);")]
	[InlineData("int value = Listed[0];")]
	[InlineData("int value = Factory();")]
	[InlineData("int value = Defaults.Retries;")]
	[InlineData("string value = Name + Computed + string.Empty;")]
	[InlineData("int value = Twice(1) + nameof(Counter).Length;")]
	[InlineData("var value = (TimeSpan.Zero, Guid.Empty, StringComparer.Ordinal, System.Globalization.CultureInfo.InvariantCulture, Task.CompletedTask);")]
	[InlineData("string value = System.IO.Path.Combine(\"a\", System.IO.Path.GetFileName(\"b\"));")]
	[InlineData("string value = Environment.NewLine;")]
	[InlineData("int value = 1.GetHashCode();")]
	[InlineData("var value = Client().BaseAddress;")]
	[InlineData("string value = Client().ToString()!;")]
	[InlineData("var value = new System.Net.Http.HttpRequestMessage();")]
	[InlineData("string value = new System.IO.FileInfo(\"a\").Name + new System.IO.DirectoryInfo(\"b\").FullName;")]
	[InlineData("var value = new System.IO.StreamReader(new System.IO.MemoryStream()).ReadToEnd();")]
	[InlineData("int value = EqualityComparer<int>.Default.GetHashCode(1);")]
	[InlineData("bool value = StringComparer.Ordinal.Equals(\"a\", \"b\");")]
	public async Task SafeConstruct_InWorkflow_IsNotReported(string statement)
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			AnalyzerHarness.InWorkflow(statement, MEMBERS),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(findings);
	}

	/// <summary>
	/// An extension method on a listed type reaches outside too, also through an interface of it.
	/// </summary>
	[Fact]
	public async Task ExtensionMethodOnAConnection_InWorkflow_IsReported()
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			"""
			public static class Queries
			{
				public static void Query(this System.Data.IDbConnection connection)
				{
				}
			}

			public static class Helpers
			{
				public static void Load(WorkflowRunContext context, System.Data.Common.DbConnection connection) => connection.Query();
			}
			""",
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Finding finding = Assert.Single(findings);
		Assert.Equal(("GBWF007", "connection.Query()"), (finding.Id, finding.Code));
	}

	/// <summary>
	/// Setting static state up in its initializer or in the static constructor is not a write of the workflow.
	/// </summary>
	[Fact]
	public async Task StaticInitialization_IsNotReported()
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			AnalyzerHarness.InWorkflow(
				string.Empty,
				"""
				private static int Counter = 1;

				static Order() => Counter = 2;
				"""),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(findings);
	}

	/// <summary>
	/// A serializer context fills its members on first use, which changes nothing a workflow can observe. The class has
	/// the shape the JSON source generator writes: a default instance and lazily filled type information.
	/// </summary>
	[Fact]
	public async Task SerializerContext_IsNotReported()
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			"""
			public sealed class Context : System.Text.Json.Serialization.JsonSerializerContext
			{
				private System.Text.Json.Serialization.Metadata.JsonTypeInfo<Payload>? _payload;

				public Context()
					: base(null)
				{
				}

				public static Context Default { get; } = new();

				public System.Text.Json.Serialization.Metadata.JsonTypeInfo<Payload> PayloadInfo => _payload ??= null!;

				protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;

				public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(Type type) => null;
			}

			public static class Helpers
			{
				private static readonly Context Own = new();

				public static void Run(WorkflowRunContext context)
				{
					var first = Context.Default.PayloadInfo;
					var second = Own.PayloadInfo;
				}
			}
			""",
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(findings);
	}

	/// <summary>
	/// An editor sees the source of a referenced project and a command line build only its assembly, and both report the
	/// same: a referenced type is judged by what its assembly shows.
	/// </summary>
	/// <param name="asFile">Whether the library is referenced as a built assembly.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StateOfAReferencedProject_IsJudgedTheSameInEveryBuild(bool asFile)
	{
		MetadataReference library = AnalyzerHarness.CreateLibrary(
			"""
			public sealed class Box
			{
				public int Value;
			}

			public static class Shared
			{
				public static readonly Box Held = new();
				public static int Open;

				public static List<int> Items { get; } = [];

				public static int Count { get; private set; }
			}
			""",
			asFile,
			TestContext.Current.CancellationToken);
		CSharpCompilation compilation = AnalyzerHarness.CreateCompilation(AnalyzerHarness.USINGS + """
			public static class Helpers
			{
				public static int Run(WorkflowRunContext context) => Shared.Held.Value + Shared.Items.Count + Shared.Count + Shared.Open;
			}
			""").AddReferences(library);

		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["Shared.Open"], findings.Select(static finding => finding.Code));
	}

	/// <summary>
	/// A generic type whose field is a larger construction of itself has no end of types to look at.
	/// </summary>
	/// <param name="field">A further field of the type.</param>
	/// <param name="expected">The expected number of findings.</param>
	[Theory]
	[InlineData("", 0)]
	[InlineData("public int Value;", 1)]
	public async Task SelfExpandingGenericType_IsJudgedAndEnds(string field, int expected)
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			$$"""
			public sealed class Node<T>
			{
				private readonly Node<T[]>? _next;
				private readonly Node<List<T>>? _other;
				{{field}}
			}

			public static class Helpers
			{
				private static readonly Node<int> Root = new();

				public static object Run(WorkflowRunContext context) => Root;
			}
			""",
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, findings.Count);
	}

	/// <summary>
	/// The same constructs in a step or an entity are not reported.
	/// </summary>
	[Fact]
	public async Task ListedConstructs_InAStepOrEntity_AreNotReported()
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			"""
			public sealed class State;

			public sealed class Counter : EntityBase<State>
			{
				private static int Count;

				protected override Task<object?> ExecuteOperationAsync(string operationName, string? input)
				{
					Count++;
					Console.WriteLine(Environment.ProcessId);
					return Task.FromResult<object?>(Count);
				}
			}

			public sealed class Charge : StepBase<Payload, Answer>
			{
				private static int Count;

				protected override Task<Answer> RunAsync(StepRunContext context, Payload input)
				{
					Count += "a".GetHashCode();
					System.IO.File.WriteAllText("a", Environment.MachineName);
					return Task.FromResult(new Answer());
				}
			}
			""",
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(findings);
	}
}
