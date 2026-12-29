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
		IReadOnlyDictionary<string, string>? oldValue,
		IReadOnlyDictionary<string, string>? newValue,
		IReadOnlyDictionary<string, string> expected)
	{
		IReadOnlyDictionary<string, string> actual = BuildConfiguration.Combine(oldValue, newValue);
		Assert.Equal(expected, actual);
	}

	[Theory]
	[ClassData(typeof(ComposableEnumerableCombinationTestData))]
	public void CombineComposableEnumerables(
		ComposableEnumerable<string>? oldValue,
		ComposableEnumerable<string>? newValue,
		IEnumerable<string> expected)
	{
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
		IReadOnlyDictionary<string, string> oldValue,
		IReadOnlyDictionary<string, string> newValue,
		IReadOnlyDictionary<string, string> expected)
	{
		AppendDictionary<string, string> append = new(newValue);
		ComposableDictionary<string, string> result = append.Compose(oldValue);
		Assert.Equal(expected, result);
	}

	[Theory]
	[ClassData(typeof(OverwriteDictionaryTestData))]
	public void OverwriteDictionaryCompose(
		IReadOnlyDictionary<string, string> oldValue,
		IReadOnlyDictionary<string, string> newValue,
		IReadOnlyDictionary<string, string> expected)
	{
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

	private sealed class EnumerableCombinationTestData
		: TheoryData<
				IEnumerable<string>?,
				IEnumerable<string>?,
				IEnumerable<string>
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
				IReadOnlyList<string>?,
				IReadOnlyList<string>?,
				IReadOnlyList<string>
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
				IReadOnlyDictionary<string, string>?,
				IReadOnlyDictionary<string, string>?,
				IReadOnlyDictionary<string, string>
			>
	{
		public DictionaryCombinationTestData()
		{
			Add(null,
					null,
					new Dictionary<string, string>());

			Add(new Dictionary<string, string> { ["A"] = "A" },
					null,
					new Dictionary<string, string> { ["A"] = "A" });

			Add(null,
					new Dictionary<string, string> { ["B"] = "B" },
					new Dictionary<string, string> { ["B"] = "B" });

			Add(new Dictionary<string, string> { ["A"] = "old", ["B"] = "B" },
					new Dictionary<string, string> { ["A"] = "new" },
					new Dictionary<string, string> { ["A"] = "new", ["B"] = "B" });
		}
	}

	private sealed class ComposableEnumerableCombinationTestData
		: TheoryData<
				ComposableEnumerable<string>?,
				ComposableEnumerable<string>?,
				IEnumerable<string>
			>
	{
		public ComposableEnumerableCombinationTestData()
		{
			Add(null,
					null,
					[]);

			Add(null,
					new AppendEnumerable<string>(["2"]),
					["2"]);

			Add(new AppendEnumerable<string>(["1"]),
					null,
					["1"]);

			Add(new AppendEnumerable<string>(["1"]),
					new AppendEnumerable<string>(["2"]),
					["1", "2"]);

			Add(new AppendEnumerable<string>(["1", "2"]),
					new OverwriteEnumerable<string>(["3", "4"]),
					["3", "4"]);

			Add(new AppendEnumerable<string>(["1", "2", "3"]),
					new AppendEnumerable<string>(["4", "5"]),
					["1", "2", "3", "4", "5"]);
		}
	}

	private sealed class AppendEnumerableTestData
		: TheoryData<
				IEnumerable<string>,
				IEnumerable<string>,
				IEnumerable<string>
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
				IEnumerable<string>,
				IEnumerable<string>,
				IEnumerable<string>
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
				IReadOnlyDictionary<string, string>,
				IReadOnlyDictionary<string, string>,
				IReadOnlyDictionary<string, string>
			>
	{
		public AppendDictionaryTestData()
		{
			Add(new Dictionary<string, string>(),
					new Dictionary<string, string>(),
					new Dictionary<string, string>());

			Add(new Dictionary<string, string> { ["A"] = "old" },
					new Dictionary<string, string>(),
					new Dictionary<string, string> { ["A"] = "old" });

			Add(new Dictionary<string, string>(),
					new Dictionary<string, string> { ["B"] = "new" },
					new Dictionary<string, string> { ["B"] = "new" });

			Add(new Dictionary<string, string> { ["A"] = "old" },
					new Dictionary<string, string> { ["B"] = "new" },
					new Dictionary<string, string> { ["A"] = "old", ["B"] = "new" });

			Add(new Dictionary<string, string> { ["A"] = "old", ["B"] = "keep" },
					new Dictionary<string, string> { ["A"] = "new" },
					new Dictionary<string, string> { ["A"] = "new", ["B"] = "keep" });
		}
	}

	private sealed class OverwriteDictionaryTestData
		: TheoryData<
				IReadOnlyDictionary<string, string>,
				IReadOnlyDictionary<string, string>,
				IReadOnlyDictionary<string, string>
			>
	{
		public OverwriteDictionaryTestData()
		{
			Add(new Dictionary<string, string>(),
					new Dictionary<string, string>(),
					new Dictionary<string, string>());

			Add(new Dictionary<string, string> { ["A"] = "old" },
					new Dictionary<string, string>(),
					new Dictionary<string, string>());

			Add(new Dictionary<string, string>(),
					new Dictionary<string, string> { ["B"] = "new" },
					new Dictionary<string, string> { ["B"] = "new" });

			Add(new Dictionary<string, string> { ["A"] = "old" },
					new Dictionary<string, string> { ["B"] = "new" },
					new Dictionary<string, string> { ["B"] = "new" });

			Add(new Dictionary<string, string> { ["A"] = "old", ["B"] = "ignore" },
					new Dictionary<string, string> { ["A"] = "new", ["C"] = "keep" },
					new Dictionary<string, string> { ["A"] = "new", ["C"] = "keep" });
		}
	}
}
