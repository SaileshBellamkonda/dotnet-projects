// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class DefaultGroupContributionTests
{
	#region The same group and the same name

	/// <summary>
	/// Verifies that contributing the same group again, which a package does when its registration method is called twice, changes nothing: the group stays in the set once and is applied once, whether the repeat comes before or after the first <c>AddNetTiller</c>.
	/// </summary>
	[Fact]
	public void Contribute_TheSameGroupAgain_ChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		DefaultGroup group = package.Container(PACKAGE_CONTAINER);
		DefaultGroups.Contribute(services, group);
		DefaultGroups.Contribute(services, group);

		// Act
		_ = services.AddNetTiller();
		DefaultGroups.Contribute(services, group);
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
		Assert.Single(DefaultSet.Find(services)!.Groups, static group => group.Name == PACKAGE_CONTAINER);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(DefaultSet));
	}

	/// <summary>
	/// Verifies that a group that is equal to the one the set has, but is another object (a copy of it, which is what a registration method that makes its group anew over the same delegates contributes), changes nothing: the first group stays, and
	/// it is applied once.
	/// </summary>
	[Fact]
	public void Contribute_AnEqualButDistinctGroup_ChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		DefaultGroup group = package.Container(PACKAGE_CONTAINER);
		DefaultGroup copy = group with { };
		DefaultGroups.Contribute(services, group);
		_ = services.AddNetTiller();

		// Act
		DefaultGroups.Contribute(services, copy);
		_ = services.AddNetTiller();

		// Assert
		Assert.NotSame(group, copy);
		Assert.Equal(group, copy);
		Assert.Same(group, Assert.Single(DefaultSet.Find(services)!.Groups, static candidate => candidate.Name == PACKAGE_CONTAINER));
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
	}

	/// <summary>
	/// Verifies that a second group that is made over the same static delegates, with the same name and scope, is the same group by the equality of the record: contributing it changes nothing, before and after the first <c>AddNetTiller</c>, and it
	/// does not throw.
	/// </summary>
	[Fact]
	public void Contribute_AGroupMadeAgainOverTheSameStaticDelegates_IsTheSameGroup_AndChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		DefaultGroup first = new("shared", FeatureScope.Domain, _sharedApply, _sharedRemove);
		DefaultGroup second = new("shared", FeatureScope.Domain, _sharedApply, _sharedRemove);
		DefaultGroups.Contribute(services, first);

		// Act
		Exception? beforeFailure = Record.Exception(() => DefaultGroups.Contribute(services, second));
		_ = services.AddNetTiller();
		Exception? afterFailure = Record.Exception(() => DefaultGroups.Contribute(services, second));

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(first, second);
		Assert.Null(beforeFailure);
		Assert.Null(afterFailure);
		Assert.Same(first, Assert.Single(DefaultSet.Find(services)!.Groups, static candidate => candidate.Name == "shared"));
	}

	/// <summary>
	/// Verifies that a group that is made anew, with a lambda that captures state, on every call is a different group even when its name is the same: the second contribution is refused with an <see cref="ArgumentException"/> for the parameter
	/// <c>group</c> whose message tells to keep the group in a static field or property, and the first group is the one that is applied.
	/// </summary>
	[Fact]
	public void Contribute_AGroupMadeAnewWithACapturingLambdaOnEachCall_IsADifferentGroup_AndThrowsWithTheHint()
	{
		// Arrange
		ServiceCollection services = new();
		List<string> log = [];
		DefaultGroup first = Capturing("capturing", log);
		DefaultGroup second = Capturing("capturing", log);
		DefaultGroups.Contribute(services, first);

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => DefaultGroups.Contribute(services, second));
		_ = services.AddNetTiller();

		// Assert
		Assert.NotEqual(first, second);
		Assert.Equal("group", failure.ParamName);
		Assert.Contains("Two default groups have the same name.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("static field or property", failure.Message, StringComparison.Ordinal);
		Assert.Same(first, Assert.Single(DefaultSet.Find(services)!.Groups, static candidate => candidate.Name == "capturing"));
		Assert.Equal(["apply capturing " + UNKEYED], log);
	}

	/// <summary>
	/// Verifies that a different group with a name that the set has already is refused with an <see cref="ArgumentException"/> for the parameter <c>group</c>, whether the name is a package's or one of NetTiller.Core, that the set is unchanged, that
	/// the group that held the name is the one that is applied, and that the refused group is never applied.
	/// </summary>
	/// <param name="name">The name that the refused group has.</param>
	[Theory]
	[InlineData(PACKAGE_CONTAINER)]
	[InlineData("signature-detector")]
	[InlineData("built-in-redaction-rules")]
	public void Contribute_ADifferentGroupWithANameThatTheSetHas_Throws_AndChangesNothing(string name)
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		Package refused = new();
		DefaultGroups.Contribute(services, package.Container(PACKAGE_CONTAINER));
		string[] namesBefore = [.. DefaultSet.Find(services)!.Groups.Select(static group => group.Name)];

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => DefaultGroups.Contribute(services, refused.Domain(name)));
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal("group", failure.ParamName);
		Assert.Equal(namesBefore, DefaultSet.Find(services)!.Groups.Select(static group => group.Name));
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
		Assert.Empty(refused.Events);
	}

	/// <summary>
	/// Verifies that a group that cannot be applied is refused with the exception of its defect, of exactly that type, for the parameter that holds the defect: a missing group, name or applier is an <see cref="ArgumentNullException"/>, a blank
	/// name an <see cref="ArgumentException"/> and a scope that is no member an <see cref="ArgumentOutOfRangeException"/>. A refused contribution leaves the collection as it was: no latch is made for it.
	/// </summary>
	/// <param name="problem">Which defect the group has.</param>
	/// <param name="exceptionType">The exact type of the exception.</param>
	/// <param name="parameterName">The name of the parameter that the exception names.</param>
	[Theory]
	[InlineData("blank", typeof(ArgumentException), "group.Name")]
	[InlineData("null-name", typeof(ArgumentNullException), "group.Name")]
	[InlineData("no-apply", typeof(ArgumentNullException), "group.Apply")]
	[InlineData("no-scope", typeof(ArgumentOutOfRangeException), "group")]
	[InlineData("null-group", typeof(ArgumentNullException), "group")]
	public void Contribute_WithAGroupThatCannotBeApplied_Throws_AndLeavesTheCollectionAlone(string problem, Type exceptionType, string parameterName)
	{
		// Arrange
		ServiceCollection services = new();
		DefaultGroup valid = Silent("valid");
		DefaultGroup? group = problem switch
		{
			"blank" => valid with { Name = " " },
			"null-name" => valid with { Name = null! },
			"no-apply" => valid with { Apply = null! },
			"no-scope" => valid with { Scope = (FeatureScope)99 },
			_ => null,
		};

		// Act
		ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() => DefaultGroups.Contribute(services, group!));

		// Assert
		Assert.Equal(exceptionType, failure.GetType());
		Assert.Equal(parameterName, failure.ParamName);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that a contribution without a service collection is refused with an <see cref="ArgumentNullException"/> for the parameter <c>services</c>.
	/// </summary>
	[Fact]
	public void Contribute_WithoutAServiceCollection_Throws()
	{
		// Arrange
		DefaultGroup group = Silent("valid");

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => DefaultGroups.Contribute(null!, group));

		// Assert
		Assert.Equal("services", failure.ParamName);
	}

	#endregion
}
