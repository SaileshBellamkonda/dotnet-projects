// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// An instrument as a listener sees it when it is published: the meter, the name, the unit, the description and the kind.
/// </summary>
/// <param name="Meter">The name of the meter.</param>
/// <param name="Name">The instrument name.</param>
/// <param name="Unit">The unit, if any.</param>
/// <param name="Description">The description, if any.</param>
/// <param name="Kind">The type name of the instrument, such as <c>Counter`1</c>.</param>
internal sealed record PublishedInstrument(string Meter, string Name, string? Unit, string? Description, string Kind);

/// <summary>
/// Records every instrument that is published on the meters of one <see cref="MeterCapture"/>, so a test can tell which instruments a verb makes a container publish, with what name, unit and description.
/// </summary>
internal sealed class InstrumentCapture : IDisposable
{
	private readonly Lock _gate = new();

	private readonly List<PublishedInstrument> _published = [];

	private readonly MeterListener _listener = new();

	/// <summary>Initializes a new instance of the <see cref="InstrumentCapture"/> class.</summary>
	/// <param name="meters">The meter factory whose meters are observed.</param>
	internal InstrumentCapture(MeterCapture meters)
	{
		ArgumentNullException.ThrowIfNull(meters);

		_listener.InstrumentPublished = (instrument, _) =>
		{
			if (ReferenceEquals(instrument.Meter.Scope, meters))
			{
				lock (_gate)
				{
					_published.Add(new PublishedInstrument(instrument.Meter.Name, instrument.Name, instrument.Unit, instrument.Description, instrument.GetType().Name));
				}
			}
		};
		_listener.Start();
	}

	/// <summary>Gets the instruments whose name starts with a prefix, in the order they were published.</summary>
	/// <param name="prefix">The prefix, such as <c>nettiller.circuit.</c>.</param>
	/// <returns>The instruments.</returns>
	internal IReadOnlyList<PublishedInstrument> Named(string prefix)
	{
		lock (_gate)
		{
			return [.. _published.Where(instrument => instrument.Name.StartsWith(prefix, StringComparison.Ordinal))];
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _listener.Dispose();
}

/// <summary>
/// A meter whose every measurement makes the listener throw, for the tests that prove a fault of a listener never changes a decision of a guard and never takes away the message of the same event. It counts the measurements that reached the listener.
/// </summary>
internal sealed class ThrowingMeter : IDisposable
{
	private readonly Meter _meter = new("test.throwing-listener");

	private readonly MeterListener _listener = new();

	private readonly Func<Exception> _fault;

	private int _calls;

	/// <summary>Initializes a new instance of the <see cref="ThrowingMeter"/> class whose listener throws an <see cref="InvalidOperationException"/>.</summary>
	internal ThrowingMeter()
		: this(static () => new InvalidOperationException("The listener is broken."))
	{
	}

	private ThrowingMeter(Func<Exception> fault)
	{
		_fault = fault;
		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter, _meter))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>((_, _, _, _) =>
		{
			_ = Interlocked.Increment(ref _calls);
			throw _fault();
		});
		_listener.Start();
	}

	/// <summary>Creates a meter whose listener runs out of memory on every measurement, which a guard must not hide.</summary>
	/// <returns>The meter.</returns>
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The test double stands for a listener that runs out of memory, which a guard must not hide.")]
	internal static ThrowingMeter OutOfMemory() => new(static () => new OutOfMemoryException());

	/// <summary>Gets the meter to give to a guard.</summary>
	/// <value>The meter.</value>
	internal Meter Meter => _meter;

	/// <summary>Gets how many measurements reached the listener (and made it throw).</summary>
	/// <value>The number of measurements.</value>
	internal int Calls => Volatile.Read(ref _calls);

	/// <inheritdoc/>
	public void Dispose()
	{
		_listener.Dispose();
		_meter.Dispose();
	}
}

/// <summary>
/// An <see cref="ILogger"/> that runs out of memory when it is asked to write, for the tests that prove that a decision does not hide that fault, as the telemetry of the connect retry does not.
/// </summary>
internal sealed class OutOfMemoryLogger : ILogger
{
	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The test double stands for a logger that runs out of memory, which a guard must not hide.")]
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
		throw new OutOfMemoryException();
}

/// <summary>
/// A control for the tests that say that a value never reaches a log: it writes a value the way a message of a guard would, so a test can show that the text it searches does contain a value that is logged, and that its "never" is therefore an assertion that can fail.
/// </summary>
internal static class LoggerControl
{
	/// <summary>Writes one message with one structured value.</summary>
	/// <param name="recorder">The recording logger, which is a test double: this writes into it the way a message of a guard would.</param>
	/// <param name="name">The name of the value.</param>
	/// <param name="value">The value.</param>
	internal static void Write(EventLogger recorder, string name, string value)
	{
		ArgumentNullException.ThrowIfNull(recorder);

		KeyValuePair<string, object?>[] state = [new(name, value)];
		recorder.Log(LogLevel.Information, new EventId(1), state, null, static (_, _) => "control");
	}
}

/// <summary>
/// Finds the sources of the package and of the products beside it, from the directory of these tests that the assembly carries: the scans of the sources do not depend on the working directory of the runner.
/// </summary>
internal static class ResilienceSources
{
	/// <summary>Gets the root of the repository.</summary>
	/// <value>The full path of the directory that holds <c>src</c> and <c>test</c>.</value>
	internal static string Root => Path.GetFullPath(Path.Combine(SourceTree.FromAssemblyMetadata(typeof(ResilienceSources).Assembly, "NetTillerResilienceTestsDirectory"), "..", "..", ".."));

	/// <summary>Gets the sources of one folder of <c>src/nettiller</c>, below its <c>obj</c> and <c>bin</c> folders excluded.</summary>
	/// <param name="folder">The path below <c>src/nettiller</c>, such as <c>Resilience</c> or <c>Governance/Approval</c>.</param>
	/// <returns>The path relative to the folder, with forward slashes, and the text of each C# source.</returns>
	internal static IEnumerable<(string Relative, string Text)> Of(string folder)
	{
		string root = Path.Combine(Root, "src", "nettiller", folder);
		return SourceTree.ProductFiles(root).Select(path => (Path.GetRelativePath(root, path).Replace('\\', '/'), File.ReadAllText(path)));
	}
}
