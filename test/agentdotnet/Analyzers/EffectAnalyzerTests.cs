// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Tests for <see cref="EffectAnalyzer"/>: which declaration governs a use, and which uses it reports.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EffectAnalyzerTests
{
	[Fact]
	public async Task Analyze_UndeclaredClockRead_ReportsUseKindAndDeclaringMember()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("""
			public sealed class Order
			{
				[Effects(EffectKinds.None)]
				public DateTime Stamp() => DateTime.UtcNow;
			}
			""");

		Finding finding = Assert.Single(findings);
		Assert.Equal(
			new Finding("GBAG001", "DateTime.UtcNow", "'DateTime.UtcNow' has the effect Clock, which the declaration on 'Order.Stamp' does not list"),
			finding);
	}

	[Theory]
	[InlineData("_ = DateTime.Now;", "DateTime.Now")]
	[InlineData("_ = Stopwatch.StartNew();", "Stopwatch.StartNew()")]
	[InlineData("_ = Guid.NewGuid();", "Guid.NewGuid()")]
	[InlineData("_ = new Random(1);", "new Random(1)")]
	[InlineData("_ = Random.Shared.Next();", "Random.Shared.Next()")]
	[InlineData("_ = RandomNumberGenerator.GetInt32(5);", "RandomNumberGenerator.GetInt32(5)")]
	[InlineData("Func<Guid> create = Guid.NewGuid; _ = create;", "Guid.NewGuid")]
	public async Task Analyze_UndeclaredUse_IsReported(string statement, string code)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync($$"""
			public sealed class Order
			{
				[Effects(EffectKinds.None)]
				public void Run() { {{statement}} }
			}
			""");

		Assert.Equal(code, Assert.Single(findings).Code);
	}

	[Theory]
	[InlineData("EffectKinds.Clock", "_ = DateTime.UtcNow;")]
	[InlineData("EffectKinds.Randomness", "_ = Guid.NewGuid();")]
	[InlineData("EffectKinds.Clock | EffectKinds.Randomness", "_ = DateTime.UtcNow; _ = Random.Shared.Next();")]
	[InlineData("EffectKinds.Unknown", "_ = DateTime.UtcNow; _ = Random.Shared.Next();")]
	[InlineData("EffectKinds.None", "_ = nameof(DateTime.UtcNow);")]
	[InlineData("EffectKinds.None", "_ = TimeProvider.System.GetElapsedTime(1, 2);")]
	[InlineData("EffectKinds.None", "_ = new DateTime(2000, 1, 1).AddDays(1);")]
	public async Task Analyze_DeclaredOrEffectFreeUse_IsQuiet(string kinds, string statement)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync($$"""
			public sealed class Order
			{
				[Effects({{kinds}})]
				public void Run() { {{statement}} }
			}
			""");

		Assert.Empty(findings);
	}

	[Fact]
	public async Task Analyze_WrongKindDeclared_IsReported()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("""
			public sealed class Order
			{
				[Effects(EffectKinds.Clock)]
				public Guid Create() => Guid.NewGuid();
			}
			""");

		Assert.Contains("Randomness", Assert.Single(findings).Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Analyze_NoDeclaration_IsQuiet() => Assert.Empty(await AnalyzeAsync("""
		public sealed class Order
		{
			public DateTime Stamp() => DateTime.UtcNow;
		}
		"""));

	[Fact]
	public async Task Analyze_TypeDeclaration_CoversMembersInitializersAndNestedTypes()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("""
			[Effects(EffectKinds.None)]
			public sealed class Order
			{
				private readonly DateTime _created = DateTime.Now;

				public Order() => _ = DateTime.Today;

				public DateTime Created => _created;

				public sealed class Line
				{
					public DateTime Stamp() => DateTime.UtcNow;
				}
			}
			""");

		Assert.Equal(["DateTime.Now", "DateTime.Today", "DateTime.UtcNow"], findings.Select(static finding => finding.Code));
		Assert.All(findings, static finding => Assert.EndsWith("on 'Order' does not list", finding.Message, StringComparison.Ordinal));
	}

	[Fact]
	public async Task Analyze_MemberDeclaration_WinsOverTheType()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("""
			[Effects(EffectKinds.None)]
			public sealed class Permits
			{
				[Effects(EffectKinds.Clock)]
				public DateTime Stamp() => DateTime.UtcNow;
			}

			[Effects(EffectKinds.Clock)]
			public sealed class Forbids
			{
				[Effects(EffectKinds.None)]
				public DateTime Stamp() => DateTime.Now;
			}
			""");

		Assert.Equal("DateTime.Now", Assert.Single(findings).Code);
	}

	[Fact]
	public async Task Analyze_LambdaAndLocalFunction_UseTheDeclarationOfTheirMember()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("""
			public sealed class Order
			{
				[Effects(EffectKinds.None)]
				public void Run()
				{
					Func<DateTime> read = () => DateTime.UtcNow;

					[Effects(EffectKinds.Clock)]
					DateTime Local() => DateTime.Now;

					_ = read() < Local();
				}
			}
			""");

		Assert.Equal(["DateTime.UtcNow", "DateTime.Now"], findings.Select(static finding => finding.Code));
	}

	[Fact]
	public async Task Analyze_Accessors_UseTheDeclarationOfTheirProperty()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("""
			public sealed class Order
			{
				private DateTime _stamp;

				[Effects(EffectKinds.None)]
				public DateTime Stamp
				{
					get => DateTime.UtcNow;
					set => _stamp = DateTime.Now;
				}

				[Effects(EffectKinds.Clock)]
				public DateTime Read => DateTime.Today;
			}
			""");

		Assert.Equal(["DateTime.UtcNow", "DateTime.Now"], findings.Select(static finding => finding.Code));
		Assert.All(findings, static finding => Assert.EndsWith("on 'Order.Stamp' does not list", finding.Message, StringComparison.Ordinal));
	}

	[Fact]
	public async Task Analyze_OverrideAndImplementation_DoNotInheritTheDeclaration() => Assert.Empty(await AnalyzeAsync("""
		public interface IClock
		{
			[Effects(EffectKinds.None)]
			DateTime Read();
		}

		public abstract class Base
		{
			[Effects(EffectKinds.None)]
			public abstract DateTime Stamp();
		}

		public sealed class Order : Base, IClock
		{
			public override DateTime Stamp() => DateTime.UtcNow;

			public DateTime Read() => DateTime.Now;
		}
		"""));

	[Fact]
	public async Task Analyze_AttributeOfAnotherNamespace_IsNotADeclaration() => Assert.Empty(await AnalyzeAsync("""
		namespace Elsewhere
		{
			public sealed class EffectsAttribute : System.Attribute
			{
				public EffectsAttribute(int kinds) { }
			}

			public sealed class Order
			{
				[Effects(0)]
				public System.DateTime Stamp() => System.DateTime.UtcNow;
			}
		}
		"""));

	[Fact]
	public void DeclaredEffects_MirrorsTheKindsOfTheAnnotations() => Assert.Equal(
		Enum.GetValues<EffectKinds>().Select(static kind => $"{kind}={(int)kind}"),
		Enum.GetValues<DeclaredEffects>().Select(static kind => $"{kind}={(int)kind}"));

	private static Task<IReadOnlyList<Finding>> AnalyzeAsync(string source) =>
		AnalyzerHarness.AnalyzeAsync(new EffectAnalyzer(), source, TestContext.Current.CancellationToken);
}
