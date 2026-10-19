// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Middleware;

/// <summary>Proves <see cref="DispatchContext"/>'s type-keyed and named property-bag semantics.</summary>
public sealed class DispatchContextTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SetProperty_ByType_ThenGetProperty_ByType_ReturnsTheValue()
	{
		DispatchContext context = new();

		context.SetProperty(42);

		Assert.Equal(42, context.GetProperty<int>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetProperty_ByType_NeverSet_ReturnsDefault()
	{
		DispatchContext context = new();

		Assert.Equal(0, context.GetProperty<int>());
		Assert.Null(context.GetProperty<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SetProperty_ByKey_ThenGetProperty_ByKey_ReturnsTheValue()
	{
		DispatchContext context = new();

		context.SetProperty("count", 7);

		Assert.Equal(7, context.GetProperty<int>("count"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetProperty_ByKey_NeverSet_ReturnsDefault()
	{
		DispatchContext context = new();

		Assert.Equal(0, context.GetProperty<int>("missing"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SetProperty_ByType_DifferentGenericArguments_DoNotCollide()
	{
		DispatchContext context = new();

		context.SetProperty(42);
		context.SetProperty("forty-two");

		Assert.Equal(42, context.GetProperty<int>());
		Assert.Equal("forty-two", context.GetProperty<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SetProperty_ByType_CalledAgain_OverwritesThePreviousValue()
	{
		DispatchContext context = new();

		context.SetProperty(1);
		context.SetProperty(2);

		Assert.Equal(2, context.GetProperty<int>());
	}
}
