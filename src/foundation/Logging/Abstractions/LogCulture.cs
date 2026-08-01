// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// Holds the process-wide culture that <see cref="LocalizedLoggerMessageAttribute"/> messages are written and formatted in.
/// </summary>
/// <remarks>
/// <para>
/// A generated log method resolves its culture when the log call is made, in this order: an explicit
/// <see cref="CultureInfo"/> parameter of the method, <see cref="Current"/>, then the ambient culture
/// (<see cref="CultureInfo.CurrentUICulture"/> selects the template and <see cref="CultureInfo.CurrentCulture"/> formats the
/// values). Setting <see cref="Current"/> therefore pins every log message to one language regardless of the request or thread
/// culture, which keeps operator-facing logs readable on servers that serve many cultures.
/// </para>
/// <para>
/// The initial value is read once from the AppContext switch <see cref="APP_CONTEXT_SWITCH"/>, which can be set in
/// <c>runtimeconfig.json</c> as a culture name such as <c>de-DE</c>. A name that is invalid, or that the runtime cannot create
/// (for example under invariant globalization), is ignored and the ambient culture is used.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention.")]
public static class LogCulture
{
	/// <summary>
	/// The name of the AppContext switch that seeds <see cref="Current"/>.
	/// </summary>
	public const string APP_CONTEXT_SWITCH = "GoldBull.Logging.Culture";

	private static volatile CultureInfo? _current = ReadAppContextCulture();

	/// <summary>
	/// Gets or sets the process-wide log culture, or <see langword="null"/> to use the ambient culture.
	/// </summary>
	public static CultureInfo? Current
	{
		get => _current;
		set => _current = value;
	}

	/// <summary>
	/// Gets the culture that selects a message template: <see cref="Current"/> or <see cref="CultureInfo.CurrentUICulture"/>.
	/// </summary>
	public static CultureInfo MessageCulture => _current ?? CultureInfo.CurrentUICulture;

	/// <summary>
	/// Gets the culture that formats the values of a message: <see cref="Current"/> or <see cref="CultureInfo.CurrentCulture"/>.
	/// </summary>
	public static CultureInfo FormatCulture => _current ?? CultureInfo.CurrentCulture;

	private static CultureInfo? ReadAppContextCulture()
	{
		object? configured = AppContext.GetData(APP_CONTEXT_SWITCH);

		if (configured is CultureInfo culture)
		{
			return culture;
		}

		if (configured is not string name || string.IsNullOrWhiteSpace(name))
		{
			return null;
		}

		try
		{
			return CultureInfo.GetCultureInfo(name.Trim());
		}
		catch (ArgumentException)
		{
			// CultureNotFoundException derives from ArgumentException: an unknown name, or a culture the runtime cannot
			// create (invariant globalization, predefined cultures only). Logging must never fail type initialization.
			return null;
		}
	}
}
