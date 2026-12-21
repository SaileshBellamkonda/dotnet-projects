// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// Tests of the name policy as a package outside NetTiller meets it: a step whose name starts with a word that first-party work reserves, or has the wrong shape, is refused when the package is registered, with fixed text, and nothing is registered.
/// </summary>
public sealed class ContributedNamePolicyTests
{
	private const string SHAPE_OF_RESTCONF = "The name must have the form 'RestConf/Segment', with segments of letters and digits that start with a letter, at most 128 characters in all.";

	private static void AssertRefused<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TSteps>(string pack, string expectedMessage, Func<DeviceStepContext, TSteps> create)
		where TSteps : class
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		int descriptors = services.Count;

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedSteps(pack, "Other.Package.Steps", null, create));

		// Assert
		Assert.Equal(expectedMessage, refused.Message);
		Assert.Empty(builder.OwnedSteps);
		Assert.Empty(builder.UnownedSteps);
		Assert.Equal(descriptors, services.Count);
	}

	/// <summary>
	/// Verifies that a step named under a reserved first segment is refused with the shape problem and the reserved-word problem: the pack does not lead the name, and the word is one that first-party work uses.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithAReservedFirstSegmentUnderThePackOfThePackage_IsRefused()
	{
		AssertRefused<IReservedWorkflowSteps>("RestConf", $"The name at position 0 of the list is refused. {SHAPE_OF_RESTCONF} The name starts with 'Workflow', which first-party steps, activities and workflows reserve. Start the name with the pack name of the package. (Parameter 'names')", static _ => new ReservedWorkflowSteps());
	}

	/// <summary>
	/// Verifies that the reserved words are compared without regard to case: <c>servicenow</c> is as reserved as <c>ServiceNow</c>.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithAReservedFirstSegmentInAnotherCase_IsRefused()
	{
		AssertRefused<IReservedServiceNowSteps>("RestConf", $"The name at position 0 of the list is refused. {SHAPE_OF_RESTCONF} The name starts with 'servicenow', which first-party steps, activities and workflows reserve. Start the name with the pack name of the package. (Parameter 'names')", static _ => new ReservedServiceNowSteps());
	}

	/// <summary>
	/// Verifies that a pack that is itself a reserved word is refused as an argument, before the names are read.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithAReservedPack_IsRefused()
	{
		AssertRefused<IReservedItsmSteps>("ITSM", "The pack 'ITSM' is a name that first-party steps, activities and workflows reserve. Choose the pack name of the package. (Parameter 'pack')", static _ => new ReservedItsmSteps());
	}

	/// <summary>
	/// Verifies that a name with the segment <c>NetTiller</c> anywhere after the pack is refused, so that a contributed name can never equal the name of a built-in step.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithTheNetTillerSegmentAfterThePack_IsRefused()
	{
		AssertRefused<IContainsNetTillerSegmentSteps>("RestConf", "The name at position 0 of the list is refused. The name contains the segment 'NetTiller', which first-party names use. Rename the segment. (Parameter 'names')", static _ => new ContainsNetTillerSegmentSteps());
	}

	/// <summary>
	/// Verifies that a name that does not start with the pack of the package is refused with the shape problem, and that so is a version that is not <c>V</c> and a whole number.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithAnotherPackAndABadVersion_IsRefusedWithBothProblems()
	{
		AssertRefused<IForeignPackBadVersionSteps>(
			"RestConf",
			$"The name at position 0 of the list is refused. {SHAPE_OF_RESTCONF} The version must be V followed by a whole number without a leading zero, for example 'V1'. (Parameter 'names')",
			static _ => new ForeignPackBadVersionSteps());
	}

	/// <summary>
	/// Verifies that the contract of a registration must be an interface, as a fixed text, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithAClassAsTheContract_IsRefused()
	{
		// Arrange
		RecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedSteps<ReservedWorkflowSteps>("RestConf", "Other.Package.Steps", null, static _ => new ReservedWorkflowSteps()));

		// Assert
		Assert.Equal("The contract of the steps must be an interface.", refused.Message);
		Assert.Empty(builder.OwnedSteps);
		Assert.Empty(builder.UnownedSteps);
	}

	// A step under the first segment Workflow, with the pack RestConf.
	private interface IReservedWorkflowSteps
	{
		[Step(Name = "Workflow/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	private sealed class ReservedWorkflowSteps : IReservedWorkflowSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	// The same word in lower case.
	private interface IReservedServiceNowSteps
	{
		[Step(Name = "servicenow/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	private sealed class ReservedServiceNowSteps : IReservedServiceNowSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	// A step of the pack ITSM, which is a reserved word.
	private interface IReservedItsmSteps
	{
		[Step(Name = "ITSM/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	private sealed class ReservedItsmSteps : IReservedItsmSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	// A step whose name holds the segment NetTiller after the pack.
	private interface IContainsNetTillerSegmentSteps
	{
		[Step(Name = "RestConf/NetTiller/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	private sealed class ContainsNetTillerSegmentSteps : IContainsNetTillerSegmentSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	// A step under another pack than the one that registers it, with a version that is not of the form V and a whole number.
	private interface IForeignPackBadVersionSteps
	{
		[Step(Name = "Lab/Echo", Version = "1.0")]
		Task<string> EchoAsync(string text);
	}

	private sealed class ForeignPackBadVersionSteps : IForeignPackBadVersionSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}
}
