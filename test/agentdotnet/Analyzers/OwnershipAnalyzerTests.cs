// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Tests for <see cref="OwnershipAnalyzer"/>: which declared ownership counts as dropped.
/// </summary>
/// <remarks>
/// What CA2000 reports on SDK 10 with every rule on, observed with a scratch build: the result of a method whose name
/// contains "Create" or "Open", unless the method is virtual, abstract, an override or an interface member, the call is in
/// a lambda or local function, the result is a <c>MemoryStream</c>, a <c>StringReader</c> or a <c>ValueTask</c>, or a
/// <c>Task</c> from another assembly. It never reports a parameter. CA2213 covers fields and CA2016 tokens, and this rule reports neither.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OwnershipAnalyzerTests
{
	private const string MEMBERS = """
		private Stream? _kept;
		private readonly List<Stream> _all = new();
		[return: TransfersOwnership] private static MemoryStream Make() => new();
		[return: TransfersOwnership] private static Task<MemoryStream> MakeAsync() => Task.FromResult(new MemoryStream());
		[return: TransfersOwnership] private static Stream CreateBuffer() => new MemoryStream();
		[return: TransfersOwnership] private static MemoryStream CreateMemory() => new();
		[return: TransfersOwnership] public virtual MemoryStream CreateVirtual() => new();
		[return: TransfersOwnership] private static Task<Stream> OpenAsync() => Task.FromResult<Stream>(File.OpenRead("x"));
		private static MemoryStream Plain() => new();
		private static void Take([TakesOwnership] Stream stream) => stream.Dispose();
		private static void Look(Stream stream) { }
		""";

	[Theory]
	[InlineData("public void Run([TakesOwnership] Stream stream) { }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { stream.ReadByte(); }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { Look(stream); }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { if (stream is null) { return; } _ = stream.Length; }")]
	[InlineData("public void Run([TakesOwnership] Stream? stream) { stream?.ReadByte(); }")]
	[InlineData("public void Run() { void Local([TakesOwnership] Stream stream) => Look(stream); Local(Plain()); }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { Stream local = stream; local.ReadByte(); }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { Stream local; local = stream; Look(local); }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { stream.ConfigureAwait(false); }")]
	public async Task Analyze_DroppedParameter_IsReported(string member)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync(member);

		Assert.Equal(
			new Finding("GBAG103", "stream", "The ownership of 'stream' is dropped: it is not disposed, stored, returned or passed to a [TakesOwnership] parameter"),
			Assert.Single(findings));
	}

	[Theory]
	[InlineData("public void Run() { Make(); }", "Make()")]
	[InlineData("public void Run() { _ = Make(); }", "Make()")]
	[InlineData("public void Run() { var stream = Make(); }", "Make()")]
	[InlineData("public void Run() { var stream = Make(); stream.ReadByte(); }", "Make()")]
	[InlineData("public void Run() { MemoryStream stream; stream = Make(); Look(stream); }", "Make()")]
	[InlineData("public void Run() { Look(Make()); }", "Make()")]
	[InlineData("public void Run() { Make().ReadByte(); }", "Make()")]
	[InlineData("public async Task Run() { await MakeAsync(); }", "MakeAsync()")]
	[InlineData("public async Task Run() { var stream = await MakeAsync().ConfigureAwait(false); stream.ReadByte(); }", "MakeAsync()")]
	[InlineData("public void Run() { CreateVirtual().ReadByte(); }", "CreateVirtual()")]
	[InlineData("public void Run() { Action later = () => CreateBuffer(); later(); }", "CreateBuffer()")]
	[InlineData("public void Run() { CreateMemory(); }", "CreateMemory()")]
	[InlineData("public void Run() { Make().ConfigureAwait(false); }", "Make()")]
	public async Task Analyze_DroppedResult_IsReported(string member, string code)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync(member);

		Finding finding = Assert.Single(findings);
		Assert.Equal(("GBAG103", code), (finding.Id, finding.Code));
	}

	[Theory]
	[InlineData("public void Run([TakesOwnership] Stream stream) { stream.Dispose(); }")]
	[InlineData("public void Run([TakesOwnership] Stream? stream) { stream?.Dispose(); }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { stream.Close(); }")]
	[InlineData("public async Task Run([TakesOwnership] Stream stream) { await stream.DisposeAsync(); }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { using (stream) { stream.ReadByte(); } }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { using Stream own = stream; }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { _kept = stream; }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { _all.Add(stream); }")]
	[InlineData("public Stream Run([TakesOwnership] Stream stream) => stream;")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { Take(stream); }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { using StreamReader reader = new(stream); }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { Action end = () => stream.Dispose(); end(); }")]
	[InlineData("public void Run(Stream stream) { stream.ReadByte(); }")]
	[InlineData("public void Run() { using MemoryStream stream = Make(); }")]
	[InlineData("public void Run() { using (Make()) { } }")]
	[InlineData("public void Run() { var stream = Make(); stream.Dispose(); }")]
	[InlineData("public void Run() { Make().Dispose(); }")]
	[InlineData("public void Run() { _kept = Make(); }")]
	[InlineData("public void Run() { Take(Make()); }")]
	[InlineData("public void Run() { var stream = Make(); Take(stream); }")]
	[InlineData("public Stream Run() { return Make(); }")]
	[InlineData("public async Task Run() { using MemoryStream stream = await MakeAsync(); }")]
	[InlineData("public Task<MemoryStream> Run() => MakeAsync();")]
	[InlineData("public void Run() { Plain().ReadByte(); }")]
	[InlineData("public async Task Run([TakesOwnership] Stream stream) { await using (stream.ConfigureAwait(false)) { stream.ReadByte(); } }")]
	[InlineData("public async Task Run([TakesOwnership] Stream stream) { await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable own = stream.ConfigureAwait(false); }")]
	[InlineData("public async Task Run() { var stream = await MakeAsync(); await using (stream.ConfigureAwait(false)) { } }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { Stream local = stream; local.Dispose(); }")]
	[InlineData("public void Run([TakesOwnership] Stream stream) { _kept = null; Stream local; local = stream; _kept = local; }")]
	public async Task Analyze_KeptOwnership_IsQuiet(string member) =>
		Assert.Empty(await AnalyzeAsync(member));

	[Theory]
	[InlineData("public void Run() { CreateBuffer(); }")]
	[InlineData("public void Run() { var stream = CreateBuffer(); stream.ReadByte(); }")]
	[InlineData("public async Task Run() { await OpenAsync(); }")]
	public async Task Analyze_DropThatCa2000Reports_IsQuiet(string member) =>
		Assert.Empty(await AnalyzeAsync(member));

	private static Task<IReadOnlyList<Finding>> AnalyzeAsync(string member) => AnalyzerHarness.AnalyzeAsync(
		new OwnershipAnalyzer(),
		$$"""
		public class Order
		{
		{{MEMBERS}}
		{{member}}
		}
		""",
		TestContext.Current.CancellationToken);
}
