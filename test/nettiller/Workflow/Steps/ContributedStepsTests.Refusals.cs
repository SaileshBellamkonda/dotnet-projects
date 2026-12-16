// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class ContributedStepsTests
{
	/// <summary>
	/// Verifies the clash of two packages whose names meet: the pack <c>Lab</c> contributes <c>Lab/Probe/Echo</c> for the default domain, and the pack <c>Probe</c> contributes <c>Probe/Echo</c> for the domain keyed <c>Lab</c>, which
	/// is the same name at run time. The second call fails at the call with both packages named, and registers nothing.
	/// </summary>
	[Fact]
	public void AddContributedSteps_TwoPackagesWithTheSameFinalName_FailsAtTheCallNamingBothPackages()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabNestedSteps>(LAB, LAB_OWNER, null, static _ => new LabNestedSteps());

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => builder.AddContributedSteps<IProbeSteps>(PROBE, PROBE_OWNER, "Lab", static _ => new ProbeSteps()));

		// Assert
		Assert.Equal("The step 'Lab/Probe/Echo' (version 'V1') is contributed twice: by the package 'Lab.Steps' and by the package 'Probe.Steps'. Rename one of them, or register only one.", clash.Message);
		Assert.Equal(["Lab/Probe/Echo"], OwnedNames(builder));
		Assert.Equal(0, Count(services, typeof(IProbeSteps), "Lab"));
	}

	/// <summary>
	/// Verifies that a step name outside the pack of the package is refused before anything is registered, with the name policy's message and no entry in the engine or the container.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithANameOutsideThePack_IsRefusedAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedSteps<ILabSteps>(PROBE, PROBE_OWNER, null, static _ => new LabSteps()));

		// Assert
		Assert.StartsWith("The name at position 0 of the list is refused.", refused.Message, StringComparison.Ordinal);
		Assert.Empty(builder.OwnedSteps);
		Assert.Equal(0, Count(services, typeof(ILabSteps)));
	}

	/// <summary>
	/// Verifies that a service key the name policy refuses (it holds a slash) is refused with its message and registers nothing.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithAServiceKeyThatHoldsASlash_IsRefusedAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, "east/west", static _ => new LabSteps()));

		// Assert
		Assert.StartsWith("The credential domain key of a contributed registration must not be blank, must not contain '/'", refused.Message, StringComparison.Ordinal);
		Assert.Empty(builder.OwnedSteps);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that a blank service key is refused by the name policy, unlike the built-in steps, which treat a blank key as no key: the refusal carries the policy's message and registers nothing.
	/// </summary>
	/// <param name="serviceKey">A service key that is a blank string.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddContributedSteps_WithABlankServiceKey_IsRefusedAndRegistersNothing(string serviceKey)
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, serviceKey, static _ => new LabSteps()));

		// Assert
		Assert.StartsWith("The credential domain key of a contributed registration must not be blank, must not contain '/'", refused.Message, StringComparison.Ordinal);
		Assert.Empty(builder.OwnedSteps);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that a type that is not an interface is refused with a fixed message, and that the refusal records nothing: the same package registers the interface afterwards.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithAClass_IsRefusedAndALaterCallForTheInterfaceRegisters()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedSteps<LabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps()));
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());

		// Assert
		Assert.Equal("The contract of the steps must be an interface.", refused.Message);
		Assert.Equal(["Lab/Echo", "Lab/Probe"], OwnedNames(builder));
	}

	/// <summary>
	/// Verifies that an interface that declares no step is refused with a fixed message and registers nothing.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithAnInterfaceWithoutSteps_IsRefusedAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedSteps<IPlainService>(LAB, LAB_OWNER, null, static _ => new PlainService()));

		// Assert
		Assert.Equal("The contract of the steps must declare at least one method with a [Step] attribute.", refused.Message);
		Assert.Empty(builder.OwnedSteps);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that a missing builder is refused as a missing argument before the contract is judged: the contract here is a class, which would be refused with another exception if the arguments were not checked first.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithoutABuilder_ThrowsAnArgumentNullException()
	{
		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(() => ((IWorkflowWorkerBuilder)null!).AddContributedSteps<LabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps()));

		// Assert
		Assert.Equal("builder", refused.ParamName);
	}

	/// <summary>
	/// Verifies that a missing pack is refused as a missing argument before the contract is judged.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithoutAPack_ThrowsAnArgumentNullException()
	{
		// Arrange
		OwnerRecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(() => builder.AddContributedSteps<LabSteps>(null!, LAB_OWNER, null, static _ => new LabSteps()));

		// Assert
		Assert.Equal("pack", refused.ParamName);
	}

	/// <summary>
	/// Verifies that a missing owner is refused as a missing argument before the contract is judged.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithoutAnOwner_ThrowsAnArgumentNullException()
	{
		// Arrange
		OwnerRecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(() => builder.AddContributedSteps<LabSteps>(LAB, null!, null, static _ => new LabSteps()));

		// Assert
		Assert.Equal("owner", refused.ParamName);
	}

	/// <summary>
	/// Verifies that a missing factory is refused as a missing argument before the contract is judged.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithoutAFactory_ThrowsAnArgumentNullException()
	{
		// Arrange
		OwnerRecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(() => builder.AddContributedSteps<LabSteps>(LAB, LAB_OWNER, null, null!));

		// Assert
		Assert.Equal("create", refused.ParamName);
	}
}
