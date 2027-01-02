// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefinementBypassAnalyzerTests
{
	// No generator runs here, so the validating constructor is written as the generator marks it.
	private const string TYPES = """
		[Refinement("Check")]
		public partial struct Positive
		{
			[System.CodeDom.Compiler.GeneratedCode("test", "1")]
			public Positive(int value) => Value = value;

			public int Value { get; }

			private static bool Check(int value) => value > 0;
		}

		[Refinement("Check")]
		public partial class Name
		{
			[System.CodeDom.Compiler.GeneratedCode("test", "1")]
			public Name(string value) => Value = value;

			public string Value { get; }

			private static bool Check(string value) => value.Length > 0;
		}

		public struct Plain
		{
		}

		""";

	private static async Task<IReadOnlyList<string>> IdsAsync(string code) =>
		[.. (await AnalyzerHarness.AnalyzeAsync(new RefinementBypassAnalyzer(), TYPES + code, TestContext.Current.CancellationToken).ConfigureAwait(true))
			.Select(static finding => finding.Id)];

	private static string InMethod(string statement) => $$"""
		public static class Use
		{
			public static void Run()
			{
				{{statement}}
			}
		}
		""";

	[Theory]
	[InlineData("Positive p = default;", "GBAG202")]
	[InlineData("var p = default(Positive);", "GBAG202")]
	[InlineData("var p = new Positive();", "GBAG202")]
	[InlineData("var p = System.Activator.CreateInstance<Positive>();", "GBAG202")]
	[InlineData("var p = System.Activator.CreateInstance(typeof(Positive));", "GBAG202")]
	[InlineData("var p = new Positive[3];", "GBAG203")]
	[InlineData("var p = new Positive[2, 2];", "GBAG203")]
	[InlineData("var p = GC.AllocateArray<Positive>(3);", "GBAG203")]
	[InlineData("Positive[] p = []; Array.Resize(ref p, 3);", "GBAG203")]
	[InlineData("var p = Array.CreateInstance(typeof(Positive), 3);", "GBAG203")]
	[InlineData("var p = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Name));", "GBAG204")]
	[InlineData("System.Runtime.CompilerServices.Unsafe.SkipInit(out Positive p);", "GBAG204")]
	[InlineData("var p = System.Runtime.CompilerServices.Unsafe.As<Name>(new object());", "GBAG204")]
	public async Task Bypass_IsReported(string statement, string id) => Assert.Equal([id], await IdsAsync(InMethod(statement)));

	[Theory]
	[InlineData("var p = new Positive(1);")]
	[InlineData("Name n = default;")]
	[InlineData("var p = default(Positive?);")]
	[InlineData("var p = default(Plain);")]
	[InlineData("var p = new Plain();")]
	[InlineData("var p = System.Activator.CreateInstance<Plain>();")]
	[InlineData("var p = new Positive[0];")]
	[InlineData("var p = new Positive[] { new Positive(1) };")]
	[InlineData("var p = new Name[3];")]
	[InlineData("var p = new Plain[3];")]
	[InlineData("var p = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Plain));")]
	public async Task ValidUse_IsQuiet(string statement) => Assert.Empty(await IdsAsync(InMethod(statement)));

	[Theory]
	[InlineData("public Code(string text) { }")]
	[InlineData("public Code() { }")]
	[InlineData("public Code(string text) : this() { }")]
	public async Task ConstructorThatDoesNotValidate_IsReported(string constructor) =>
		Assert.Equal(["GBAG205"], await IdsAsync($$"""
			[Refinement("Check")]
			public partial struct Code
			{
				{{constructor}}

				private static bool Check(int value) => value > 0;
			}
			"""));

	[Fact]
	public async Task ConstructorThatAssignsTheValue_IsReported() =>
		Assert.Equal(["GBAG205"], await IdsAsync("""
			[Refinement("Check")]
			public partial class Code
			{
				[System.CodeDom.Compiler.GeneratedCode("test", "1")]
				public Code(int value) => Value = value;

				public Code(string text) : this(text.Length)
				{
					Value = -1;
				}

				public int Value { get; }

				private static bool Check(int value) => value > 0;
			}
			"""));

	[Fact]
	public async Task ConstructorThatChains_IsQuiet() =>
		Assert.Empty(await IdsAsync("""
			[Refinement("Check")]
			public partial class Code
			{
				[System.CodeDom.Compiler.GeneratedCode("test", "1")]
				public Code(int value) => Value = value;

				public Code(string text) : this(text.Length)
				{
				}

				public int Value { get; }

				private static bool Check(int value) => value > 0;
			}
			"""));
}
