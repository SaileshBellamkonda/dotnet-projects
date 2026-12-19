// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// What one operation of a protocol is, stated before it runs: its name, what it does to the device, what it writes and how much.
/// </summary>
/// <remarks>The members are not checked when they are set. The runner refuses a spec that breaks a rule before it connects.</remarks>
[Experimental("GBNP0003", Message = "The operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed record DeviceOperationSpec
{
	private const int MAX_INTENTS = 64;

	private const int MAX_PLANNED_TEXT_LENGTH = 4096;

	/// <summary>Gets the name of the operation: 1 to 64 lower-case ASCII letters, digits, dots or hyphens. It is a constant of the package, never data.</summary>
	public required string Name { get; init; }

	/// <summary>Gets what the operation does to the device.</summary>
	public required DeviceOperationAccess Access { get; init; }

	/// <summary>Gets the writes of the operation, at most 64. A <see cref="DeviceOperationAccess.Write"/> or <see cref="DeviceOperationAccess.Control"/> operation states at least one; a read or a subscription states none. The list is copied.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public IReadOnlyList<DeviceWriteIntent> Writes
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			field = Array.AsReadOnly<DeviceWriteIntent>([.. value]);
		}
	} = [];

	/// <summary>Gets the one-line summary that policies judge for an operation that writes nothing; a read or a subscription must set it. It follows the rules of <see cref="DeviceWriteIntent.Text"/>.</summary>
	public string? Summary { get; init; }

	/// <summary>Gets the number of items of the operation, such as edits or values, at least 1. It is the command count of the audit event.</summary>
	public int ItemCount { get; init; } = 1;

	/// <summary>Gets a value indicating whether the operation is planned only: the work is not run and nothing reaches the device.</summary>
	public bool DryRun { get; init; }

	/// <summary>Gets the redacted rendering that a dry run returns, at most 4,096 characters. It is set only with <see cref="DryRun"/>.</summary>
	public string? PlannedText { get; init; }

	/// <summary>Lists what breaks a rule of the members. Each text begins with the name of the member and quotes no value.</summary>
	/// <returns>The problems, empty when the spec is usable.</returns>
	internal IReadOnlyList<string> Validate()
	{
		List<string> problems = [];
		if (!OperationNames.IsValid(Name))
		{
			problems.Add($"{nameof(Name)} is not 1 to 64 lower-case ASCII letters, digits, dots or hyphens.");
		}

		if (Access == DeviceOperationAccess.Unspecified || !Enum.IsDefined(Access))
		{
			problems.Add($"{nameof(Access)} is not a defined access.");
		}

		if (WritesProblem() is { } writes)
		{
			problems.Add($"{nameof(Writes)} {writes}");
		}

		bool needsSummary = Access is DeviceOperationAccess.Read or DeviceOperationAccess.Subscribe;
		if ((Summary is not null || needsSummary) && !OperationText.IsLine(Summary))
		{
			problems.Add($"{nameof(Summary)} is not one line of 1 to 2048 characters.");
		}

		if (ItemCount < 1)
		{
			problems.Add($"{nameof(ItemCount)} is not positive.");
		}

		if (PlannedText is not null && (!DryRun || PlannedText.Length > MAX_PLANNED_TEXT_LENGTH))
		{
			problems.Add($"{nameof(PlannedText)} is set without a dry run or is longer than 4096 characters.");
		}

		return problems;
	}

	private string? WritesProblem()
	{
		if (Writes.Count > MAX_INTENTS)
		{
			return "holds more than 64 intents.";
		}

		if (Access is DeviceOperationAccess.Write or DeviceOperationAccess.Control && Writes.Count == 0)
		{
			return "is empty, and an operation that writes or controls states what it does.";
		}

		if (Access is DeviceOperationAccess.Read or DeviceOperationAccess.Subscribe && Writes.Count > 0)
		{
			return "is not empty, and a read or a subscription writes nothing.";
		}

		foreach (DeviceWriteIntent intent in Writes)
		{
			if (intent is null || !Enum.IsDefined(intent.Kind) || !OperationText.IsLine(intent.Text))
			{
				return "holds an intent without a defined kind and one line of 1 to 2048 characters.";
			}

			if (intent.Commit is not null && intent.Kind != WriteKind.Commit)
			{
				return "holds commit details on an intent that is not a commit.";
			}
		}

		return null;
	}
}
