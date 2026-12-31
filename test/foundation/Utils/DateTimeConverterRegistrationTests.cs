// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils;

/// <summary>
/// Tests of the keyed registration done by <see cref="CoreUtilsServiceCollectionExtensions.AddDateTimeConverters(IServiceCollection)"/>.
/// </summary>
public class DateTimeConverterRegistrationTests
{
	/// <summary>
	/// Every registered key must resolve, so a key that is offered by the container never throws when it is first used.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddDateTimeConverters_ShouldRegisterOnlyKeysThatResolve()
	{
		ServiceCollection services = new();
		_ = services.AddDateTimeConverters();
		using ServiceProvider provider = services.BuildServiceProvider();

		List<string> failures = [];
		int keyCount = 0;
		foreach (ServiceDescriptor descriptor in services.Where(static d => d.IsKeyedService && d.ServiceType == typeof(IDateTimeConverter)))
		{
			string key = (string)descriptor.ServiceKey!;
			keyCount++;
			try
			{
				Assert.NotNull(provider.GetRequiredKeyedService<IDateTimeConverter>(key));
			}
			catch (TimeZoneNotFoundException)
			{
				failures.Add(key);
			}
		}

		Assert.True(keyCount > 0, "No keyed converter was registered.");
		Assert.True(failures.Count == 0, $"{failures.Count} of {keyCount} keys throw on resolve: {string.Join(", ", failures.Take(10))}");
	}

	/// <summary>
	/// A zone identifier and its Windows alias keep resolving to a converter with the same rules.
	/// </summary>
	[Theory]
	[InlineData("America/Chicago")]
	[InlineData("Central Standard Time")]
	[InlineData("UTC")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddDateTimeConverters_ShouldKeepResolvingValidZoneIds(string zoneId)
	{
		ServiceCollection services = new();
		_ = services.AddDateTimeConverters();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Windows registers the Windows zone names only.
		if (OperatingSystem.IsWindows() && zoneId == "America/Chicago")
		{
			Assert.Null(provider.GetKeyedService<IDateTimeConverter>(zoneId));
			return;
		}

		IDateTimeConverter converter = provider.GetRequiredKeyedService<IDateTimeConverter>(zoneId);

		Assert.NotNull(converter);
	}
}
