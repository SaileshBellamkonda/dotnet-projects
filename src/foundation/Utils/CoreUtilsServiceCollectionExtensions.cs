// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.Internal;

namespace GoldBull.Utils;

/// <summary>
/// Provides extension methods to register timezone-aware <see cref="IDateTimeConverter"/> services for dependency injection.
/// </summary>
/// <remarks>
/// <para>
/// Enables keyed and default registration of date/time converters for all system timezones, supporting multi-region and testable applications. Designed for use with .NET dependency injection.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddDateTimeConverters();
/// var converter = provider.GetRequiredKeyedService&lt;IDateTimeConverter&gt;(&quot;Pacific Standard Time&quot;);
/// </code>
/// </example>
/// <seealso cref="IServiceCollection"/>
/// <seealso cref="IDateTimeConverter"/>
/// <seealso cref="DefaultDateTimeConverter"/>
/// <seealso cref="TimeZoneInfo"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency injection in .NET</seealso>
public static class CoreUtilsServiceCollectionExtensions
{
	/// <summary>
	/// Registers <see cref="IDateTimeConverter"/> services for all system timezones, enabling keyed injection for timezone-specific conversions.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to configure. Must not be <see langword="null"/>.</param>
	/// <returns>The <see cref="IServiceCollection"/> for fluent method chaining.</returns>
	/// <remarks>
	/// <para>
	/// Registers a singleton converter for each timezone using <see cref="TimeZoneInfo.Id"/> and <see cref="TimeZoneInfo.StandardName"/> as keys. Use <see cref="AddDefaultDateTimeConverterService(IServiceCollection, string?)"/> for custom or default (UTC) registration.
	/// </para>
	/// <para>
	/// Also registers each zone under its equivalent Windows timezone identifier via <see cref="TimeZoneInfo.TryConvertIanaIdToWindowsId(string, out string?)"/>, so keys such as &quot;Tokyo Standard Time&quot; resolve consistently whether the host OS enumerates timezones using Windows or IANA identifiers. Each key is resolved fresh, by <see cref="DefaultDateTimeConverter"/> itself, whenever the keyed service is requested, rather than bound to whichever zone happened to produce the key during enumeration &#8212; a Windows timezone ID can be shared by several IANA zones (for example, several Windows-CST-bucket zones in Mexico/Canada besides &quot;America/Chicago&quot;), so binding to the enumeration order would risk registering the wrong region's daylight-saving rules under a given key.
	/// </para>
	/// <para>
	/// Only a key that the converter can resolve on the local system is registered, so resolving a registered key never throws <see cref="TimeZoneNotFoundException"/>.
	/// A display name that is not a zone identifier on the host (for example a standard name such as &quot;Coordinated Universal Time&quot; on a host that knows the zone only by its IANA
	/// identifier) is skipped. When two zones offer the same key, the first registration wins and later ones are ignored.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddDateTimeConverters();
	/// var converter = provider.GetRequiredKeyedService&lt;IDateTimeConverter&gt;(&quot;Pacific Standard Time&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="IDateTimeConverter"/>
	/// <seealso cref="DefaultDateTimeConverter"/>
	/// <seealso cref="TimeZoneInfo.GetSystemTimeZones()"/>
	/// <seealso cref="AddDefaultDateTimeConverterService(IServiceCollection, string?)"/>
	public static IServiceCollection AddDateTimeConverters(this IServiceCollection services)
	{
		// A key that was already seen is skipped without being checked again: the first registration wins.
		HashSet<string> seenKeys = new(StringComparer.Ordinal);

		void RegisterIfResolvable(string key)
		{
			if (seenKeys.Add(key) && DefaultDateTimeConverter.CanResolveTimeZone(key))
			{
				_ = services.AddDefaultDateTimeConverterService(key);
			}
		}

		// Register a DefaultDateTimeConverter for each system timezone to support timezone-specific operations
		foreach (TimeZoneInfo zone in TimeZoneInfo.GetSystemTimeZones())
		{
			// Register a keyed singleton for each time zone
			RegisterIfResolvable(zone.Id);
			RegisterIfResolvable(zone.StandardName);

			// On non-Windows hosts, TimeZoneInfo.Id/StandardName come from IANA/ICU data, not the Windows
			// registry, so a caller-supplied Windows ID (e.g. "Tokyo Standard Time") would otherwise never
			// match a registered key. Register the Windows-style alias too; this is a no-op on Windows,
			// where zone.Id is already the Windows ID and the conversion below simply fails to find one.
			if (TimeZoneInfo.TryConvertIanaIdToWindowsId(zone.Id, out string? windowsId))
			{
				RegisterIfResolvable(windowsId);
			}
		}
		return services.AddDefaultDateTimeConverterService(); // Register default (UTC) converter
	}

	/// <summary>
	/// Registers a <see cref="DefaultDateTimeConverter"/> as a default (UTC) or keyed (timezone-specific) singleton service.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to register with. Must not be <see langword="null"/>.</param>
	/// <param name="serviceKey">Optional service key for keyed registration (timezone name). If <see langword="null"/> or empty, registers as default (UTC).</param>
	/// <returns>The <see cref="IServiceCollection"/> for fluent method chaining.</returns>
	/// <remarks>
	/// <para>
	/// Registers as default if <paramref name="serviceKey"/> is null or empty; otherwise, registers as a keyed singleton for the specified timezone.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddDefaultDateTimeConverterService(&quot;Eastern Standard Time&quot;);
	/// var converter = provider.GetRequiredKeyedService&lt;IDateTimeConverter&gt;(&quot;Eastern Standard Time&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="DefaultDateTimeConverter"/>
	/// <seealso cref="IDateTimeConverter"/>
	/// <seealso cref="ServiceCollectionServiceExtensions"/>
	/// <seealso cref="ServiceCollectionDescriptorExtensions"/>
	private static IServiceCollection AddDefaultDateTimeConverterService(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			// Register as default singleton using UTC timezone
			serviceDescriptors.TryAddSingleton<IDateTimeConverter, DefaultDateTimeConverter>();
		}
		else
		{
			// Register as keyed singleton for the specified timezone
			serviceDescriptors.TryAddKeyedSingleton<IDateTimeConverter>(serviceKey, (_, _) => new DefaultDateTimeConverter(serviceKey));
		}
		return serviceDescriptors;
	}
}
