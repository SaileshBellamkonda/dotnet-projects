// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// Tests of the name policy as a package outside NetTiller meets it: an activity whose name starts with a word that first-party work reserves, or has the wrong shape, is refused when the package is registered, with fixed text, and nothing is registered.
/// </summary>
public sealed class ContributedNamePolicyTests
{
	private const string SHAPE_OF_RESTCONF = "The name must have the form 'RestConf/Segment', with segments of letters and digits that start with a letter, at most 128 characters in all.";

	private static void AssertRefused<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TActivities>(string pack, string expectedMessage, Func<DeviceActivityContext, TActivities> create)
		where TActivities : class
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => builder.AddContributedActivities(pack, "Other.Package.Activities", null, create)));

		// Assert
		Assert.Equal(expectedMessage, refused.Message);
		Assert.Empty(RestConfActivityHost.ActivityCreators(services));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(TActivities));
	}

	/// <summary>
	/// Verifies that an activity named under a reserved first segment is refused with the shape problem and the reserved-word problem: the pack does not lead the name, and the word is one that first-party work uses.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WithAReservedFirstSegmentUnderThePackOfThePackage_IsRefused()
	{
		AssertRefused<IReservedWorkflowActivities>("RestConf", $"The name at position 0 of the list is refused. {SHAPE_OF_RESTCONF} The name starts with 'Workflow', which first-party steps, activities and workflows reserve. Start the name with the pack name of the package. (Parameter 'names')", static _ => new ReservedWorkflowActivities());
	}

	/// <summary>
	/// Verifies that the reserved words are compared without regard to case: <c>servicenow</c> is as reserved as <c>ServiceNow</c>.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WithAReservedFirstSegmentInAnotherCase_IsRefused()
	{
		AssertRefused<IReservedServiceNowActivities>("RestConf", $"The name at position 0 of the list is refused. {SHAPE_OF_RESTCONF} The name starts with 'servicenow', which first-party steps, activities and workflows reserve. Start the name with the pack name of the package. (Parameter 'names')", static _ => new ReservedServiceNowActivities());
	}

	/// <summary>
	/// Verifies that a pack that is itself a reserved word is refused as an argument, before the names are read.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WithAReservedPack_IsRefused()
	{
		AssertRefused<IReservedItsmActivities>("ITSM", "The pack 'ITSM' is a name that first-party steps, activities and workflows reserve. Choose the pack name of the package. (Parameter 'pack')", static _ => new ReservedItsmActivities());
	}

	/// <summary>
	/// Verifies that a name with the segment <c>NetTiller</c> anywhere after the pack is refused, so that a contributed name can never equal the name of a built-in activity.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WithTheNetTillerSegmentAfterThePack_IsRefused()
	{
		AssertRefused<IContainsNetTillerSegmentActivities>("RestConf", "The name at position 0 of the list is refused. The name contains the segment 'NetTiller', which first-party names use. Rename the segment. (Parameter 'names')", static _ => new ContainsNetTillerSegmentActivities());
	}

	/// <summary>
	/// Verifies that a name that does not start with the pack of the package is refused with the shape problem, and that so is a version that is not <c>V</c> and a whole number.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WithAnotherPackAndABadVersion_IsRefusedWithBothProblems()
	{
		AssertRefused<IForeignPackBadVersionActivities>(
			"RestConf",
			$"The name at position 0 of the list is refused. {SHAPE_OF_RESTCONF} The version must be V followed by a whole number without a leading zero, for example 'V1'. (Parameter 'names')",
			static _ => new ForeignPackBadVersionActivities());
	}

	/// <summary>
	/// Verifies that the contract of a registration must be an interface, as a fixed text, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WithAClassAsTheContract_IsRefused()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(static builder => builder.AddContributedActivities<ReservedWorkflowActivities>("RestConf", "Other.Package.Activities", null, static _ => new ReservedWorkflowActivities())));

		// Assert
		Assert.Equal("The activities must be declared by an interface. (Parameter 'TActivities')", refused.Message);
		Assert.Empty(RestConfActivityHost.ActivityCreators(services));
	}

	// An activity under the first segment Workflow, with the pack RestConf.
	private interface IReservedWorkflowActivities
	{
		[Activity(Name = "Workflow/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	private sealed class ReservedWorkflowActivities : IReservedWorkflowActivities
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	// The same word in lower case.
	private interface IReservedServiceNowActivities
	{
		[Activity(Name = "servicenow/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	private sealed class ReservedServiceNowActivities : IReservedServiceNowActivities
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	// An activity of the pack ITSM, which is a reserved word.
	private interface IReservedItsmActivities
	{
		[Activity(Name = "ITSM/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	private sealed class ReservedItsmActivities : IReservedItsmActivities
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	// An activity whose name holds the segment NetTiller after the pack.
	private interface IContainsNetTillerSegmentActivities
	{
		[Activity(Name = "RestConf/NetTiller/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	private sealed class ContainsNetTillerSegmentActivities : IContainsNetTillerSegmentActivities
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	// An activity under another pack than the one that registers it, with a version that is not of the form V and a whole number.
	private interface IForeignPackBadVersionActivities
	{
		[Activity(Name = "Lab/Echo", Version = "1.0")]
		Task<string> EchoAsync(string text);
	}

	private sealed class ForeignPackBadVersionActivities : IForeignPackBadVersionActivities
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}
}
