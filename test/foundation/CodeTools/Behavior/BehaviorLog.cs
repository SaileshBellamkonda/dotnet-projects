// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// Log methods the generator implements when this test project is compiled, so the behavior tests exercise the real pipeline
/// (analyzer loading, additional files, generated code) and not only an in-process driver.
/// </summary>
/// <remarks>
/// Translations live in <c>LogMessages.de.resx</c>, <c>LogMessages.de-AT.resx</c> and <c>LogMessages.fr-FR.resx</c> next to this file.
/// </remarks>
internal static partial class BehaviorLog
{
	[LocalizedLoggerMessage(1, LogLevel.Information, "Order {OrderId} costs {Amount:N2} on {Date:d}.", EventName = "OrderPlaced")]
	public static partial void OrderPlaced(ILogger logger, int orderId, decimal amount, DateTime date);

	[LocalizedLoggerMessage(2, LogLevel.Warning, "Disk {Disk} is {Percent:P0} full after {Count} writes.")]
	public static partial void DiskFull(ILogger logger, string disk, double percent, int count);

	[LocalizedLoggerMessage(3, LogLevel.Error, "Operation {Operation} failed.")]
	public static partial void OperationFailed(ILogger logger, string operation, Exception exception);

	[LocalizedLoggerMessage("Dynamic level for {Value}.")]
	public static partial void Dynamic(ILogger logger, LogLevel level, int value);

	[LocalizedLoggerMessage(LogLevel.Information, "Price {Price:C}.")]
	public static partial void Price(ILogger logger, decimal price, CultureInfo culture);

	[LocalizedLoggerMessage(LogLevel.Information, "Price {Price:C} (ambient).")]
	public static partial void AmbientPrice(ILogger logger, decimal price);

	[LocalizedLoggerMessage(LogLevel.Information, "Nullable {Name} {Count} {Items}.")]
	public static partial void Nullables(ILogger logger, string? name, int? count, IEnumerable<int>? items);

	[LocalizedLoggerMessage(LogLevel.Debug, "Skipped check {Id}.", SkipEnabledCheck = true)]
	public static partial void SkipsEnabledCheck(ILogger logger, int id);

	[LocalizedLoggerMessage(LogLevel.Information, "Plain message.")]
	public static partial void Plain(ILogger? logger);

	[LocalizedLoggerMessage(LogLevel.Information, "Greeting {Name}.")]
	public static partial void Greeting(this ILogger? logger, string name);

	[LocalizedLoggerMessage(LogLevel.Information, "Aligned [{Name,8}] [{Name,-8}] [{Name,8:X}].")]
	public static partial void Aligned(ILogger logger, string name);

	[LocalizedLoggerMessage(LogLevel.Information, "Call {Phone} mail {Email}.")]
	public static partial void Classified(ILogger logger, [PhoneNumberData] string phone, [EmailAddressData] string? email, IRedactorProvider? redactors);

	[LocalizedLoggerMessage(LogLevel.Information, "Optional {Id}.")]
	public static partial void ClassifiedNullable(ILogger logger, [IdentifierData] int? id, IRedactorProvider? redactors);

	[LocalizedLoggerMessage(LogLevel.Information, "Counter is {Count} and {Name}.")]
	public static partial void RefValues(ILogger logger, ref int count, ref readonly string name);
}

/// <summary>
/// The same method as <see cref="BehaviorLog.Greeting"/>, written with the framework's attribute, so a test can compare the
/// event ids the two generators derive.
/// </summary>
internal static partial class FrameworkTwinLog
{
	[LoggerMessage(LogLevel.Information, "Greeting {name}.")]
	public static partial void Greeting(ILogger logger, string name);

	[LoggerMessage(LogLevel.Information, "Plain message.")]
	public static partial void Plain(ILogger logger);
}

/// <summary>
/// A type that logs through an <see cref="ILogger"/> field.
/// </summary>
internal sealed partial class FieldLogger
{
	private readonly ILogger? _logger;

	public FieldLogger(ILogger? logger)
	{
		_logger = logger;
	}

	[LocalizedLoggerMessage(LogLevel.Information, "Field logger wrote {Value}.")]
	public partial void Write(int value);
}

/// <summary>
/// A type that logs through a primary-constructor parameter.
/// </summary>
internal sealed partial class PrimaryConstructorLogger(ILogger? logger)
{
	[LocalizedLoggerMessage(LogLevel.Information, "Primary constructor logger wrote {Value}.")]
	public partial void Write(int value);
}

/// <summary>
/// A type that takes the redactor provider from a field, and classifies its own parameter.
/// </summary>
internal sealed partial class FieldProviderLogger
{
	private readonly ILogger _logger;
	private readonly IRedactorProvider? _redactors;

	public FieldProviderLogger(ILogger logger, IRedactorProvider? redactors)
	{
		_logger = logger;
		_redactors = redactors;
	}

	[LocalizedLoggerMessage(LogLevel.Information, "Phone {Phone}.")]
	public partial void Write([PhoneNumberData] string phone);
}

/// <summary>
/// A nested, generic declaring type, for the shape matrix.
/// </summary>
internal static partial class OuterLog
{
	internal static partial class InnerLog<T>
	{
		[LocalizedLoggerMessage(LogLevel.Information, "Nested value {Value}.")]
		public static partial void Write(ILogger logger, T value);
	}
}
