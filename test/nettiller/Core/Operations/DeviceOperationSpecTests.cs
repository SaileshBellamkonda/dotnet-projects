// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental operation vocabulary

using System.Reflection;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Tests of <see cref="DeviceOperationSpec"/> and <see cref="DeviceWriteIntent"/>: the defaults, every validation rule and the experimental mark of the vocabulary.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationSpecTests
{
	private static DeviceWriteIntent Intent(string text = "echo set /a", WriteKind kind = WriteKind.Operation) => new() { Kind = kind, Text = text };

	private static DeviceOperationSpec Read() => new() { Name = "loopback.get", Access = DeviceOperationAccess.Read, Summary = "echo get /a" };

	private static DeviceOperationSpec Write() => new() { Name = "echo.set", Access = DeviceOperationAccess.Write, Writes = [Intent()] };

	/// <summary>
	/// Verifies the values of a spec that sets the required members only.
	/// </summary>
	[Fact]
	public void Spec_WithRequiredMembersOnly_HasTheDefaults()
	{
		// Act
		DeviceOperationSpec spec = new() { Name = "echo.set", Access = DeviceOperationAccess.Write };

		// Assert
		Assert.Empty(spec.Writes);
		Assert.Null(spec.Summary);
		Assert.Equal(1, spec.ItemCount);
		Assert.False(spec.DryRun);
		Assert.Null(spec.PlannedText);
	}

	/// <summary>
	/// Verifies that specs that keep every rule have no problem, including the longest texts and the most intents.
	/// </summary>
	[Fact]
	public void Validate_OfUsableSpecs_IsEmpty()
	{
		// Arrange
		DeviceOperationSpec[] usable =
		[
			Read(),
			Write(),
			Read() with { Access = DeviceOperationAccess.Subscribe, Name = new string('a', 64), Summary = new string('s', 2048), ItemCount = 7 },
			Write() with { Access = DeviceOperationAccess.Control, Writes = [.. Enumerable.Repeat(Intent(new string('t', 2048)), 64)], Summary = "echo set" },
			Write() with { Writes = [Intent("echo commit", WriteKind.Commit) with { Commit = new CommitDetail { Label = "x" } }] },
			Write() with { DryRun = true, PlannedText = new string('p', 4096) },
			Write() with { DryRun = true },
		];

		// Act and Assert
		Assert.All(usable, static spec => Assert.Empty(spec.Validate()));
	}

	/// <summary>
	/// Verifies that each value that breaks a rule is reported once, with the name of the member.
	/// </summary>
	/// <param name="member">The member that the case breaks.</param>
	[Theory]
	[InlineData("Name")]
	[InlineData("Access")]
	[InlineData("Writes")]
	[InlineData("Summary")]
	[InlineData("ItemCount")]
	[InlineData("PlannedText")]
	public void Validate_OfABrokenSpec_NamesTheMember(string member)
	{
		// Arrange
		DeviceOperationSpec[] broken = member switch
		{
			"Name" => [Write() with { Name = "" }, Write() with { Name = "Echo.set" }, Write() with { Name = "echo_set" }, Write() with { Name = new string('a', 65) }],
			"Access" => [Write() with { Access = DeviceOperationAccess.Unspecified }, Write() with { Access = (DeviceOperationAccess)9 }],
			"Writes" =>
			[
				Write() with { Writes = [] },
				Write() with { Access = DeviceOperationAccess.Control, Writes = [] },
				Read() with { Writes = [Intent()] },
				Read() with { Access = DeviceOperationAccess.Subscribe, Writes = [Intent()] },
				Write() with { Writes = [.. Enumerable.Repeat(Intent(), 65)] },
				Write() with { Writes = [null!] },
				Write() with { Writes = [Intent(" ")] },
				Write() with { Writes = [Intent("a\nb")] },
				Write() with { Writes = [Intent("a\u2028b")] },
				Write() with { Writes = [Intent(new string('t', 2049))] },
				Write() with { Writes = [Intent(kind: (WriteKind)99)] },
				Write() with { Writes = [Intent() with { Commit = new CommitDetail() }] },
			],
			"Summary" => [Read() with { Summary = null }, Read() with { Summary = " " }, Write() with { Summary = "a\tb" }, Read() with { Summary = new string('s', 2049) }],
			"ItemCount" => [Write() with { ItemCount = 0 }],
			_ => [Write() with { PlannedText = "planned" }, Write() with { DryRun = true, PlannedText = new string('p', 4097) }],
		};

		// Act and Assert
		Assert.All(broken, spec => Assert.StartsWith(member, Assert.Single(spec.Validate()), StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the list of intents is a copy.
	/// </summary>
	[Fact]
	public void Writes_AreCopied()
	{
		// Arrange
		List<DeviceWriteIntent> source = [Intent()];
		DeviceOperationSpec spec = Write() with { Writes = source };

		// Act
		source.Clear();

		// Assert
		_ = Assert.Single(spec.Writes);
		_ = Assert.Throws<ArgumentNullException>(() => Write() with { Writes = null! });
	}

	/// <summary>
	/// Verifies that the vocabulary carries the experimental mark, and the new member of the probe result too.
	/// </summary>
	[Fact]
	public void TheVocabulary_IsMarkedExperimental()
	{
		// Arrange
		MemberInfo[] marked =
		[
			typeof(IDeviceOperationRunner),
			typeof(DeviceOperationSpec),
			typeof(DeviceWriteIntent),
			typeof(DeviceOperationOutcome<>),
			typeof(DeviceOperationScope),
			typeof(DeviceIntentText),
			typeof(DeviceProbeResult).GetProperty(nameof(DeviceProbeResult.Protocol))!,
		];

		// Act and Assert
		Assert.All(marked, static member => Assert.Equal("GBNP0003", member.GetCustomAttribute<ExperimentalAttribute>()?.DiagnosticId));
		DeviceOperationOutcome<int> outcome = new(true, 3, null);
		Assert.Equal((true, 3, null), (outcome.Executed, outcome.Value, outcome.PlannedText));
	}
}
