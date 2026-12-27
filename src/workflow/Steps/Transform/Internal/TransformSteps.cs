// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Transform.Internal;

/// <summary>The implementation of <see cref="ITransformSteps"/>.</summary>
/// <param name="options">The options of this registration.</param>
/// <param name="jmesPath">The engine that evaluates expressions.</param>
/// <param name="logger">Where a failed step is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed partial class TransformSteps(
	TransformStepOptions options,
	IJmesPathEngine jmesPath,
	ILogger<TransformSteps>? logger = null,
	IMeterFactory? meterFactory = null) : ITransformSteps
{
	// How far the names and values of a table may grow past the input limit, as each row object repeats the column names
	private const long TABLE_GROWTH = 8;

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <inheritdoc/>
	public Task<TransformParseResultV1> ParseV1Async(TransformParseRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Transform/Parse", "transform_parse", () => ParseAsync(request, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<TransformFormatResultV1> FormatV1Async(TransformFormatRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(
			"Transform/Format",
			"transform_format",
			() => WriteAsync(
				request.Format,
				request.Value,
				request.Csv,
				request.XmlRootName,
				request.Indented,
				Resolve(request.DestinationPath, ConfinedPathIntent.Write),
				cancellationToken),
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<TransformFormatResultV1> ConvertV1Async(TransformConvertRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Transform/Convert", "transform_convert", () => ConvertAsync(request, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<TransformMapResultV1> MapV1Async(TransformMapRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Transform/Map", "transform_map", () => Task.FromResult(Map(request)), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<TransformTemplateResultV1> TemplateV1Async(TransformTemplateRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Transform/Template", "transform_template", () => Task.FromResult(Fill(request, cancellationToken)), cancellationToken);
	}

	private TransformMapResultV1 Map(TransformMapRequestV1 request)
	{
		JmesPathExpression expression = Expression(request.Expression);
		using JsonDocument input = JsonText.ToDocument(request.Input, options.MaxInputBytes);

		JsonNode? value;
		try
		{
			value = expression.Evaluate(input.RootElement);
		}
		catch (JmesPathException exception)
		{
			throw Refusal.Unusable(exception);
		}

		CheckResultSize(value);
		return new TransformMapResultV1(value);
	}

	private TransformTemplateResultV1 Fill(TransformTemplateRequestV1 request, CancellationToken cancellationToken)
	{
		if (request.Template.Length > options.MaxInputBytes || Encoding.UTF8.GetByteCount(request.Template) > options.MaxInputBytes)
		{
			throw Refusal.Because($"The template is larger than {options.MaxInputBytes} bytes.");
		}

		using JsonDocument data = JsonText.ToDocument(request.Data, options.MaxInputBytes);
		return new TransformTemplateResultV1(
			TemplateText.Fill(request.Template, data.RootElement, request.Escaping, jmesPath, options.MaxOutputBytes, cancellationToken));
	}

	private async Task<TransformParseResultV1> ParseAsync(TransformParseRequestV1 request, CancellationToken cancellationToken)
	{
		// Both are checked before anything is read
		JmesPathExpression? select = request.Select is null ? null : Expression(request.Select);
		string? sourcePath = Resolve(request.Source.LocalPath, ConfinedPathIntent.Read);

		long tableLimit = TABLE_GROWTH * options.MaxInputBytes;
		JsonNode? value = await ReadAsync(
			request.Format,
			request.Source,
			sourcePath,
			request.Csv,
			select is null ? Math.Min(options.MaxOutputBytes, tableLimit) : tableLimit,
			cancellationToken).ConfigureAwait(false);

		if (select is not null)
		{
			value = Evaluate(select, value);
		}

		CheckResultSize(value);

		int count = value switch
		{
			null => 0,
			JsonArray items => items.Count,
			_ => 1,
		};
		return new TransformParseResultV1(value, count);
	}

	// Measured as compact JSON, without keeping the text
	private void CheckResultSize(JsonNode? value)
	{
		using CappedStream measure = new(Stream.Null, options.MaxOutputBytes);
		try
		{
			JsonText.Write(measure, value, indented: false);
		}
		catch (IOException) when (measure.LimitExceeded)
		{
			throw ResultTooLarge();
		}
	}

	private async Task<TransformFormatResultV1> ConvertAsync(TransformConvertRequestV1 request, CancellationToken cancellationToken)
	{
		string? sourcePath = Resolve(request.Source.LocalPath, ConfinedPathIntent.Read);
		string? destination = Resolve(request.DestinationPath, ConfinedPathIntent.Write);

		JsonNode? value = await ReadAsync(
			request.From,
			request.Source,
			sourcePath,
			request.Csv,
			TABLE_GROWTH * options.MaxInputBytes,
			cancellationToken).ConfigureAwait(false);
		if (request is { From: TransformFormat.Xml, To: TransformFormat.Csv })
		{
			value = Rows(value);
		}

		return await WriteAsync(request.To, value, request.Csv, request.XmlRootName, indented: false, destination, cancellationToken).ConfigureAwait(false);
	}

	private async Task<JsonNode?> ReadAsync(
		TransformFormat format,
		FileContentV1 content,
		string? path,
		CsvOptionsV1? csv,
		long tableLimit,
		CancellationToken cancellationToken)
	{
		TransformSource source = await TransformSource.ReadAsync(content, path, options.MaxInputBytes, cancellationToken).ConfigureAwait(false);
		return format switch
		{
			TransformFormat.Csv => await CsvJson.ReadAsync(source.GetText(), csv ?? new CsvOptionsV1(), tableLimit, cancellationToken).ConfigureAwait(false),
			TransformFormat.Xml => XmlJsonReader.Read(source.CreateXmlReader, cancellationToken),
			TransformFormat.Json => JsonText.Read(source.GetText()),
			_ => throw UnknownFormat(),
		};
	}

	// The whole result is made in memory, so that one past the limit leaves no file and no changed file behind
	private async Task<TransformFormatResultV1> WriteAsync(
		TransformFormat format,
		JsonNode? value,
		CsvOptionsV1? csv,
		string? xmlRootName,
		bool indented,
		string? destination,
		CancellationToken cancellationToken)
	{
		using MemoryStream buffer = new();
		using CappedStream capped = new(buffer, options.MaxOutputBytes, leaveOpen: true);
		try
		{
			switch (format)
			{
				case TransformFormat.Csv:
					await CsvJson.WriteAsync(capped, value, csv ?? new CsvOptionsV1(), cancellationToken).ConfigureAwait(false);
					break;
				case TransformFormat.Xml:
					XmlJsonWriter.Write(capped, value, xmlRootName, indented);
					break;
				case TransformFormat.Json:
					JsonText.Write(capped, value, indented);
					break;
				default:
					throw UnknownFormat();
			}
		}
		catch (IOException) when (capped.LimitExceeded)
		{
			throw ResultTooLarge();
		}

		byte[] bytes = buffer.ToArray();
		if (destination is null)
		{
			return new TransformFormatResultV1(Encoding.UTF8.GetString(bytes), null, bytes.Length);
		}

		_ = await AtomicFileWriter.WriteAsync(
			destination,
			overwrite: true,
			(stream, token) => stream.WriteAsync(bytes, token).AsTask(),
			cancellationToken).ConfigureAwait(false);
		return new TransformFormatResultV1(null, destination, bytes.Length);
	}

	private string? Resolve(string? path, ConfinedPathIntent intent)
		=> path is null ? null : new ConfinedPathResolver(options.AllowedRoots).Resolve(path, intent);

	// The rows of XML are the occurrences of the one element below the root
	private static JsonArray Rows(JsonNode? document)
	{
		if (document is not JsonObject { Count: 1 } single
			|| single.GetAt(0).Value is not JsonObject { Count: 1 } root
			|| root.GetAt(0).Key is "#text"
			|| root.GetAt(0).Key.StartsWith('@'))
		{
			throw Refusal.Because("XML converts to CSV only when the root element holds one repeated element and nothing else.");
		}

		JsonNode? repeated = root.GetAt(0).Value;
		// Not a conditional: its collection branch would become a JsonArray, which refuses a node that has a parent
		IEnumerable<JsonNode?> occurrences = repeated as JsonArray ?? (IEnumerable<JsonNode?>)new JsonNode?[] { repeated };
		JsonArray rows = [];
		foreach (JsonNode? occurrence in occurrences)
		{
			// An element with only text has the one column that its text has beside attributes
			JsonNode? row = occurrence switch
			{
				JsonObject members => members.DeepClone(),
				_ when occurrence!.ToString() is { Length: > 0 } text => new JsonObject { ["#text"] = text },
				_ => new JsonObject(),
			};
			rows.Add(row);
		}

		return rows;
	}

	private JmesPathExpression Expression(string expression)
	{
		try
		{
			return jmesPath.Parse(expression);
		}
		catch (JmesPathException exception)
		{
			throw Refusal.Unusable(exception);
		}
	}

	private static JsonNode? Evaluate(JmesPathExpression expression, JsonNode? value)
	{
		try
		{
			return expression.Evaluate(value);
		}
		catch (JmesPathException exception)
		{
			throw Refusal.Unusable(exception);
		}
	}

	private static StepFailureException UnknownFormat() => Refusal.Because("The format is not one that the Transform steps know.");

	private StepFailureException ResultTooLarge() => Refusal.Because($"The result is larger than {options.MaxOutputBytes} bytes.");

	private async Task<TResult> RunAsync<TResult>(string step, string instrument, Func<Task<TResult>> run, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>($"step.{instrument}.active");
		_meter.CreateCounter<long>($"step.{instrument}.runs").Add(1);
		active.Add(1);
		try
		{
			return await run().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>($"step.{instrument}.failures").Add(1);

			// The messages of these name a path or a rule, never content; of any other only the type goes on
			StepFailureException failure = exception switch
			{
				StepFailureException refused => refused,
				ConfinedPathException or IOException or UnauthorizedAccessException => new StepFailureException(exception.Message, exception),
				_ => Refusal.Because($"{step} failed with {exception.GetType().Name}."),
			};
			if (logger is not null)
			{
				LogFailedStep(logger, step, failure.Message);
			}

			throw failure;
		}
		finally
		{
			active.Add(-1);
		}
	}

	[LoggerMessage(EventId = 1801, Level = LogLevel.Warning, Message = "{Step} failed: {Error}")]
	private static partial void LogFailedStep(ILogger logger, string step, string error);
}
