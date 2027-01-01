// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Annotations;

/// <summary>
/// Tests for the attributes of the package: where each may be written and what it keeps.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AttributeTests
{
	[Theory]
	[InlineData(typeof(EffectsAttribute), AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Property)]
	[InlineData(typeof(TakesOwnershipAttribute), AttributeTargets.Parameter)]
	[InlineData(typeof(TransfersOwnershipAttribute), AttributeTargets.ReturnValue)]
	[InlineData(typeof(RefinementAttribute), AttributeTargets.Class | AttributeTargets.Struct)]
	public void Usage_Attribute_AllowsOnlyItsTargetsOnceAndIsNotInherited(Type attributeType, AttributeTargets targets)
	{
		ArgumentNullException.ThrowIfNull(attributeType);

		AttributeUsageAttribute? usage = attributeType.GetCustomAttribute<AttributeUsageAttribute>();

		Assert.NotNull(usage);
		Assert.Equal(targets, usage.ValidOn);
		Assert.False(usage.AllowMultiple);
		Assert.False(usage.Inherited);
		Assert.True(attributeType.IsSealed);
	}

	[Fact]
	public void Effects_OnMethod_KeepsTheCombinedKinds()
	{
		MethodInfo method = typeof(Sample).GetMethod(nameof(Sample.Open))!;

		EffectsAttribute? effects = method.GetCustomAttribute<EffectsAttribute>();

		Assert.NotNull(effects);
		Assert.Equal(EffectKinds.Database | EffectKinds.Network, effects.Kinds);
	}

	[Fact]
	public void Effects_OnType_KeepsNone() => Assert.Equal(EffectKinds.None, typeof(Sample).GetCustomAttribute<EffectsAttribute>()?.Kinds);

	[Fact]
	public void Ownership_OnParameterAndReturnValue_IsReadable()
	{
		MethodInfo method = typeof(Sample).GetMethod(nameof(Sample.Open))!;

		Assert.NotNull(method.GetParameters()[0].GetCustomAttribute<TakesOwnershipAttribute>());
		Assert.NotNull(method.ReturnParameter.GetCustomAttribute<TransfersOwnershipAttribute>());
	}

	[Fact]
	public void Refinement_OnRecordStruct_KeepsThePredicateName() =>
		Assert.Equal("IsValid", typeof(Percentage).GetCustomAttribute<RefinementAttribute>()?.Predicate);

	[Effects(EffectKinds.None)]
	private static class Sample
	{
		[Effects(EffectKinds.Database | EffectKinds.Network)]
		[return: TransfersOwnership]
		public static Stream Open([TakesOwnership] Stream source) => source;
	}

	[Refinement(nameof(IsValid))]
	private readonly record struct Percentage(int Value)
	{
		public static bool IsValid(int value) => value is >= 0 and <= 100;
	}
}
