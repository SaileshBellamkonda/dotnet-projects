#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using Xunit;

namespace GoldBull.Berth.Tests.Unit.Models;

/// <summary>
/// Covers the values a new model holds. The models keep the names of the Docker Engine API types, so they are qualified here
/// for as long as the client library is still referenced.
/// </summary>
public sealed class ModelDefaultsTest
{
	/// <summary>
	/// Gets the properties that are never <see langword="null" />, per type. The library assigns or fills them before a
	/// parameter modifier runs, so a modifier can use them without a check.
	/// </summary>
	private static readonly Dictionary<Type, string[]> Preset = new()
	{
		[typeof(GoldBull.Berth.Models.CreateContainerParameters)] = ["HostConfig", "Labels", "NetworkingConfig"],
		[typeof(GoldBull.Berth.Models.ImageBuildParameters)] = ["Labels", "Tags"],
		[typeof(GoldBull.Berth.Models.NetworksCreateParameters)] = ["Labels"],
		[typeof(GoldBull.Berth.Models.VolumesCreateParameters)] = ["Labels"],
	};

	/// <summary>
	/// Gets every model class that is not an exception.
	/// </summary>
	public static TheoryData<Type> ModelTypes { get; } = new(typeof(GoldBull.Berth.Models.EmptyStruct).Assembly
		.GetExportedTypes()
		.Where(type => type.Namespace == typeof(GoldBull.Berth.Models.EmptyStruct).Namespace)
		.Where(type => type.IsClass && !typeof(Exception).IsAssignableFrom(type)));

	/// <summary>
	/// A new model holds no values, except empty instances for the preset properties.
	/// </summary>
	/// <param name="modelType">The model type.</param>
	[Theory]
	[MemberData(nameof(ModelTypes))]
	public void NewModelHoldsOnlyPresetValues(Type modelType)
	{
		ArgumentNullException.ThrowIfNull(modelType);

		object model = Activator.CreateInstance(modelType)!; // A class with a public parameterless constructor.
		string[] preset = Preset.GetValueOrDefault(modelType, []);

		foreach (PropertyInfo property in modelType.GetProperties())
		{
			object? value = property.GetValue(model);

			if (preset.Contains(property.Name))
			{
				Assert.NotNull(value);
				continue;
			}

			object? expected = property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null;
			Assert.True(Equals(expected, value), $"{modelType.Name}.{property.Name} is preset.");
		}
	}

	/// <summary>
	/// The preset collections of a create request are empty and belong to their instance.
	/// </summary>
	[Fact]
	public void PresetCollectionsAreEmptyAndNotShared()
	{
		GoldBull.Berth.Models.CreateContainerParameters first = new();
		GoldBull.Berth.Models.CreateContainerParameters second = new();
		first.Labels.Add("key", "value");

		Assert.Empty(second.Labels);
		Assert.NotSame(first.HostConfig, second.HostConfig);
		Assert.NotSame(first.NetworkingConfig, second.NetworkingConfig);
		Assert.Empty(new GoldBull.Berth.Models.ImageBuildParameters().Tags);
	}
}
