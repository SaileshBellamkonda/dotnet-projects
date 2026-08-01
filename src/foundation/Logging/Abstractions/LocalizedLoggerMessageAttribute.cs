// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// Marks a <see langword="partial"/> method as a compile-time generated, culture-specific log message.
/// </summary>
/// <remarks>
/// <para>
/// The attribute is the culture-aware counterpart of <see cref="LoggerMessageAttribute"/>: it has the same constructors and
/// properties, so renaming <c>[LoggerMessage]</c> to <c>[LocalizedLoggerMessage]</c> compiles unchanged. The GoldBull source
/// generator in <c>CodeTools</c> supplies the method body. Unlike the generator behind <see cref="LoggerMessageAttribute"/>,
/// it never calls <c>LoggerMessage.Define</c>; it always emits a state struct whose <see cref="object.ToString"/> renders the
/// message with the culture captured when the log call is made.
/// </para>
/// <para>
/// The <see cref="Message"/> is the neutral template. It is optional: without one, the neutral template is the entry whose name
/// is the method's resource key (see <see cref="ResourceKey"/>) in a <c>.resx</c> file without a culture, and it is a build error
/// when there is none. Translations are entries with the same name in <c>.resx</c> files whose name ends in a culture, for
/// example <c>Messages.de-AT.resx</c> (any file name, anywhere in the project, one or more files per culture). A translation
/// may reorder placeholders and give them its own alignment and format, but must use the same set of placeholder names as the
/// neutral template. The files are read at build time and the texts become constants of the generated code; the files stay
/// embedded resources, but nothing reads them at run time. The culture is chosen from an explicit <see cref="System.Globalization.CultureInfo"/>
/// parameter, otherwise <see cref="LogCulture.Current"/>, otherwise the ambient culture.
/// </para>
/// <para>
/// The generator tells "not set" from "set" by looking at the arguments written in source, never at the values, so the
/// defaults of the properties below only matter to code that reads the attribute through reflection.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// internal static partial class EngineLog
/// {
///     [LocalizedLoggerMessage(1001, LogLevel.Warning, "Pump '{Name}' failed after {Elapsed:N1} ms.", EventName = "PumpFetchFailed")]
///     public static partial void PumpFetchFailed(ILogger? logger, string name, double elapsed, Exception exception);
/// }
/// </code>
/// </example>
/// <seealso cref="LoggerMessageAttribute"/>
/// <seealso cref="LogCulture"/>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
[SuppressMessage("Design", "CA1019:Define accessors for attribute arguments", Justification = "Mirrors LoggerMessageAttribute: every constructor argument is also a named argument, so a [LoggerMessage] can be renamed without edits.")]
public sealed class LocalizedLoggerMessageAttribute : Attribute
{
	/// <summary>
	/// Initializes a new instance of the <see cref="LocalizedLoggerMessageAttribute"/> class; set everything through the properties.
	/// </summary>
	public LocalizedLoggerMessageAttribute()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LocalizedLoggerMessageAttribute"/> class with an explicit event id.
	/// </summary>
	/// <param name="eventId">The numeric id of the log event.</param>
	/// <param name="level">The level at which the message is logged.</param>
	/// <param name="message">The neutral message template.</param>
	public LocalizedLoggerMessageAttribute(int eventId, LogLevel level, string message)
	{
		EventId = eventId;
		Level = level;
		Message = message;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LocalizedLoggerMessageAttribute"/> class; the event id is derived from the event name.
	/// </summary>
	/// <param name="level">The level at which the message is logged.</param>
	/// <param name="message">The neutral message template.</param>
	public LocalizedLoggerMessageAttribute(LogLevel level, string message)
	{
		Level = level;
		Message = message;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LocalizedLoggerMessageAttribute"/> class with a level and no message in the attribute.
	/// </summary>
	/// <param name="level">The level at which the message is logged.</param>
	/// <remarks>The neutral message is then the entry for the method's resource key in a <c>.resx</c> file without a culture.</remarks>
	public LocalizedLoggerMessageAttribute(LogLevel level)
	{
		Level = level;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LocalizedLoggerMessageAttribute"/> class; the level comes from a <see cref="LogLevel"/> parameter.
	/// </summary>
	/// <param name="message">The neutral message template.</param>
	public LocalizedLoggerMessageAttribute(string message)
	{
		Message = message;
	}

	/// <summary>
	/// Gets or sets the numeric id of the log event; <c>-1</c> (the default) derives a stable id from <see cref="EventName"/>
	/// or the method name.
	/// </summary>
	/// <remarks>
	/// Explicit ids are checked for duplicates within the containing type. The derived id is the same FNV-1a hash
	/// <c>[LoggerMessage]</c> uses, so converting a method keeps its id.
	/// </remarks>
	public int EventId { get; set; } = -1;

	/// <summary>
	/// Gets or sets the name of the log event; <see langword="null"/> uses the method name.
	/// </summary>
	public string? EventName { get; set; }

	/// <summary>
	/// Gets or sets the level at which the message is logged.
	/// </summary>
	/// <remarks>
	/// When the level is not given here, the method must have a <see cref="LogLevel"/> parameter that supplies it at run time.
	/// </remarks>
	public LogLevel Level { get; set; } = LogLevel.None;

	/// <summary>
	/// Gets or sets the neutral message template, used when no translation matches the selected culture.
	/// </summary>
	/// <remarks>
	/// Placeholders are named after the method's parameters, case-insensitively, and may carry an alignment and a format, for
	/// example <c>{Elapsed,8:N1}</c>. Braces are escaped by doubling them. When the attribute sets no message at all, the
	/// neutral template is read from the <c>.resx</c> entry for <see cref="ResourceKey"/> in a file without a culture; an explicit
	/// empty string is a message, an empty one.
	/// </remarks>
	public string Message { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets a value indicating whether the generated method skips its <see cref="ILogger.IsEnabled"/> check.
	/// </summary>
	public bool SkipEnabledCheck { get; set; }

	/// <summary>
	/// Gets or sets the name of the <c>.resx</c> entry that holds this message and its translations;
	/// <see langword="null"/> uses <c>{TypeChain}.{Method}</c>.
	/// </summary>
	/// <remarks>
	/// The default is the containing type and any enclosing types joined by dots, then the method name, without the
	/// namespace, for example <c>EngineLog.PumpFetchFailed</c> or <c>Outer.Inner.Method</c>. Set it explicitly to tell apart two
	/// types that share a name in different namespaces, or to keep a key stable when the method is renamed. The effective keys
	/// must be unique within a project.
	/// </remarks>
	public string? ResourceKey { get; set; }
}
