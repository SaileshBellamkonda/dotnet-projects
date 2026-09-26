// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// Records the run, failure, active, and duration instruments of the NetTiller steps.
/// </summary>
/// <remarks>
/// <para>
/// Tags are bounded to <c>device.type</c>, <c>operation</c>, and <c>outcome</c>. The host, the device name, and any
/// execution or instance identifier are never used as tags, because their cardinality is unbounded. Instruments are
/// created once per operation and cached, so the transient step classes never create instruments themselves.
/// </para>
/// <para>
/// Instrument names are <c>step.nettiller.&lt;operation&gt;.runs</c>, <c>.failures</c>, <c>.active</c>, and
/// <c>.duration</c> (milliseconds), matching this repo's <c>step.&lt;product&gt;.&lt;operation&gt;.&lt;metric&gt;</c>
/// convention (see <c>ServiceNowTableApiSteps</c>/<c>ServiceNowImportApiSteps</c> for the same pattern).
/// </para>
/// </remarks>
internal sealed class NetTillerStepTelemetry
{
	internal const string OUTCOME_SUCCESS = "success";
	internal const string OUTCOME_FAILURE = "failure";
	internal const string DEVICE_TYPE_UNSPECIFIED = "unspecified";
	internal const string DEVICE_TYPE_OTHER = "other";
	internal const int MAX_DEVICE_TYPE_TAG_LENGTH = 32;

	private static readonly Lazy<NetTillerStepTelemetry> _default = new(() => new NetTillerStepTelemetry(null));

	private readonly Meter _meter;
	private readonly ConcurrentDictionary<string, OperationInstruments> _instruments = new(StringComparer.Ordinal);

	/// <summary>
	/// Initializes a new instance of the <see cref="NetTillerStepTelemetry"/> class.
	/// </summary>
	/// <param name="meterFactory">The optional meter factory. When <see langword="null"/>, <see cref="WorkflowInfrastructureMeter.Instance"/> is used.</param>
	public NetTillerStepTelemetry(IMeterFactory? meterFactory)
	{
		_meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
	}

	/// <summary>
	/// Gets a shared instance that records on <see cref="WorkflowInfrastructureMeter.Instance"/>.
	/// </summary>
	/// <value>The process-wide default telemetry.</value>
	public static NetTillerStepTelemetry Default => _default.Value;

	/// <summary>
	/// Normalizes a device type into a bounded metric tag value.
	/// </summary>
	/// <param name="deviceType">The device type, or <see langword="null"/>.</param>
	/// <returns>
	/// <see cref="DEVICE_TYPE_UNSPECIFIED"/> for <see langword="null"/> or blank, the value itself when it is short and
	/// made of letters, digits, underscores, and hyphens, otherwise <see cref="DEVICE_TYPE_OTHER"/>.
	/// </returns>
	public static string NormalizeDeviceType(string? deviceType)
	{
		if (string.IsNullOrWhiteSpace(deviceType))
		{
			return DEVICE_TYPE_UNSPECIFIED;
		}

		bool valid = deviceType.Length <= MAX_DEVICE_TYPE_TAG_LENGTH
			&& deviceType.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
		return valid ? deviceType : DEVICE_TYPE_OTHER;
	}

	/// <summary>
	/// Marks the start of an operation.
	/// </summary>
	/// <param name="operation">The operation name, one of <see cref="NetTillerOperations"/>.</param>
	/// <param name="deviceType">The device type, or <see langword="null"/>.</param>
	/// <param name="timeProvider">The time provider that supplies the start timestamp; the one the executor times the operation out with.</param>
	/// <returns>A timestamp to pass to <see cref="End"/>.</returns>
	public long Begin(string operation, string? deviceType, TimeProvider timeProvider)
	{
		ArgumentNullException.ThrowIfNull(timeProvider);

		OperationInstruments instruments = GetInstruments(operation);
		instruments.Active.Add(1, ActiveTags(operation, deviceType));
		return timeProvider.GetTimestamp();
	}

	/// <summary>
	/// Marks the end of an operation.
	/// </summary>
	/// <param name="operation">The operation name passed to <see cref="Begin"/>.</param>
	/// <param name="deviceType">The device type passed to <see cref="Begin"/>.</param>
	/// <param name="startTimestamp">The value returned by <see cref="Begin"/>.</param>
	/// <param name="timeProvider">The time provider that measures the elapsed time; the one passed to <see cref="Begin"/>.</param>
	/// <param name="success">Whether the operation succeeded.</param>
	public void End(string operation, string? deviceType, long startTimestamp, TimeProvider timeProvider, bool success)
	{
		ArgumentNullException.ThrowIfNull(timeProvider);

		OperationInstruments instruments = GetInstruments(operation);
		instruments.Active.Add(-1, ActiveTags(operation, deviceType));

		TagList tags = ActiveTags(operation, deviceType);
		tags.Add("outcome", success ? OUTCOME_SUCCESS : OUTCOME_FAILURE);

		instruments.Runs.Add(1, tags);
		if (!success)
		{
			instruments.Failures.Add(1, tags);
		}

		instruments.Duration.Record(timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, tags);
	}

	private static TagList ActiveTags(string operation, string? deviceType) => new()
	{
		{ "device.type", NormalizeDeviceType(deviceType) },
		{ "operation", operation },
	};

	private OperationInstruments GetInstruments(string operation)
		=> _instruments.GetOrAdd(operation, static (name, meter) => new OperationInstruments(meter, name), _meter);

	private sealed class OperationInstruments
	{
		public OperationInstruments(Meter meter, string operation)
		{
			string prefix = $"step.nettiller.{operation}";
			Runs = meter.CreateCounter<long>($"{prefix}.runs");
			Failures = meter.CreateCounter<long>($"{prefix}.failures");
			Active = meter.CreateUpDownCounter<long>($"{prefix}.active");
			Duration = meter.CreateHistogram<double>($"{prefix}.duration", "ms");
		}

		public Counter<long> Runs { get; }

		public Counter<long> Failures { get; }

		public UpDownCounter<long> Active { get; }

		public Histogram<double> Duration { get; }
	}
}
