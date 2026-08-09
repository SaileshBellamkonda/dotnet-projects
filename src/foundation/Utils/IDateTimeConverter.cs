// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils;

/// <summary>
/// Contract for converting and formatting <see cref="DateTime"/> and <see cref="DateTimeOffset"/> values.
/// </summary>
/// <remarks>
/// <para>
/// <b>Overview:</b> This interface abstracts all date/time conversion and formatting logic, allowing implementations to encapsulate:
/// <list type="bullet">
///   <item>Timezone normalization (e.g., UTC, local, custom zones) for distributed/cloud-native systems</item>
///   <item>Consistent formatting for logging, serialization, and user interfaces</item>
///   <item>Cultural and locale-specific adaptations for internationalization</item>
///   <item>Custom business rules (e.g., fiscal calendars, compliance requirements)</item>
///   <item>Extensibility for future standards (e.g., ISO 8601, RFC 3339, leap seconds)</item>
/// </list>
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
///   <item>Injecting timezone-aware converters into services, controllers, or background jobs</item>
///   <item>Formatting timestamps for audit logs, API responses, or database storage</item>
///   <item>Standardizing date/time representations across microservices and APIs</item>
///   <item>Supporting multi-tenant, multi-region, and SaaS architectures</item>
///   <item>Enabling compliance with internationalization, localization, and regulatory standards</item>
///   <item>Mocking or substituting time logic for deterministic testing</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration Notes:</b>
/// <list type="bullet">
///   <item>Designed for use with dependency injection and service registration patterns</item>
///   <item>See <see cref="CoreUtilsServiceCollectionExtensions"/> for registration helpers</item>
///   <item>Integrates with ASP.NET Core, .NET Generic Host, and custom DI containers</item>
///   <item>Supports configuration-driven timezone and format selection</item>
/// </list>
/// </para>
/// <para>
/// <b>Security &amp; Performance:</b>
/// <list type="bullet">
///   <item>Ensure correct timezone and format handling to avoid data loss, ambiguity, or compliance issues</item>
///   <item>Use immutable and thread-safe implementations for reliability in concurrent environments</item>
///   <item>Validate input and output formats to prevent injection and serialization vulnerabilities</item>
///   <item>Document all custom logic and edge cases for maintainability</item>
/// </list>
/// </para>
/// <para>
/// <b>Extensibility:</b>
/// <list type="bullet">
///   <item>Easily extendable for new date/time standards, custom formats, and business rules</item>
///   <item>Implementers should document all extensions and provide usage examples</item>
///   <item>Support for future .NET and platform date/time APIs is recommended</item>
/// </list>
/// </para>
/// <para>
/// <b>Best Practices:</b>
/// <list type="bullet">
///   <item>Always validate input and output formats</item>
///   <item>Use thread-safe and immutable implementations</item>
///   <item>Document custom conversion logic and business rules</item>
///   <item>Integrate with centralized configuration for timezone management</item>
///   <item>Prefer <see langword="DateTimeOffset"/> for unambiguous timestamps</item>
///   <item>Handle <see langword="DateTimeKind.Unspecified"/> explicitly</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var converter = serviceProvider.GetRequiredService&lt;IDateTimeConverter&gt;();
/// var utc = converter.Convert(DateTime.Now);
/// var formatted = converter.Format(DateTime.UtcNow);
/// // For offset-aware scenarios:
/// var offset = converter.Convert(DateTimeOffset.Now);
/// var formattedOffset = converter.Format(DateTimeOffset.UtcNow);
/// </code>
/// </example>
/// <seealso cref="DateTime"/>
/// <seealso cref="DateTimeOffset"/>
/// <seealso cref="CoreUtilsServiceCollectionExtensions"/>
/// <seealso href="https://learn.microsoft.com/dotnet/standard/datetime/"/>
public interface IDateTimeConverter
{
	/// <summary>
	/// Converts a <see cref="DateTime"/> value, supporting timezone normalization, precision adjustment, or other custom transformations as required by the implementation.
	/// </summary>
	/// <param name="value">The <see cref="DateTime"/> value to convert. May be in local, UTC, or unspecified kind.</param>
	/// <returns>The converted <see cref="DateTime"/> value, normalized or transformed according to the implementation's logic.</returns>
	/// <remarks>
	/// <para>
	/// Use for converting timestamps to a standard timezone (e.g., UTC), truncating to specific precision, or applying business rules for date/time handling.
	/// </para>
	/// <para>
	/// <b>Thread Safety:</b> Implementations should be thread-safe and stateless where possible.
	/// </para>
	/// </remarks>
	DateTime Convert(DateTime value);

	/// <summary>
	/// Converts a <see cref="DateTimeOffset"/> value, supporting offset normalization, timezone conversion, or other custom transformations as required by the implementation.
	/// </summary>
	/// <param name="value">The <see cref="DateTimeOffset"/> value to convert. May represent any offset or timezone.</param>
	/// <returns>The converted <see cref="DateTimeOffset"/> value, normalized or transformed according to the implementation's logic.</returns>
	/// <remarks>
	/// <para>
	/// Use for converting timestamps to a standard offset, normalizing to UTC, or applying business rules for offset handling.
	/// </para>
	/// <para>
	/// <b>Thread Safety:</b> Implementations should be thread-safe and stateless where possible.
	/// </para>
	/// </remarks>
	DateTimeOffset Convert(DateTimeOffset value);

	/// <summary>
	/// Formats a <see cref="DateTime"/> value to a <see cref="string"/> representation, supporting custom format patterns, culture-specific settings, or standardized outputs.
	/// </summary>
	/// <param name="value">The <see cref="DateTime"/> value to format. May be in any kind or timezone.</param>
	/// <param name="format">An optional custom format string. When <see langword="null"/>, the implementation's default format is used.</param>
	/// <returns>The formatted <see cref="string"/> representation of the <see cref="DateTime"/>, as defined by the implementation.</returns>
	/// <remarks>
	/// <para>
	/// Formatting may include ISO 8601, RFC 1123, or custom patterns, and may be culture-aware or invariant depending on requirements.
	/// </para>
	/// <para>
	/// <b>Usage:</b> Use for logging, serialization, or user-facing display of date/time values.
	/// </para>
	/// </remarks>
	string Format(DateTime value, string? format = null);

	/// <summary>
	/// Formats a <see cref="DateTimeOffset"/> value to a <see cref="string"/> representation, supporting custom format patterns, culture-specific settings, and inclusion of offset information.
	/// </summary>
	/// <param name="value">The <see cref="DateTimeOffset"/> value to format. May represent any offset or timezone.</param>
	/// <param name="format">An optional custom format string. When <see langword="null"/>, the implementation's default format is used.</param>
	/// <returns>The formatted <see cref="string"/> representation of the <see cref="DateTimeOffset"/>, as defined by the implementation.</returns>
	/// <remarks>
	/// <para>
	/// Formatting may include offset information, ISO 8601, RFC 1123, or custom patterns, and may be culture-aware or invariant depending on requirements.
	/// </para>
	/// <para>
	/// <b>Usage:</b> Use for logging, serialization, or user-facing display of date/time values with offset awareness.
	/// </para>
	/// </remarks>
	string Format(DateTimeOffset value, string? format = null);
}
