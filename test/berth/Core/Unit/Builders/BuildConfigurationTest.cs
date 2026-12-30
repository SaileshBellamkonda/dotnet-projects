// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Builders;

[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "xUnit creates the theory data from its type.")]
[SuppressMessage("Performance", "CA1861:Avoid constant arrays as arguments", Justification = "Inline expected values keep each test readable.")]
public sealed class BuildConfigurationTest
{
	[Theory]
	[InlineData(null, null, null)]
	[InlineData(null, "B", "B")]
	[InlineData("A", null, "A")]
	[InlineData("A", "B", "B")]
	public void CombineReferenceTypes(
		string? oldValue,
		string? newValue,
		string? expected)
	{
		string? actual = BuildConfiguration.Combine(oldValue, newValue);
		Assert.Equal(expected, actual);
	}

	[Theory]
	[ClassData(typeof(EnumerableCombinationTestData))]
	public void CombineEnumerables(
		IEnumerable<string>? oldValue,
		IEnumerable<string>? newValue,
		IEnumerable<string> expected)
	{
		IEnumerable<string> actual = BuildConfiguration.Combine(oldValue, newValue);
		Assert.Equal(expected?.OrderBy(item => item), actual?.OrderBy(item => item));
	}

	[Theory]
	[ClassData(typeof(ReadOnlyListCombinationTestData))]
	public void CombineReadOnlyLists(
		IReadOnlyList<string>? oldValue,
		IReadOnlyList<string>? newValue,
		IReadOnlyList<string> expected)
	{
		IReadOnlyList<string> actual = BuildConfiguration.Combine(oldValue, newValue);
		Assert.Equal(expected, actual);
	}

	[Theory]
	[ClassData(typeof(DictionaryCombinationTestData))]
	public void CombineReadOnlyDictionaries(
		string[]? oldEntries,
		string[]? newEntries,
		string[] expectedEntries)
	{
		IReadOnlyDictionary<string, string>? oldValue = ToDictionary(oldEntries);
		IReadOnlyDictionary<string, string>? newValue = ToDictionary(newEntries);
		IReadOnlyDictionary<string, string> expected = ToDictionary(expectedEntries);
		IReadOnlyDictionary<string, string> actual = BuildConfiguration.Combine(oldValue, newValue);
		Assert.Equal(expected, actual);
	}

	[Theory]
	[ClassData(typeof(ComposableEnumerableCombinationTestData))]
	public void CombineComposableEnumerables(
		string[]? oldItems,
		string[]? newItems,
		IEnumerable<string> expected,
		bool overwrite)
	{
		ComposableEnumerable<string>? oldValue = oldItems is null ? null : new AppendEnumerable<string>(oldItems);
		ComposableEnumerable<string>? newValue = newItems is null ? null : overwrite ? new OverwriteEnumerable<string>(newItems) : new AppendEnumerable<string>(newItems);
		ComposableEnumerable<string> actual = BuildConfiguration.Combine(oldValue, newValue);
		Assert.Equal(expected, actual);
	}

	[Theory]
	[ClassData(typeof(AppendEnumerableTestData))]
	public void AppendEnumerableCompose(
		IEnumerable<string> oldValue,
		IEnumerable<string> newValue,
		IEnumerable<string> expected)
	{
		AppendEnumerable<string> append = new(newValue);
		ComposableEnumerable<string> result = append.Compose(oldValue);
		Assert.Equal(expected, result);
	}

	[Theory]
	[ClassData(typeof(OverwriteEnumerableTestData))]
	public void OverwriteEnumerableCompose(
		IEnumerable<string> oldValue,
		IEnumerable<string> newValue,
		IEnumerable<string> expected)
	{
		OverwriteEnumerable<string> overwrite = new(newValue);
		ComposableEnumerable<string> result = overwrite.Compose(oldValue);
		Assert.Equal(expected, result);
	}

	[Theory]
	[ClassData(typeof(AppendDictionaryTestData))]
	public void AppendDictionaryCompose(
		string[] oldEntries,
		string[] newEntries,
		string[] expectedEntries)
	{
		IReadOnlyDictionary<string, string> oldValue = ToDictionary(oldEntries);
		IReadOnlyDictionary<string, string> newValue = ToDictionary(newEntries);
		IReadOnlyDictionary<string, string> expected = ToDictionary(expectedEntries);
		AppendDictionary<string, string> append = new(newValue);
		ComposableDictionary<string, string> result = append.Compose(oldValue);
		Assert.Equal(expected, result);
	}

	[Theory]
	[ClassData(typeof(OverwriteDictionaryTestData))]
	public void OverwriteDictionaryCompose(
		string[] oldEntries,
		string[] newEntries,
		string[] expectedEntries)
	{
		IReadOnlyDictionary<string, string> oldValue = ToDictionary(oldEntries);
		IReadOnlyDictionary<string, string> newValue = ToDictionary(newEntries);
		IReadOnlyDictionary<string, string> expected = ToDictionary(expectedEntries);
		OverwriteDictionary<string, string> overwrite = new(newValue);
		ComposableDictionary<string, string> result = overwrite.Compose(oldValue);
		Assert.Equal(expected, result);
	}

	[Fact]
	public void ComposableEnumerableHandlesNullCollection()
	{
		AppendEnumerable<string> append = new(null!);
		Assert.Empty(append);

		OverwriteEnumerable<string> overwrite = new(null!);
		Assert.Empty(overwrite);
	}

	[Fact]
	public void ComposableDictionaryHandlesNullDictionary()
	{
		AppendDictionary<string, string> append = new(null);
		Assert.Empty(append);

		OverwriteDictionary<string, string> overwrite = new(null);
		Assert.Empty(overwrite);
	}

	[return: NotNullIfNotNull(nameof(entries))]
	private static Dictionary<string, string>? ToDictionary(string[]? entries)
		=> entries?.Select(static entry => entry.Split('=')).ToDictionary(static pair => pair[0], static pair => pair[1]);

	private sealed class EnumerableCombinationTestData
		: TheoryData<
				string[]?,
				string[]?,
				string[]
			>
	{
		public EnumerableCombinationTestData()
		{
			Add(null,
					null,
					[]);

			Add(null,
					["2"],
					["2"]);

			Add(["1"],
					null,
					["1"]);

			Add(["1"],
					["2"],
					["1", "2"]);

			Add(["1", "2", "3"],
					["2", "3", "4"],
					["1", "2", "2", "3", "3", "4"]);
		}
	}

	private sealed class ReadOnlyListCombinationTestData
		: TheoryData<
				string[]?,
				string[]?,
				string[]
			>
	{
		public ReadOnlyListCombinationTestData()
		{
			Add(null,
					null,
					[]);

			Add(null,
					["2"],
					["2"]);

			Add(["1"],
					null,
					["1"]);

			Add(["1"],
					["2"],
					["1", "2"]);

			Add(["1", "2", "3"],
					["2", "3", "4"],
					["1", "2", "3", "2", "3", "4"]);
		}
	}

	private sealed class DictionaryCombinationTestData
		: TheoryData<
				string[]?,
				string[]?,
				string[]
			>
	{
		public DictionaryCombinationTestData()
		{
			Add(null,
					null,
					[]);

			Add(["A=A"],
					null,
					["A=A"]);

			Add(null,
					["B=B"],
					["B=B"]);

			Add(["A=old", "B=B"],
					["A=new"],
					["A=new", "B=B"]);
		}
	}

	private sealed class ComposableEnumerableCombinationTestData
		: TheoryData<
				string[]?,
				string[]?,
				string[],
				bool
			>
	{
		public ComposableEnumerableCombinationTestData()
		{
			Add(null,
					null,
					[],
				false);

			Add(null,
					["2"],
					["2"],
				false);

			Add(["1"],
					null,
					["1"],
				false);

			Add(["1"],
					["2"],
					["1", "2"],
				false);

			Add(["1", "2"],
					["3", "4"],
					["3", "4"],
				true);

			Add(["1", "2", "3"],
					["4", "5"],
					["1", "2", "3", "4", "5"],
				false);
		}
	}

	private sealed class AppendEnumerableTestData
		: TheoryData<
				string[],
				string[],
				string[]
			>
	{
		public AppendEnumerableTestData()
		{
			Add([],
					[],
					[]);

			Add(["old"],
					[],
					["old"]);

			Add([],
					["new"],
					["new"]);

			Add(["old"],
					["new"],
					["old", "new"]);

			Add(["1", "2"],
					["3", "4"],
					["1", "2", "3", "4"]);

			Add(["A", "B", "C"],
					["X", "Y"],
					["A", "B", "C", "X", "Y"]);
		}
	}

	private sealed class OverwriteEnumerableTestData
		: TheoryData<
				string[],
				string[],
				string[]
			>
	{
		public OverwriteEnumerableTestData()
		{
			Add([],
					[],
					[]);

			Add(["old"],
					[],
					[]);

			Add([],
					["new"],
					["new"]);

			Add(["old"],
					["new"],
					["new"]);

			Add(["1", "2"],
					["3", "4"],
					["3", "4"]);

			Add(["A", "B", "C"],
					["X", "Y", "Z"],
					["X", "Y", "Z"]);
		}
	}

	private sealed class AppendDictionaryTestData
		: TheoryData<
				string[],
				string[],
				string[]
			>
	{
		public AppendDictionaryTestData()
		{
			Add([],
					[],
					[]);

			Add(["A=old"],
					[],
					["A=old"]);

			Add([],
					["B=new"],
					["B=new"]);

			Add(["A=old"],
					["B=new"],
					["A=old", "B=new"]);

			Add(["A=old", "B=keep"],
					["A=new"],
					["A=new", "B=keep"]);
		}
	}

	private sealed class OverwriteDictionaryTestData
		: TheoryData<
				string[],
				string[],
				string[]
			>
	{
		public OverwriteDictionaryTestData()
		{
			Add([],
					[],
					[]);

			Add(["A=old"],
					[],
					[]);

			Add([],
					["B=new"],
					["B=new"]);

			Add(["A=old"],
					["B=new"],
					["B=new"]);

			Add(["A=old", "B=ignore"],
					["A=new", "C=keep"],
					["A=new", "C=keep"]);
		}
	}
}
