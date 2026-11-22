// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="PortDownInputValidation"/>: every rule that fails the workflow before anything is scheduled.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownInputValidationTests
{
	private static PortDownInputV2 BaseInput(IReadOnlyList<string>? interfaces = null) => new(new DeviceTargetV2("r1", "r1"), interfaces ?? ["Gi0/1"]);

	#region ValidateActions

	/// <summary>Verifies that every combination of the two flags, and their combination, is valid.</summary>
	[Theory]
	[InlineData(PortDownActions.Diagnose)]
	[InlineData(PortDownActions.Remediate)]
	[InlineData(PortDownActions.DiagnoseAndRemediate)]
	public void ValidateActions_DefinedValues_AreValid(PortDownActions actions)
	{
		// Act & Assert
		Assert.Null(PortDownInputValidation.ValidateActions(actions));
	}

	/// <summary>Verifies that an unset or undefined flags value is rejected instead of silently running as Diagnosed with no diagnostics.</summary>
	[Theory]
	[InlineData((PortDownActions)0)]
	[InlineData((PortDownActions)4)]
	public void ValidateActions_UnsetOrUndefinedValue_IsRejected(PortDownActions actions)
	{
		// Act & Assert
		Assert.Equal("The actions must be Diagnose, Remediate, or DiagnoseAndRemediate.", PortDownInputValidation.ValidateActions(actions));
	}

	#endregion

	#region ValidateSchedule

	/// <summary>Verifies that a negative span is reported with a capitalized, specific message.</summary>
	[Fact]
	public void ValidateSchedule_NegativeHoldDown_IsRejectedWithACapitalizedMessage()
	{
		// Arrange
		PortDownInputV2 input = BaseInput() with { HoldDown = TimeSpan.FromSeconds(-1) };

		// Act & Assert
		Assert.Equal("The hold-down must not be negative.", PortDownInputValidation.ValidateSchedule(input));
	}

	#endregion

	#region ValidateInterfaces

	/// <summary>Verifies that a missing list and an empty list are rejected with the same message.</summary>
	/// <param name="empty"><see langword="true"/> for an empty list, <see langword="false"/> for a missing one.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ValidateInterfaces_MissingOrEmptyList_IsRejected(bool empty)
	{
		// Arrange
		IReadOnlyList<string>? interfaces = empty ? [] : null;

		// Act & Assert
		Assert.Equal("At least one interface is required.", PortDownInputValidation.ValidateInterfaces(interfaces));
	}

	/// <summary>Verifies that a name outside the safe interface-name grammar is rejected by index.</summary>
	[Fact]
	public void ValidateInterfaces_NameOutsideTheSafeGrammar_IsRejectedByIndex()
	{
		// Act & Assert
		Assert.Equal("Interface #0 is not a valid interface name.", PortDownInputValidation.ValidateInterfaces(["Gi0/1; reload"]));
	}

	/// <summary>Verifies that a name with a line break at its end is rejected like one with a line break inside, so no name can end in a second command or an empty line.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Gi0/1\n")]
	[InlineData("Gi0/1\r\n")]
	[InlineData("Gi0/1\r")]
	public void ValidateInterfaces_NameWithATrailingLineBreak_IsRejectedByIndex(string name)
	{
		// Act & Assert
		Assert.Equal("Interface #1 is not a valid interface name.", PortDownInputValidation.ValidateInterfaces(["Gi0/1", name]));
	}

	/// <summary>Verifies that a name repeated case-insensitively is rejected by the index of the later occurrence.</summary>
	[Fact]
	public void ValidateInterfaces_NameRepeatedIgnoringCase_IsRejectedByIndex()
	{
		// Act & Assert
		Assert.Equal("Interface #1 repeats the name of an earlier interface; names must be unique.", PortDownInputValidation.ValidateInterfaces(["gi0/1", "GI0/1"]));
	}

	/// <summary>Verifies that a list longer than the cap is rejected with the supplied and allowed counts.</summary>
	[Fact]
	public void ValidateInterfaces_AboveTheCap_IsRejectedWithBothCounts()
	{
		// Arrange
		string[] interfaces = [.. Enumerable.Range(1, NetTillerWorkflowConstants.MAX_PORT_INTERFACES + 1).Select(index => "Gi0/" + index.ToString(CultureInfo.InvariantCulture))];

		// Act & Assert
		Assert.Equal(
			string.Create(CultureInfo.InvariantCulture, $"A port-down run accepts at most {NetTillerWorkflowConstants.MAX_PORT_INTERFACES} interfaces but {interfaces.Length} were supplied."),
			PortDownInputValidation.ValidateInterfaces(interfaces));
	}

	#endregion

	#region Collecting every problem

	/// <summary>Verifies that every invalid or repeated name of the list is reported by its index, and a repeat is judged only for a name that is valid.</summary>
	[Fact]
	public void CollectInterfaces_SeveralFaults_ReportsEveryOneByIndex()
	{
		// Arrange
		ValidationProblems problems = new();

		// Act
		PortDownInputValidation.CollectInterfaces(["Gi0/1", "bad name", "gi0/1", "", "Gi0/2"], problems);

		// Assert
		Assert.Equal(
			[
				"Interface #1 is not a valid interface name.",
				"Interface #2 repeats the name of an earlier interface; names must be unique.",
				"Interface #3 is not a valid interface name.",
			],
			problems.Messages);
	}

	/// <summary>Verifies that every fault of the schedule is reported, the span checks each on their own: a negative span, one above the bound, and the two spans that must be positive.</summary>
	[Fact]
	public void CollectSchedule_SeveralFaults_ReportsEveryOne()
	{
		// Arrange
		PortDownInputV2 input = BaseInput() with
		{
			MaxBounceAttempts = 0,
			HoldDown = TimeSpan.FromSeconds(-1),
			BounceDelay = TimeSpan.MaxValue,
			RecoveryTimeout = TimeSpan.Zero,
			RecoveryInterval = TimeSpan.Zero,
			StabilizationPeriod = TimeSpan.FromSeconds(-5),
		};
		ValidationProblems problems = new();

		// Act
		PortDownInputValidation.CollectSchedule(input, problems);

		// Assert
		Assert.Equal(
			[
				"The maximum bounce attempts must be between 1 and 3.",
				"The hold-down must not be negative.",
				"The bounce delay must not exceed 366 days.",
				"The stabilization period must not be negative.",
				"The recovery timeout must be positive.",
				"The recovery interval must be positive.",
			],
			problems.Messages);
	}

	/// <summary>Verifies that an invalid allow pattern and an invalid deny pattern are both reported, and that the first-problem form returns the first of them.</summary>
	[Fact]
	public void CollectPolicy_BothListsInvalid_ReportsBoth()
	{
		// Arrange
		PortDownInputV2 input = BaseInput() with { AllowPatterns = ["("], DenyPatterns = ["Gi", "["] };
		ValidationProblems problems = new();

		// Act
		PortDownInputValidation.CollectPolicy(input, problems);

		// Assert
		Assert.Equal(["The allow pattern #0 is not a valid regular expression.", "The deny pattern #1 is not a valid regular expression."], problems.Messages);
		Assert.Equal(problems.Messages[0], PortDownInputValidation.ValidatePolicy(input));
	}

	#endregion
}
