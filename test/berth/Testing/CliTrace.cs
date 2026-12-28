#nullable enable

using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;

using Xunit;

namespace GoldBull.Berth.Testing;

/// <summary>
/// Appends the commands that the library runs to the file that <c>BERTH_TEST_CLI_TRACE</c> names, each with the test or
/// fixture that ran it, so that a run that hangs shows which of both it waits on.
/// </summary>
/// <remarks>
/// A line reads <c>time process:command event payload [test]</c>; the events are those of the library's event source
/// <c>GoldBull-Berth-Cli</c>. The listener starts with the first use of this assembly, and only when the variable is set.
/// </remarks>
internal sealed class CliTrace : EventListener
{
	private const string Variable = "BERTH_TEST_CLI_TRACE";

	private const string SourceName = "GoldBull-Berth-Cli";

	private static readonly Lock Gate = new();

	private static string _path = string.Empty;

	/// <summary>
	/// Starts the trace when the variable names a file.
	/// </summary>
	[ModuleInitializer]
	[SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries", Justification = "Only tests load this library, and none of them has to ask for the trace.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The listener lives as long as the process.")]
	internal static void Start()
	{
		if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } path)
		{
			_path = path;
			_ = new CliTrace();
		}
	}

	/// <inheritdoc />
	protected override void OnEventSourceCreated(EventSource eventSource)
	{
		ArgumentNullException.ThrowIfNull(eventSource);

		if (SourceName.Equals(eventSource.Name, StringComparison.Ordinal))
		{
			EnableEvents(eventSource, EventLevel.Informational);
		}
	}

	/// <inheritdoc />
	protected override void OnEventWritten(EventWrittenEventArgs eventData)
	{
		ArgumentNullException.ThrowIfNull(eventData);

		if (eventData.EventId == 0 || eventData.Payload is not { Count: > 0 } payload)
		{
			return;
		}

		// The event is raised on the thread that runs the command, so this is the test or the fixture that asked for it.
		ITestContext context = TestContext.Current;
		string test = context.Test?.TestDisplayName
			?? context.TestClass?.TestClassName
			?? context.TestCollection?.TestCollectionDisplayName
			?? "no test";

		string[] values = [.. payload.Select(static value => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty)];
		string line = string.Create(
			CultureInfo.InvariantCulture,
			$"{DateTime.UtcNow:HH:mm:ss.fff} {Environment.ProcessId}:{values[0]} {eventData.EventName} {string.Join(' ', values[1..])} [{test}]{Environment.NewLine}");

		lock (Gate)
		{
			File.AppendAllText(_path, line);
		}
	}
}
