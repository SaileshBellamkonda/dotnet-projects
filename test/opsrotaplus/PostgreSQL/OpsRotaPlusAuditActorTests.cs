// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>Proves the scope rules that the XML documentation of <see cref="OpsRotaPlusAuditActor"/> states.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpsRotaPlusAuditActorTests
{
	[Fact]
	public void Begin_Nested_RestoresTheOuterActor()
	{
		using (OpsRotaPlusAuditActor.Begin("outer"))
		{
			IDisposable inner = OpsRotaPlusAuditActor.Begin("inner");
			Assert.Equal("inner", OpsRotaPlusAuditActor.Current);
			inner.Dispose();
			inner.Dispose();

			Assert.Equal("outer", OpsRotaPlusAuditActor.Current);
		}

		Assert.Null(OpsRotaPlusAuditActor.Current);
	}

	[Fact]
	public async Task Begin_CoversAwaitedCodeAndNoOtherFlow()
	{
		TaskCompletionSource started = new();
		Task<string?> other = Task.Run(async () =>
		{
			await started.Task.ConfigureAwait(false);

			return OpsRotaPlusAuditActor.Current;
		}, TestContext.Current.CancellationToken);

		using (OpsRotaPlusAuditActor.Begin("mine"))
		{
			await Task.Yield();
			Assert.Equal("mine", OpsRotaPlusAuditActor.Current);
			started.SetResult();

			Assert.Null(await other.ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	public void Begin_WithAnEmptyName_Throws(string actor) => Assert.Throws<ArgumentException>(() => OpsRotaPlusAuditActor.Begin(actor));

	[Fact]
	public void Begin_WithANameLongerThanTheAuditColumns_Throws()
		=> Assert.Throws<ArgumentException>(() => OpsRotaPlusAuditActor.Begin(new string('a', OpsRotaPlusAuditActor.MaxLength + 1)));
}
