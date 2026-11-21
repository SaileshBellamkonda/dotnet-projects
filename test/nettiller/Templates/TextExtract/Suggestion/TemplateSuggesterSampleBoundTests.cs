// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Tests of the bound on the number of samples: a list that breaks it is refused from its count, before anything is copied out of it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateSuggesterSampleBoundTests
{
	/// <summary>A list with no sample or with more than sixteen is refused with the count in the message and without being enumerated or indexed.</summary>
	/// <param name="count">The count that the list reports.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(17)]
	[InlineData(int.MaxValue)]
	public void Suggest_SampleCountOutOfBounds_IsRefusedWithoutReadingTheList(int count)
	{
		// Arrange
		UnreadableSamples samples = new(count);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => TemplateSuggester.Suggest(samples));

		// Assert
		Assert.Equal("samples", refused.ParamName);
		Assert.StartsWith(count.ToString(CultureInfo.InvariantCulture) + " samples were given", refused.Message, StringComparison.Ordinal);
	}

	// A list that has a count and fails on every other member, so a test sees any read of it.
	private sealed class UnreadableSamples(int count) : IReadOnlyList<string>
	{
		public int Count => count;

		public string this[int index] => throw new NotSupportedException("The list was indexed.");

		public IEnumerator<string> GetEnumerator() => throw new NotSupportedException("The list was enumerated.");

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}
}
