// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients;

internal sealed class TraceProgress : IProgress<JSONMessage>
{
	private readonly ConcurrentQueue<JSONError> _errors = new ConcurrentQueue<JSONError>();

	private readonly ILogger _logger;

	public TraceProgress(ILogger logger)
	{
		_logger = logger;
	}

	public IEnumerable<JSONError> Errors => _errors;

	public void Report(JSONMessage value)
	{
		if (value.Error != null)
		{
			_errors.Enqueue(value.Error);
		}

		if (!_logger.IsEnabled(LogLevel.Error))
		{
			return;
		}

		if (value.Error != null)
		{
			_logger.EngineError(value.ID, value.Error.Message);
			return;
		}

		if (!_logger.IsEnabled(LogLevel.Debug))
		{
			return;
		}

		if (!string.IsNullOrWhiteSpace(value.Stream))
		{
			_logger.EngineStream(value.Stream.Trim());
			return;
		}

		if (value.Progress != null && value.Progress.Current.HasValue && value.Progress.Total > 0)
		{
			var percentage = (double)value.Progress.Current / value.Progress.Total * 100;
			_logger.EngineProgress(value.ID, value.Status, percentage, value.Progress.Current, value.Progress.Total);
			return;
		}

		if (!string.IsNullOrWhiteSpace(value.Status))
		{
			_logger.EngineStatus(value.ID, value.Status);
			return;
		}

		if (value.Aux != null)
		{
			_logger.EngineAuxiliaryData(JsonSerializer.Serialize(value.Aux.ExtensionData));
		}
	}
}
