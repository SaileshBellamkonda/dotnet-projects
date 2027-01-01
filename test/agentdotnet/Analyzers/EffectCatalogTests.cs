// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Tests for the catalogue behind <see cref="EffectAnalyzer"/>: the uses of the base class library that have each kind of
/// effect, and the ones that look alike and have none.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EffectCatalogTests
{
	[Theory]
	[InlineData("Database", "connection.Open();")]
	[InlineData("Database", "_ = command.ExecuteNonQuery();")]
	[InlineData("Network", "_ = new HttpClient();")]
	[InlineData("Network", "_ = client.GetStringAsync(\"http://localhost\");")]
	[InlineData("Network", "_ = Dns.GetHostName();")]
	[InlineData("Network", "socket.Close();")]
	[InlineData("FileSystem", "_ = File.Exists(\"a\");")]
	[InlineData("FileSystem", "_ = Directory.Exists(\"a\");")]
	[InlineData("FileSystem", "_ = new FileStream(\"a\", FileMode.Open);")]
	[InlineData("FileSystem", "_ = new StreamReader(\"a\");")]
	[InlineData("FileSystem", "_ = file.Exists;")]
	[InlineData("ExternalState", "Console.WriteLine();")]
	[InlineData("ExternalState", "_ = Environment.MachineName;")]
	[InlineData("ExternalState", "_ = _count;")]
	[InlineData("ExternalState", "_count++;")]
	[InlineData("ExternalState", "Changed += null;")]
	[InlineData("Clock", "_ = DateTime.UtcNow;")]
	[InlineData("Clock", "_ = Environment.TickCount64;")]
	[InlineData("Randomness", "_ = Guid.NewGuid();")]
	[InlineData("Process", "_ = Process.Start(\"a\");")]
	[InlineData("Process", "_ = Process.GetCurrentProcess();")]
	public async Task Analyze_CataloguedUse_IsReportedUntilItsKindIsDeclared(string kind, string statement)
	{
		Finding finding = Assert.Single(await AnalyzeAsync("EffectKinds.None", statement));

		Assert.Contains($"has the effect {kind},", finding.Message, StringComparison.Ordinal);
		Assert.Empty(await AnalyzeAsync($"EffectKinds.{kind}", statement));
	}

	[Fact]
	public async Task Analyze_TempFileName_NeedsRandomnessAndTheFileSystem()
	{
		const string statement = "_ = Path.GetTempFileName();";

		Finding finding = Assert.Single(await AnalyzeAsync("EffectKinds.None", statement));

		Assert.Contains("has the effect FileSystem, Randomness,", finding.Message, StringComparison.Ordinal);
		Assert.Contains("has the effect FileSystem,", Assert.Single(await AnalyzeAsync("EffectKinds.Randomness", statement)).Message, StringComparison.Ordinal);
		Assert.Empty(await AnalyzeAsync("EffectKinds.FileSystem | EffectKinds.Randomness", statement));
	}

	[Theory]
	[InlineData("_ = command.CommandText;")]
	[InlineData("_ = connection.ConnectionString;")]
	[InlineData("_ = client.Timeout;")]
	[InlineData("_ = Path.Combine(\"a\", \"b\");")]
	[InlineData("_ = new FileInfo(\"a\").Name;")]
	[InlineData("_ = new MemoryStream();")]
	[InlineData("_ = new StreamReader(stream);")]
	[InlineData("_ = nameof(File.Exists);")]
	[InlineData("_ = nameof(_count);")]
	[InlineData("_ = Environment.NewLine;")]
	[InlineData("_ = TimeProvider.System.GetElapsedTime(1, 2);")]
	[InlineData("_ = LIMIT;")]
	[InlineData("_ = _fixed;")]
	[InlineData("_ = string.Empty;")]
	public async Task Analyze_LookalikeWithoutAnEffect_IsQuiet(string statement) => Assert.Empty(await AnalyzeAsync("EffectKinds.None", statement));

	[Fact]
	public async Task Analyze_MutableStaticState_IsNamedByItsMember()
	{
		Finding finding = Assert.Single(await AnalyzeAsync("EffectKinds.None", "_count = 1;"));

		Assert.Equal(("_count", "'Order._count' has the effect ExternalState, which the declaration on 'Order.Run' does not list"), (finding.Code, finding.Message));
	}

	[Fact]
	public async Task Analyze_StaticInitialization_IsQuiet() => Assert.Empty(await AnalyzerHarness.AnalyzeAsync(
		new EffectAnalyzer(),
		"""
		[Effects(EffectKinds.None)]
		public static class Order
		{
			private static int _count = 1;

			static Order() => _count = 2;
		}
		""",
		TestContext.Current.CancellationToken));

	// Effects of called members are not propagated: only what the declaring code does itself is reported.
	[Fact]
	public async Task Analyze_CallIntoAnotherMethod_IsNotFollowed() => Assert.Empty(await AnalyzerHarness.AnalyzeAsync(
		new EffectAnalyzer(),
		"""
		public sealed class Order
		{
			[Effects(EffectKinds.None)]
			public bool Check() => Exists();

			private static bool Exists() => File.Exists("a");
		}
		""",
		TestContext.Current.CancellationToken));

	private static Task<IReadOnlyList<Finding>> AnalyzeAsync(string kinds, string statement) => AnalyzerHarness.AnalyzeAsync(
		new EffectAnalyzer(),
		$$"""
		public sealed class Order
		{
			private const int LIMIT = 3;
			private static readonly string _fixed = "a";
			private static int _count;

			public static event EventHandler? Changed;

			[Effects({{kinds}})]
			public void Run(DbConnection connection, IDbCommand command, HttpClient client, Socket socket, FileInfo file, Stream stream)
			{
				{{statement}}
			}
		}
		""",
		TestContext.Current.CancellationToken);
}
