// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the extension dictionary of <see cref="PlatformDescriptor"/>: the defensive copy, the typed read, the derived copy, and the validation of the keys, the values and their paths.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformDescriptorExtensionTests
{
	private const string KEY_MESSAGE = "An extension key is lower case: a letter, then letters, digits, dots, hyphens, and underscores, at most 64 characters.";

	private const string NULL_MESSAGE = "An extension must not be null.";

	private const string MISMATCH_MESSAGE = "The key of an extension must equal the key it is held under.";

	private static Dictionary<string, IPlatformExtension> Map(params IEnumerable<IPlatformExtension> extensions) =>
		extensions.ToDictionary(static extension => extension.Key, static extension => extension, StringComparer.Ordinal);

	private static PlatformDescriptor Of(IReadOnlyDictionary<string, IPlatformExtension>? extensions) => new() { Name = "acme_os", Extensions = extensions! };

	private static IReadOnlyList<PlatformViolation> ExtensionViolations(PlatformDescriptor descriptor) =>
		[.. descriptor.Validate().Where(static violation => violation.Path.StartsWith("Extensions[", StringComparison.Ordinal))];

	#region The dictionary

	/// <summary>
	/// Verifies that a descriptor carries no extension by default, and that the empty dictionary is the shared frozen one.
	/// </summary>
	[Fact]
	public void Extensions_ByDefault_IsTheSharedEmptyDictionary()
	{
		// Act
		PlatformDescriptor descriptor = new() { Name = "acme_os" };

		// Assert
		Assert.Empty(descriptor.Extensions);
		Assert.Same(FrozenDictionary<string, IPlatformExtension>.Empty, descriptor.Extensions);
	}

	/// <summary>
	/// Verifies that a null or an empty dictionary becomes the shared empty one, so the empty case never costs an allocation.
	/// </summary>
	[Fact]
	public void Extensions_AssignedNullOrEmpty_IsTheSharedEmptyDictionary()
	{
		// Act
		PlatformDescriptor fromNull = Of(null);
		PlatformDescriptor fromEmpty = Of(new Dictionary<string, IPlatformExtension>());

		// Assert
		Assert.Same(FrozenDictionary<string, IPlatformExtension>.Empty, fromNull.Extensions);
		Assert.Same(FrozenDictionary<string, IPlatformExtension>.Empty, fromEmpty.Extensions);
	}

	/// <summary>
	/// Verifies that the dictionary is copied when it is assigned, so the one a creator keeps cannot change the descriptor, and that the copy is frozen.
	/// </summary>
	[Fact]
	public void Extensions_Assigned_IsACopyThatTheSourceCannotChange()
	{
		// Arrange
		StubExtension first = new("acme.first");
		Dictionary<string, IPlatformExtension> source = Map(first);
		PlatformDescriptor descriptor = Of(source);

		// Act
		source["acme.second"] = new StubExtension("acme.second");
		_ = source.Remove("acme.first");

		// Assert
		Assert.NotSame(source, descriptor.Extensions);
		Assert.IsAssignableFrom<FrozenDictionary<string, IPlatformExtension>>(descriptor.Extensions);
		Assert.Equal(["acme.first"], descriptor.Extensions.Keys);
		Assert.Same(first, descriptor.Extensions["acme.first"]);
	}

	/// <summary>
	/// Verifies that a source that compares keys ignoring case is keyed by exact text in the descriptor: an upper-case key is found only as it was written, and it fails the key grammar.
	/// </summary>
	[Fact]
	public void Extensions_AssignedACaseInsensitiveSource_AreKeyedByExactText()
	{
		// Arrange
		Dictionary<string, IPlatformExtension> source = new(StringComparer.OrdinalIgnoreCase) { ["Port-State"] = new StubExtension("Port-State") };
		PlatformDescriptor descriptor = Of(source);

		// Act
		bool lower = descriptor.TryGetExtension("port-state", out StubExtension? found);
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(descriptor);

		// Assert
		Assert.False(lower);
		Assert.Null(found);
		Assert.True(descriptor.Extensions.ContainsKey("Port-State"));
		Assert.Equal(new PlatformViolation("Extensions[0]", KEY_MESSAGE), Assert.Single(violations));
	}

	/// <summary>
	/// Verifies that a derived descriptor shares the dictionary of the one it was made from, and that setting the dictionary replaces it.
	/// </summary>
	[Fact]
	public void Extensions_ThroughAWithExpression_AreSharedUnlessSet()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(Map(new StubExtension("acme.first")));

		// Act
		PlatformDescriptor renamed = descriptor with { Name = "acme_other" };
		PlatformDescriptor cleared = descriptor with { Extensions = new Dictionary<string, IPlatformExtension>() };

		// Assert
		Assert.Same(descriptor.Extensions, renamed.Extensions);
		Assert.Empty(cleared.Extensions);
		Assert.Single(descriptor.Extensions);
	}

	#endregion

	#region The typed read

	/// <summary>
	/// Verifies that the typed read returns the extension of a key that holds the type that was asked for.
	/// </summary>
	[Fact]
	public void TryGetExtension_WithTheKeyAndTheType_ReturnsTheExtension()
	{
		// Arrange
		StubExtension extension = new("acme.first");
		PlatformDescriptor descriptor = Of(Map(extension));

		// Act
		bool found = descriptor.TryGetExtension("acme.first", out StubExtension? read);

		// Assert
		Assert.True(found);
		Assert.Same(extension, read);
	}

	/// <summary>
	/// Verifies that the typed read is also answered for the interface type.
	/// </summary>
	[Fact]
	public void TryGetExtension_AsTheInterface_ReturnsTheExtension()
	{
		// Arrange
		StubExtension extension = new("acme.first");
		PlatformDescriptor descriptor = Of(Map(extension));

		// Act
		bool found = descriptor.TryGetExtension("acme.first", out IPlatformExtension? read);

		// Assert
		Assert.True(found);
		Assert.Same(extension, read);
	}

	/// <summary>
	/// Verifies that the typed read does not answer for a key the descriptor does not hold, nor for a key that holds another type, and does not answer for a null value.
	/// </summary>
	[Fact]
	public void TryGetExtension_ForAMissingKeyAnotherTypeOrANullValue_ReturnsFalse()
	{
		// Arrange
		Dictionary<string, IPlatformExtension> map = Map(new StubExtension("acme.first"), new OtherExtension("acme.other"));
		map["acme.empty"] = null!;
		PlatformDescriptor descriptor = Of(map);

		// Act
		bool missing = descriptor.TryGetExtension("acme.missing", out StubExtension? one);
		bool other = descriptor.TryGetExtension("acme.first", out OtherExtension? two);
		bool empty = descriptor.TryGetExtension("acme.empty", out StubExtension? three);
		bool upper = descriptor.TryGetExtension("ACME.FIRST", out StubExtension? four);
		bool reverse = descriptor.TryGetExtension("acme.other", out StubExtension? five);

		// Assert
		Assert.False(missing);
		Assert.False(other);
		Assert.False(empty);
		Assert.False(upper);
		Assert.False(reverse);
		Assert.Null(one);
		Assert.Null(two);
		Assert.Null(three);
		Assert.Null(four);
		Assert.Null(five);
	}

	/// <summary>
	/// Verifies that a null key is refused.
	/// </summary>
	[Fact]
	public void TryGetExtension_WithANullKey_Throws()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(null);

		// Act & Assert
		_ = Assert.Throws<ArgumentNullException>(() => descriptor.TryGetExtension(null!, out StubExtension? _));
	}

	#endregion

	#region WithExtension

	/// <summary>
	/// Verifies that the extension is added under its own key, that the other extensions are kept, and that the descriptor it was called on does not change.
	/// </summary>
	[Fact]
	public void WithExtension_WithANewKey_AddsItAndLeavesTheOriginalAlone()
	{
		// Arrange
		StubExtension first = new("acme.first");
		StubExtension second = new("acme.second");
		PlatformDescriptor original = Of(Map(first));

		// Act
		PlatformDescriptor derived = original.WithExtension(second);

		// Assert
		Assert.NotSame(original, derived);
		Assert.Equal(["acme.first", "acme.second"], derived.Extensions.Keys.Order(StringComparer.Ordinal));
		Assert.Same(first, derived.Extensions["acme.first"]);
		Assert.Same(second, derived.Extensions["acme.second"]);
		Assert.Single(original.Extensions);
		Assert.Equal("acme_os", derived.Name);
	}

	/// <summary>
	/// Verifies that an extension with the key of an entry replaces that entry.
	/// </summary>
	[Fact]
	public void WithExtension_WithAKeyThatIsHeld_ReplacesTheEntry()
	{
		// Arrange
		StubExtension old = new("acme.first", "old");
		StubExtension replacement = new("acme.first", "new");
		PlatformDescriptor original = Of(Map(old));

		// Act
		PlatformDescriptor derived = original.WithExtension(replacement);

		// Assert
		Assert.Same(replacement, Assert.Single(derived.Extensions).Value);
		Assert.Same(old, Assert.Single(original.Extensions).Value);
	}

	/// <summary>
	/// Verifies that a descriptor with no extension can be given one, and that the result is a frozen copy.
	/// </summary>
	[Fact]
	public void WithExtension_OnADescriptorWithoutExtensions_AddsTheFirstOne()
	{
		// Arrange
		StubExtension extension = new("acme.first");

		// Act
		PlatformDescriptor derived = new PlatformDescriptor { Name = "acme_os" }.WithExtension(extension);

		// Assert
		Assert.IsAssignableFrom<FrozenDictionary<string, IPlatformExtension>>(derived.Extensions);
		Assert.True(derived.TryGetExtension("acme.first", out StubExtension? read));
		Assert.Same(extension, read);
	}

	/// <summary>
	/// Verifies that a key that is not valid is not refused here, but is reported by the validation of the descriptor like any other.
	/// </summary>
	[Fact]
	public void WithExtension_WithAKeyThatIsNotValid_IsReportedByTheValidation()
	{
		// Act
		PlatformDescriptor derived = new PlatformDescriptor { Name = "acme_os" }.WithExtension(new StubExtension("Not-Valid"));

		// Assert
		Assert.Equal(new PlatformViolation("Extensions[0]", KEY_MESSAGE), Assert.Single(ExtensionViolations(derived)));
	}

	/// <summary>
	/// Verifies that a null extension and an extension without a key are refused, because neither can be held under a key.
	/// </summary>
	[Fact]
	public void WithExtension_WithoutAnExtensionOrItsKey_Throws()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(null);

		// Act
		ArgumentNullException noExtension = Assert.Throws<ArgumentNullException>(() => descriptor.WithExtension(null!));
		ArgumentException noKey = Assert.Throws<ArgumentException>(() => descriptor.WithExtension(new StubExtension(null!)));

		// Assert
		Assert.Equal("extension", noExtension.ParamName);
		Assert.Equal("extension", noKey.ParamName);
		Assert.DoesNotContain("StubExtension", noKey.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Validation

	/// <summary>
	/// Verifies that a descriptor whose extensions are valid reports nothing for them.
	/// </summary>
	[Fact]
	public void Validate_WithValidExtensions_ReportsNothing()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(Map(new StubExtension("port-state"), new StubExtension("contoso.change-window"), new StubExtension("a_b")));

		// Act & Assert
		Assert.Empty(descriptor.Validate());
	}

	/// <summary>
	/// Verifies the grammar of a key: a lower-case letter, then at most 63 lower-case letters, digits, dots, hyphens and underscores.
	/// </summary>
	[Theory]
	[InlineData("a", true)]
	[InlineData("port-state", true)]
	[InlineData("contoso.change-window", true)]
	[InlineData("a_b.c-d9", true)]
	[InlineData("", false)]
	[InlineData(" ", false)]
	[InlineData("Port-State", false)]
	[InlineData("pOrt", false)]
	[InlineData("9a", false)]
	[InlineData("-a", false)]
	[InlineData(".a", false)]
	[InlineData("_a", false)]
	[InlineData("a b", false)]
	[InlineData(" a", false)]
	[InlineData("a ", false)]
	[InlineData("a/b", false)]
	[InlineData("a\n", false)]
	[InlineData("éa", false)]
	[InlineData("aé", false)]
	[InlineData(null, false)]
	public void IsExtensionKey_FollowsTheGrammar(string? key, bool valid)
	{
		// Act & Assert
		Assert.Equal(valid, DescriptorChecks.IsExtensionKey(key));
	}

	/// <summary>
	/// Verifies that a key of 64 characters is valid and a key of 65 is not.
	/// </summary>
	[Fact]
	public void IsExtensionKey_AtTheLengthLimit_IsValidAndOneBeyondIsNot()
	{
		// Act & Assert
		Assert.True(DescriptorChecks.IsExtensionKey(new string('a', 64)));
		Assert.False(DescriptorChecks.IsExtensionKey(new string('a', 65)));
	}

	/// <summary>
	/// Verifies that a key that is not valid is reported by its position and that the message does not quote it.
	/// </summary>
	[Fact]
	public void Validate_WithAKeyThatIsNotValid_ReportsItByPositionWithoutQuotingIt()
	{
		// Arrange
		const string KEY = "Quoted-Marker-5d2c";
		PlatformDescriptor descriptor = Of(Map(new StubExtension(KEY)));

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		PlatformViolation violation = Assert.Single(violations);
		Assert.Equal(new PlatformViolation("Extensions[0]", KEY_MESSAGE), violation);
		Assert.DoesNotContain("Marker-5d2c", violation.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the keys are judged in ordinal order, where upper case sorts before lower case, so the position of an entry does not depend on the order the dictionary enumerates in.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralKeys_NumbersThemInOrdinalOrder()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(Map(new StubExtension("a-ok"), new StubExtension("Bad"), new StubExtension("Alpha"), new StubExtension("zeta-ok"), new StubExtension("9bad")));

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(descriptor);

		// Assert
		Assert.Equal(["Extensions[0]", "Extensions[1]", "Extensions[2]"], violations.Select(static violation => violation.Path));
		Assert.All(violations, static violation => Assert.Equal(KEY_MESSAGE, violation.Message));
	}

	/// <summary>
	/// Verifies that the value of a key that is not valid is not validated, because its path would quote the key.
	/// </summary>
	[Fact]
	public void Validate_WithAKeyThatIsNotValid_DoesNotValidateItsValue()
	{
		// Arrange
		Dictionary<string, IPlatformExtension> map = new(StringComparer.Ordinal)
		{
			["Bad-Key"] = new StubExtension("Bad-Key") { Problems = ["Member"] },
			["Worse-Key"] = null!,
			["Other-Key"] = new StubExtension("other-key"),
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(Of(map));

		// Assert
		Assert.Equal(["Extensions[0]", "Extensions[1]", "Extensions[2]"], violations.Select(static violation => violation.Path));
		Assert.All(violations, static violation => Assert.Equal(KEY_MESSAGE, violation.Message));
	}

	/// <summary>
	/// Verifies that a null value is reported at the path of its key.
	/// </summary>
	[Fact]
	public void Validate_WithANullValue_ReportsItAtTheKey()
	{
		// Arrange
		Dictionary<string, IPlatformExtension> map = new(StringComparer.Ordinal) { ["acme.empty"] = null! };

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(Of(map));

		// Assert
		Assert.Equal(new PlatformViolation("Extensions[acme.empty]", NULL_MESSAGE), Assert.Single(violations));
	}

	/// <summary>
	/// Verifies that a value that reports another key than the one it is held under is reported at the path of the dictionary key, and that its own problems are still reported.
	/// </summary>
	[Fact]
	public void Validate_WithAValueOfAnotherKey_ReportsTheMismatchAndTheProblemsOfTheValue()
	{
		// Arrange
		Dictionary<string, IPlatformExtension> map = new(StringComparer.Ordinal) { ["acme.held"] = new StubExtension("acme.reported") { Problems = ["Member[0]"] } };

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(Of(map));

		// Assert
		Assert.Equal(
			[new PlatformViolation("Extensions[acme.held]", MISMATCH_MESSAGE), new PlatformViolation("Extensions[acme.held].Member[0]", "The stub is broken.")],
			violations);
	}

	/// <summary>
	/// Verifies that a value that reports no key at all is a mismatch, and that nothing throws.
	/// </summary>
	[Fact]
	public void Validate_WithAValueWithoutAKey_ReportsAMismatch()
	{
		// Arrange
		Dictionary<string, IPlatformExtension> map = new(StringComparer.Ordinal) { ["acme.held"] = new StubExtension(null!) };

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(Of(map));

		// Assert
		Assert.Equal(new PlatformViolation("Extensions[acme.held]", MISMATCH_MESSAGE), Assert.Single(violations));
	}

	/// <summary>
	/// Verifies that the problems of a value are reported under the path of its key, so a bad member reads as a path into the extension.
	/// </summary>
	[Fact]
	public void Validate_WithAValueThatIsNotValid_ReportsItsProblemsUnderTheKey()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(Map(new StubExtension("port-state") { Problems = ["DiagnosticCommands[0]", "StatusCommand"] }, new StubExtension("acme.fine")));

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(descriptor);

		// Assert
		Assert.Equal(["Extensions[port-state].DiagnosticCommands[0]", "Extensions[port-state].StatusCommand"], violations.Select(static violation => violation.Path));
	}

	/// <summary>
	/// Verifies where the extension problems sit among the others: after the problems of the detection signatures and before the checks of the parts against each other, which is the order of the members.
	/// </summary>
	[Fact]
	public void Validate_WithProblemsInSeveralParts_ReportsTheExtensionsAfterDetectionAndBeforeTheAgreement()
	{
		// Arrange
		PlatformDescriptor descriptor = new()
		{
			Name = "acme_os",
			Detection = [null!],
			Extensions = Map(new StubExtension("acme.first") { Problems = ["Member"] }),
			Config = new ConfigSpec { EnterCommand = "configure terminal", ExitCommand = "end" },
		};

		// Act
		string[] paths = [.. descriptor.Validate().Select(static violation => violation.Path)];

		// Assert
		int detection = Array.IndexOf(paths, "Detection[0]");
		int extension = Array.IndexOf(paths, "Extensions[acme.first].Member");
		int agreement = Array.IndexOf(paths, "Commit.Model");
		Assert.True(detection >= 0 && extension > detection && agreement > extension, string.Join(", ", paths));
	}

	/// <summary>
	/// Verifies that a driver cannot be built on a descriptor whose extension is not valid, and that the message names the path.
	/// </summary>
	[Fact]
	public void DeviceDriver_OnADescriptorWithAnInvalidExtension_ThrowsNamingThePath()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(Map(new StubExtension("acme.first") { Problems = ["Member[1]"] }));

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => new DescriptorDriver(descriptor));

		// Assert
		Assert.Contains("Extensions[acme.first].Member[1]: The stub is broken.", failure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region The shared checks

	/// <summary>
	/// Verifies that the shared checks fill any collection of violations, not only a list, because an extension is handed a collection and reports into it.
	/// </summary>
	[Fact]
	public void SharedChecks_WithACollectionThatIsNotAList_AddViolations()
	{
		// Arrange
		LinkedList<PlatformViolation> violations = new();

		// Act
		DescriptorChecks.Add(violations, "One", "First problem.");
		DescriptorChecks.Command(violations, "Two", "a\nb");
		DescriptorChecks.Pattern(violations, "Three", "(", RegexOptions.NonBacktracking);
		DescriptorChecks.Positive(violations, "Four", TimeSpan.Zero);
		DescriptorChecks.Settle(violations, "Five", TimeSpan.FromMinutes(1));

		// Assert
		Assert.Equal(["One", "Two", "Three", "Four", "Five"], violations.Select(static violation => violation.Path));
	}

	#endregion

	private sealed record OtherExtension(string Key) : IPlatformExtension
	{
		public void Validate(string path, ICollection<PlatformViolation> violations)
		{
		}
	}
}
