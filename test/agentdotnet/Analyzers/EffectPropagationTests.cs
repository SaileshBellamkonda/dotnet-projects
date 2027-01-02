// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Tests for <see cref="EffectAnalyzer"/> following the declarations of the members a member uses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EffectPropagationTests
{
	/// <summary>
	/// A class with declaring members of every shape a use can take.
	/// </summary>
	private const string STORE = """

		public class Store
		{
			public Store() { }

			[Effects(EffectKinds.Database)]
			public Store(int id) { }

			[Effects(EffectKinds.Database)]
			public void Save() { }

			public void Plain() => _ = DateTime.UtcNow;

			public int Mixed
			{
				[Effects(EffectKinds.Network)]
				get => 1;
				[Effects(EffectKinds.Database)]
				set { }
			}

			[Effects(EffectKinds.Database)]
			public virtual void Update() { }
		}

		public static class StoreExtensions
		{
			[Effects(EffectKinds.Database)]
			public static void Purge(this Store store) { }
		}
		""";

	[Fact]
	public async Task Analyze_CallOfADeclaringMember_ReportsTheMissingKind()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("""
			public sealed class Order
			{
				[Effects(EffectKinds.None)]
				public void Run(Store store) => store.Save();
			}
			""" + STORE);

		Assert.Equal(
			new Finding("GBAG001", "store.Save()", "'Store.Save' has the effect Database, which the declaration on 'Order.Run' does not list"),
			Assert.Single(findings));
	}

	[Theory]
	[InlineData("_ = new Store(1);", "Database")]
	[InlineData("Action save = store.Save; _ = save;", "Database")]
	[InlineData("store.Purge();", "Database")]
	[InlineData("_ = store.Mixed;", "Network")]
	[InlineData("store.Mixed = 2;", "Database")]
	[InlineData("(store.Mixed, _) = (2, 3);", "Database")]
	[InlineData("store.Mixed += 2;", "Database, Network")]
	[InlineData("store.Mixed++;", "Database, Network")]
	[InlineData("store.Update();", "Database")]
	public async Task Analyze_EachKindOfUse_ReportsWhatItRuns(string statement, string kinds)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync($$"""
			public sealed class Order
			{
				[Effects(EffectKinds.None)]
				public void Run(Store store) { {{statement}} }
			}
			""" + STORE);

		Assert.Contains($"has the effect {kinds},", Assert.Single(findings).Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("EffectKinds.Database", "store.Save();")]
	[InlineData("EffectKinds.Unknown", "store.Save();")]
	[InlineData("EffectKinds.None", "store.Plain();")]
	[InlineData("EffectKinds.None", "_ = new Store();")]
	[InlineData("EffectKinds.None", "_ = nameof(store.Save);")]
	[InlineData("EffectKinds.None", "Action run = () => { }; run();")]
	[InlineData("EffectKinds.Network", "_ = store.Mixed;")]
	public async Task Analyze_ListedUndeclaredOrDelegateCall_IsQuiet(string kinds, string statement)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync($$"""
			public sealed class Order
			{
				[Effects({{kinds}})]
				public void Run(Store store) { {{statement}} }
			}
			""" + STORE);

		Assert.Empty(findings);
	}

	[Fact]
	public async Task Analyze_CalleeDeclaringUnknown_ReportsUnknown()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("""
			public sealed class Order
			{
				[Effects(EffectKinds.Database)]
				public void Run() => Any();

				[Effects(EffectKinds.Unknown)]
				private static void Any() { }
			}
			""");

		Assert.Contains("has the effect Unknown,", Assert.Single(findings).Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Analyze_InterfaceCall_UsesTheDeclarationOfTheInterfaceMember()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("""
			public interface ISender
			{
				[Effects(EffectKinds.Network)]
				void Send();

				void Queue();
			}

			public sealed class Sender : ISender
			{
				public void Send() { }

				[Effects(EffectKinds.Database)]
				public void Queue() { }
			}

			public sealed class Order
			{
				[Effects(EffectKinds.None)]
				public void Run(ISender sender)
				{
					sender.Send();
					sender.Queue();
				}
			}
			""");

		Assert.Equal("sender.Send()", Assert.Single(findings).Code);
	}

	[Fact]
	public async Task Analyze_CalleeOfADeclaringType_UsesTheDeclarationOfTheType()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("""
			[Effects(EffectKinds.Network)]
			public static class Mail
			{
				public static void Send() { }

				[Effects(EffectKinds.None)]
				public static void Format() { }
			}

			public sealed class Order
			{
				[Effects(EffectKinds.None)]
				public void Run()
				{
					Mail.Send();
					Mail.Format();
				}
			}
			""");

		Assert.Equal("Mail.Send()", Assert.Single(findings).Code);
	}

	[Fact]
	public async Task Analyze_CallIntoAnotherAssembly_ReadsTheDeclarationFromMetadata()
	{
		MetadataReference library = AnalyzerHarness.CompileLibrary(
			"""
			public static class Mail
			{
				[Effects(EffectKinds.Network)]
				public static void Send() { }
			}
			""",
			TestContext.Current.CancellationToken);

		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeWithAsync(
			new EffectAnalyzer(),
			"""
			public sealed class Order
			{
				[Effects(EffectKinds.None)]
				public void Run() => Mail.Send();
			}
			""",
			[],
			[library],
			TestContext.Current.CancellationToken);

		Assert.Equal("Mail.Send()", Assert.Single(findings).Code);
	}

	private static Task<IReadOnlyList<Finding>> AnalyzeAsync(string source) =>
		AnalyzerHarness.AnalyzeAsync(new EffectAnalyzer(), source, TestContext.Current.CancellationToken);
}
