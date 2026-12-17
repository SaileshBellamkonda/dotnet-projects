// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlConcurrencyStressTests
{
	#region Measurement

	/// <summary>
	/// Polls <c>pg_stat_activity</c> from a connection of its own, which it opens from the container's connection string and not from
	/// the store's data source, every few milliseconds while the calls of a repeat run, and counts what each backend that is inside a
	/// send or a checkpoint is waiting for. A call's backend is recognised by its query, which the store issues as
	/// <c>CALL WORKFLOW.SP_SEND_MESSAGES(...)</c> or <c>CALL WORKFLOW.SP_CHECKPOINT_WORKFLOW(...)</c> in upper case, and the match ignores case anyway.
	/// A backend that is idle keeps the text of its last query, so only a backend that is not idle counts as inside a call. The sampler
	/// never throws: a failed poll is counted, and the first message is kept for the report.
	/// </summary>
	/// <param name="connectionString">The connection string of the container's database.</param>
	private sealed class WaitSampler(string connectionString) : IAsyncDisposable
	{
		private const string POLL_SQL = """
			SELECT CASE WHEN A.QUERY ILIKE '%sp\_send\_messages%' THEN 'SP_SEND_MESSAGES' ELSE 'SP_CHECKPOINT_WORKFLOW' END,
				A.STATE,
				A.WAIT_EVENT_TYPE,
				A.WAIT_EVENT,
				CASE WHEN A.WAIT_EVENT_TYPE = 'Lock' THEN COALESCE(CARDINALITY(PG_BLOCKING_PIDS(A.PID)), 0) > 0 ELSE FALSE END
			FROM PG_STAT_ACTIVITY A
			WHERE A.DATNAME = CURRENT_DATABASE()
				AND A.PID <> PG_BACKEND_PID()
				AND A.STATE <> 'idle'
				AND (A.QUERY ILIKE '%sp\_send\_messages%' OR A.QUERY ILIKE '%sp\_checkpoint\_workflow%')
			""";

		private const string RUNNING = "running";

		private readonly Dictionary<(string Procedure, string Wait), int> _counts = [];
		private readonly Dictionary<string, int> _procedureSamples = [];
		private readonly Dictionary<string, int> _states = [];
		private NpgsqlConnection? _connection;
		private CancellationTokenSource? _stop;
		private Task _running = Task.CompletedTask;
		private long _blockedTotal;
		private int _blockedMax;
		private int _polls;
		private int _allPolls;
		private int _failures;
		private string? _firstFailure;

		/// <summary>Gets how many backends inside a call the polls have seen in all.</summary>
		public int Samples { get; private set; }

		/// <summary>Opens the sampler's connection, so that the cost of opening it is not paid during a repeat. A failure is counted, not thrown.</summary>
		/// <param name="cancellationToken">Cancels the open.</param>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The sampler is a diagnostic: nothing it meets may fail the measurement, and every failure is counted and printed.")]
		public async Task OpenAsync(CancellationToken cancellationToken)
		{
			try
			{
				await EnsureOpenAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				RecordFailure(ex);
			}
		}

		/// <summary>Starts polling in the background, until <see cref="StopAsync"/>.</summary>
		public void Start()
		{
			_stop = new CancellationTokenSource();
			_running = RunAsync(_stop.Token);
		}

		/// <summary>Stops polling and waits for the poll in progress to end.</summary>
		public async Task StopAsync()
		{
			if (_stop is null)
			{
				return;
			}

			await _stop.CancelAsync().ConfigureAwait(false);
			await _running.ConfigureAwait(false);
			_stop.Dispose();
			_stop = null;
		}

		/// <summary>Writes the block that says what the backends inside a call were waiting for.</summary>
		/// <returns>The lines of the block, in one string.</returns>
		public string Describe()
		{
			StringBuilder text = new();
			text.AppendLine(CultureInfo.InvariantCulture, $"Fan-in waits (samples of backends inside a call; {Samples} samples):");
			if (Samples == 0)
			{
				text.AppendLine(CultureInfo.InvariantCulture, $"  no backend inside a call was seen in {_allPolls} polls: the match or the connection is wrong, or the calls were too short for a poll to meet one.");
			}

			foreach (KeyValuePair<(string Procedure, string Wait), int> entry in _counts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key.Procedure, StringComparer.Ordinal).ThenBy(pair => pair.Key.Wait, StringComparer.Ordinal).Take(FAN_IN_WAIT_LINES))
			{
				double percent = 100d * entry.Value / _procedureSamples[entry.Key.Procedure];
				text.AppendLine(CultureInfo.InvariantCulture, $"  {entry.Key.Procedure}: {entry.Key.Wait}: {entry.Value} ({percent:0.0}%)");
			}

			double mean = _polls == 0 ? 0 : (double)_blockedTotal / _polls;
			string states = string.Join(", ", _states.OrderByDescending(pair => pair.Value).Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key} {pair.Value}")));
			text.AppendLine(CultureInfo.InvariantCulture, $"  Backends blocked by another at one poll: mean {mean:0.0}, max {_blockedMax} (over {_polls} polls with a call running; states seen: {(states.Length == 0 ? "none" : states)}).");
			text.Append(CultureInfo.InvariantCulture, $"  sampler failed {_failures} times");
			if (_firstFailure is not null)
			{
				text.Append(CultureInfo.InvariantCulture, $": {_firstFailure}");
			}

			return text.ToString();
		}

		/// <inheritdoc/>
		public async ValueTask DisposeAsync()
		{
			await StopAsync().ConfigureAwait(false);
			if (_connection is not null)
			{
				await _connection.DisposeAsync().ConfigureAwait(false);
				_connection = null;
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The sampler is a diagnostic: nothing it meets may fail the measurement, and every failure is counted and printed.")]
		private async Task RunAsync(CancellationToken stop)
		{
			while (!stop.IsCancellationRequested && Samples < FAN_IN_SAMPLE_CAP)
			{
				int delay = FAN_IN_SAMPLE_INTERVAL_MILLISECONDS;
				try
				{
					await PollAsync(stop).ConfigureAwait(false);
				}
				catch (OperationCanceledException) when (stop.IsCancellationRequested)
				{
					break;
				}
				catch (Exception ex)
				{
					RecordFailure(ex);

					// A failure that persists (a refused connection, say) must not turn into a storm of reconnects against the server under test.
					delay = FAN_IN_SAMPLER_BACKOFF_MILLISECONDS;
				}

				try
				{
					await Task.Delay(delay, stop).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					break;
				}
			}
		}

		private async Task PollAsync(CancellationToken cancellationToken)
		{
			await EnsureOpenAsync(cancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new(POLL_SQL, _connection);
			await using (command.ConfigureAwait(false))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					int insideCall = 0;
					int blocked = 0;
					while (Samples < FAN_IN_SAMPLE_CAP && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						string procedure = reader.GetString(0);
						string state = reader.GetString(1);
						string? eventType = await reader.IsDBNullAsync(2, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(2);
						string? waitEvent = await reader.IsDBNullAsync(3, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(3);
						string wait = waitEvent is null ? RUNNING : $"{eventType}/{waitEvent}";

						_counts[(procedure, wait)] = _counts.GetValueOrDefault((procedure, wait)) + 1;
						_procedureSamples[procedure] = _procedureSamples.GetValueOrDefault(procedure) + 1;
						_states[state] = _states.GetValueOrDefault(state) + 1;
						Samples++;
						insideCall++;
						if (reader.GetBoolean(4))
						{
							blocked++;
						}
					}

					_allPolls++;
					if (insideCall > 0)
					{
						_polls++;
						_blockedTotal += blocked;
						_blockedMax = Math.Max(_blockedMax, blocked);
					}
				}
			}
		}

		private async Task EnsureOpenAsync(CancellationToken cancellationToken)
		{
			if (_connection is { State: System.Data.ConnectionState.Open })
			{
				return;
			}

			if (_connection is not null)
			{
				await _connection.DisposeAsync().ConfigureAwait(false);
				_connection = null;
			}

			NpgsqlConnectionStringBuilder builder = new(connectionString)
			{
				Pooling = false,
				ApplicationName = "fan-in-sampler",
				CommandTimeout = FAN_IN_SAMPLER_TIMEOUT_SECONDS,
				Timeout = FAN_IN_SAMPLER_TIMEOUT_SECONDS,
			};
			NpgsqlConnection connection = new(builder.ConnectionString);
			try
			{
				await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
			}
			catch
			{
				await connection.DisposeAsync().ConfigureAwait(false);
				throw;
			}

			_connection = connection;
		}

		private void RecordFailure(Exception exception)
		{
			_failures++;
			_firstFailure ??= exception.Message.ReplaceLineEndings(" ");
		}
	}

	#endregion
}
