// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke;

/// <summary>
/// The records a <see cref="SmokeLogger{T}"/> keeps: level, event id and the formatted message of every entry the libraries wrote.
/// </summary>
internal static class SmokeLogs
{
	private static readonly ConcurrentQueue<(LogLevel Level, int EventId, string Message)> _entries = new();

	/// <summary>Gets what was logged so far.</summary>
	internal static IReadOnlyList<(LogLevel Level, int EventId, string Message)> Entries => [.. _entries];

	/// <summary>Keeps one entry.</summary>
	/// <param name="level">The level.</param>
	/// <param name="eventId">The numeric id of the event.</param>
	/// <param name="message">The formatted message.</param>
	internal static void Add(LogLevel level, int eventId, string message) => _entries.Enqueue((level, eventId, message));
}

/// <summary>
/// An <see cref="ILogger{TCategoryName}"/> that records what the libraries log, so the host can check that the source-generated <c>[LoggerMessage]</c> methods run under the same mode
/// and that no entry carries a secret. Registered as the open generic <c>ILogger&lt;&gt;</c>, the way the logging package registers its own.
/// </summary>
/// <typeparam name="T">The category type.</typeparam>
internal sealed class SmokeLogger<T> : ILogger<T>
{
	/// <inheritdoc />
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	/// <inheritdoc />
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc />
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		ArgumentNullException.ThrowIfNull(formatter);

		SmokeLogs.Add(logLevel, eventId.Id, formatter(state, exception));
	}
}

/// <summary>
/// An operation filter (the governance seam): it counts the operations that pass through it by kind and lets them go on.
/// </summary>
internal sealed class CountingFilter : INetTillerOperationFilter
{
	private static readonly ConcurrentDictionary<DeviceOperationKind, int> _counts = new();

	/// <summary>Gets the number of operations that passed, by kind.</summary>
	internal static IReadOnlyDictionary<DeviceOperationKind, int> Counts => _counts;

	/// <inheritdoc />
	public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(continuation);

		_ = _counts.AddOrUpdate(context.Kind, 1, static (_, count) => count + 1);
		return continuation(cancellationToken);
	}
}

/// <summary>
/// The credential provider of the keyed domain: credentials that come from the application and not from the options.
/// </summary>
internal sealed class LabCredentialProvider : IDeviceCredentialProvider
{
	/// <summary>The user name the provider hands out.</summary>
	internal const string USER_NAME = "lab2";

	/// <inheritdoc />
	public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<DeviceCredentials?>(new DeviceCredentials(USER_NAME, ScriptedTelnetDevice.ACCOUNT_PASSWORD));
}

/// <summary>
/// A structured parser (the extension seam of the parser chain): it understands one command of one platform.
/// </summary>
internal sealed partial class ShowVersionParser : IStructuredOutputParser
{
	/// <inheritdoc />
	public string Name => "smoke-show-version";

	/// <inheritdoc />
	public int Priority => 10;

	/// <inheritdoc />
	public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(rawOutput);

		if (!string.Equals(platform, "cisco_ios", StringComparison.Ordinal) || !string.Equals(command, "show version", StringComparison.Ordinal))
		{
			return StructuredParseOutcome.NotFound();
		}

		Match version = VersionPattern().Match(rawOutput);
		if (!version.Success)
		{
			return StructuredParseOutcome.Failed();
		}

		return StructuredParseOutcome.Parsed(new JsonObject
		{
			["platform"] = platform,
			["version"] = version.Groups["version"].Value,
			["hostname"] = hostname,
		});
	}

	[GeneratedRegex(@"Version (?<version>\d+\.\d+\(\d+\)[A-Z]+)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex VersionPattern();
}

/// <summary>
/// A legacy output parser (the older seam, adapted into the chain): it reports the number of lines of the output.
/// </summary>
internal sealed class LineCountCliParser : ICliOutputParser
{
	/// <inheritdoc />
	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(rawOutput);

		int lines = rawOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
		Dictionary<string, string> values = new(StringComparer.Ordinal) { ["lines"] = SmokeOutput.Number(lines) };
		Dictionary<string, IReadOnlyList<string>> lists = new(StringComparer.Ordinal);
		return new ParseOutcome(ParseStatus.Parsed, [new ParsedRecord(values, lists)]);
	}
}

/// <summary>
/// A legacy output parser that declares types for some columns of its records (the way a template engine with typed fields does): one command gives a table whose cells have a type, another gives a table of texts only.
/// </summary>
internal sealed class TypedTableCliParser : ICliOutputParser
{
	/// <summary>The command whose records carry typed values.</summary>
	internal const string TYPED_COMMAND = "show port rates";

	/// <summary>The command whose records carry texts only.</summary>
	internal const string PLAIN_COMMAND = "show interface plain";

	/// <inheritdoc />
	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);

		if (string.Equals(command, TYPED_COMMAND, StringComparison.Ordinal))
		{
			return new ParseOutcome(ParseStatus.Parsed, [UplinkRow(), SpareRow()]);
		}

		if (string.Equals(command, PLAIN_COMMAND, StringComparison.Ordinal))
		{
			Dictionary<string, string> values = new(StringComparer.Ordinal) { ["name"] = "Gi0/2", ["mtu"] = "1500" };
			return new ParseOutcome(ParseStatus.Parsed, [new ParsedRecord(values, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal))]);
		}

		return new ParseOutcome(ParseStatus.TemplateNotFound, []);
	}

	// Every typed column has a value: a number, a counter above 2^63, a negative number, a flag and a canonical text. The list column and the untyped column have none.
	private static ParsedRecord UplinkRow() => new(
		new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["name"] = "Gi0/0",
			["mtu"] = "1500",
			["crc"] = "18446744073709551615",
			["delta"] = "-42",
			["up"] = "true",
			["ip"] = "192.0.2.1",
			["note"] = "uplink",
		},
		new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["vlans"] = ["10", "20"] })
	{
		TypedValues = new Dictionary<string, ParsedValue>(StringComparer.Ordinal)
		{
			["mtu"] = ParsedValue.FromInteger(1500),
			["crc"] = ParsedValue.FromUnsignedInteger(ulong.MaxValue),
			["delta"] = ParsedValue.FromInteger(-42),
			["up"] = ParsedValue.FromBoolean(true),
			["ip"] = ParsedValue.FromText("192.0.2.1"),
		},
	};

	// The cells that do not hold a value of their type (a text that is no number, an empty cell) are absent: the captured text stays in the values, and the document has no property for them.
	private static ParsedRecord SpareRow() => new(
		new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["name"] = "Gi0/1",
			["mtu"] = "n/a",
			["up"] = "false",
			["ip"] = string.Empty,
			["note"] = "n/a",
		},
		new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal))
	{
		TypedValues = new Dictionary<string, ParsedValue>(StringComparer.Ordinal)
		{
			["mtu"] = ParsedValue.Absent,
			["up"] = ParsedValue.FromBoolean(false),
			["ip"] = ParsedValue.Absent,
		},
	};
}
