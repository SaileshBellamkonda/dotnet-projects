// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The constants, defaults and refusals of the limit and fairness records.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowLimitContractTests
{
	[Fact]
	public void TheConstants_HaveTheContractValues()
	{
		Assert.Equal(128, WorkflowLimitConstants.MAX_LIMIT_NAME_LENGTH);
		Assert.Equal(200, WorkflowLimitConstants.MAX_LIMIT_KEY_LENGTH);
		Assert.Equal(200, WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH);
		Assert.Equal(1, WorkflowLimitConstants.MIN_WEIGHT);
		Assert.Equal(1000, WorkflowLimitConstants.MAX_WEIGHT);
		Assert.Equal(1_000_000, WorkflowLimitConstants.TAG_SCALE);
		Assert.Equal(100, WorkflowLimitConstants.MAX_FAIRNESS_USAGE_KEYS);
		Assert.Equal(TimeSpan.FromSeconds(5), WorkflowLimitConstants.RateHorizon);
		Assert.Equal(TimeSpan.FromSeconds(30), WorkflowLimitConstants.BackstopInterval);
	}

	[Fact]
	public void ThePriorities_AreOrderedFromHighToLow()
	{
		Assert.Equal(1, (int)WorkflowStepPriority.High);
		Assert.Equal(2, (int)WorkflowStepPriority.Normal);
		Assert.Equal(3, (int)WorkflowStepPriority.Low);
	}

	[Fact]
	public void TheDefaults_LeaveFairnessOffAndUncapped()
	{
		WorkflowFairnessSettings settings = new();
		Assert.False(settings.Enabled);
		Assert.Equal(1, settings.DefaultWeight);
		Assert.Null(settings.DefaultMaxRunning);
		Assert.Null(new WorkflowFairnessKey { Key = "tenant" }.Weight);
		Assert.Equal(1, new WorkflowLimitDefinition { Name = "mail" }.Burst);
	}

	[Theory]
	[InlineData("mail", null)]
	[InlineData("mail", "tenant")]
	public void AStepLimit_WithANameAndAnOptionalKey_IsAccepted(string name, string? key)
		=> new WorkflowStepLimit(name, key).Validate();

	[Fact]
	public void NamesAndKeysOfTheLongestLength_AreAccepted()
	{
		string name = new('n', WorkflowLimitConstants.MAX_LIMIT_NAME_LENGTH);
		new WorkflowStepLimit(name, new string('k', WorkflowLimitConstants.MAX_LIMIT_KEY_LENGTH)).Validate();
		new WorkflowLimitDefinition { Name = name }.Validate();
		new WorkflowFairnessKey { Key = new string('k', WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH) }.Validate();
	}

	[Fact]
	public void AMissingName_IsRefusedWithItsParameter()
	{
		Assert.Equal("Name", Assert.Throws<ArgumentNullException>(() => new WorkflowStepLimit(null!).Validate()).ParamName);
		Assert.Equal("Name", Assert.Throws<ArgumentNullException>(() => new WorkflowLimitDefinition { Name = null! }.Validate()).ParamName);
	}

	[Fact]
	public void AMissingFairnessKey_IsRefusedWithItsParameter()
		=> Assert.Equal("Key", Assert.Throws<ArgumentNullException>(() => new WorkflowFairnessKey { Key = null! }.Validate()).ParamName);

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	public void ABlankLimitName_IsRefused(string name)
	{
		Assert.ThrowsAny<ArgumentException>(() => new WorkflowStepLimit(name).Validate());
		Assert.ThrowsAny<ArgumentException>(() => new WorkflowLimitDefinition { Name = name }.Validate());
	}

	[Fact]
	public void ALongLimitName_IsRefused()
	{
		string name = new('n', WorkflowLimitConstants.MAX_LIMIT_NAME_LENGTH + 1);
		Assert.ThrowsAny<ArgumentException>(() => new WorkflowStepLimit(name).Validate());
		Assert.ThrowsAny<ArgumentException>(() => new WorkflowLimitDefinition { Name = name }.Validate());
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	public void ABlankLimitKey_IsRefused(string key)
		=> Assert.ThrowsAny<ArgumentException>(() => new WorkflowStepLimit("mail", key).Validate());

	[Fact]
	public void ALongLimitKey_IsRefused()
		=> Assert.ThrowsAny<ArgumentException>(() => new WorkflowStepLimit("mail", new string('k', WorkflowLimitConstants.MAX_LIMIT_KEY_LENGTH + 1)).Validate());

	[Fact]
	public void TheEmptyFairnessKey_CanBeConfigured()
		=> new WorkflowFairnessKey { Key = string.Empty, MaxRunning = 2 }.Validate();

	[Fact]
	public void ALongFairnessKey_IsRefused()
		=> Assert.ThrowsAny<ArgumentException>(() => new WorkflowFairnessKey { Key = new string('k', WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH + 1) }.Validate());

	[Theory]
	[InlineData(1)]
	[InlineData(1000)]
	public void AWeightInRange_IsAccepted(int weight)
	{
		new WorkflowFairnessKey { Key = "tenant", Weight = weight }.Validate();
		new WorkflowFairnessSettings { DefaultWeight = weight }.Validate();
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(0)]
	[InlineData(1001)]
	public void AWeightOutOfRange_IsRefused(int weight)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new WorkflowFairnessKey { Key = "tenant", Weight = weight }.Validate());
		Assert.Throws<ArgumentOutOfRangeException>(() => new WorkflowFairnessSettings { DefaultWeight = weight }.Validate());
	}

	[Fact]
	public void ACapOfZero_IsAccepted()
	{
		new WorkflowLimitDefinition { Name = "mail", MaxConcurrent = 0 }.Validate();
		new WorkflowFairnessKey { Key = "tenant", MaxRunning = 0 }.Validate();
		new WorkflowFairnessSettings { DefaultMaxRunning = 0 }.Validate();
	}

	[Fact]
	public void ANegativeCap_IsRefused()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new WorkflowLimitDefinition { Name = "mail", MaxConcurrent = -1 }.Validate());
		Assert.Throws<ArgumentOutOfRangeException>(() => new WorkflowFairnessKey { Key = "tenant", MaxRunning = -1 }.Validate());
		Assert.Throws<ArgumentOutOfRangeException>(() => new WorkflowFairnessSettings { DefaultMaxRunning = -1 }.Validate());
	}

	[Fact]
	public void ARateWithAPeriod_IsAccepted()
		=> new WorkflowLimitDefinition { Name = "mail", RatePermits = 10, RatePeriod = TimeSpan.FromMinutes(1), Burst = 5 }.Validate();

	[Fact]
	public void ARateWithoutAPeriod_IsRefused()
		=> Assert.Throws<ArgumentException>(() => new WorkflowLimitDefinition { Name = "mail", RatePermits = 10 }.Validate());

	[Fact]
	public void APeriodWithoutARate_IsRefused()
		=> Assert.Throws<ArgumentException>(() => new WorkflowLimitDefinition { Name = "mail", RatePeriod = TimeSpan.FromMinutes(1) }.Validate());

	[Theory]
	[InlineData(0, 60, 1)]
	[InlineData(-1, 60, 1)]
	[InlineData(10, 0, 1)]
	[InlineData(10, -1, 1)]
	[InlineData(10, 60, 0)]
	[InlineData(10, 60, -1)]
	public void ARateOutOfRange_IsRefused(int permits, int periodSeconds, int burst)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => new WorkflowLimitDefinition
		{
			Name = "mail",
			RatePermits = permits,
			RatePeriod = TimeSpan.FromSeconds(periodSeconds),
			Burst = burst,
		}.Validate());
}
